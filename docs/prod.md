# Production environment

Production runs the released images (`:latest`, tagged with the release
version), which are built and published when a GitHub Release is published
(see `.github/workflows/deploy-prod.yml` and `docs/ci.md`). The stack is
defined by `compose.prod.yaml`.

Design goals:

- **Tracks releases** — every published release rebuilds the images and, once
  the Hostinger credentials are configured, redeploys the VPS automatically.
- **Production Riot API key** — never the preprod key. PUUIDs are encrypted
  per API app, so the key and the database form an inseparable pair. Replacing
  it is a destructive operation with its own runbook:
  [`docs/riot-key-switch.md`](riot-key-switch.md).
- **Full-volume ingestion** — `compose.prod.yaml` runs the largest data-diet
  knobs (see the table in `docs/preprod.md`); most are explicit overrides now
  (#811), a few still fall back to the options classes' code defaults.

## Updating prod to the latest release

### Automatic (Hostinger Docker Manager API)

The `deploy` job of the `rollout` workflow called by `deploy-prod.yml`
redeploys the `truemain` Docker Manager project right after the release images
are published and the migrations applied, using the
official `hostinger/deploy-on-vps` action (a pure API call — no SSH material in
CI). It needs three pieces of repository configuration:

| Kind     | Name                    | Value                                                        |
| -------- | ----------------------- | ------------------------------------------------------------ |
| variable | `HOSTINGER_PROD_VM_ID`  | the prod VPS id from the Hostinger API                       |
| secret   | `HOSTINGER_PROD_API_KEY`| API token from the **prod** Hostinger account (hPanel → Account → API) |
| secret   | `PROD_ENV_FILE`         | newline-separated `KEY=value` pairs mirroring the VPS `.env` |

Prod and preprod are on **separate Hostinger accounts**, so an API token is
account-scoped: prod uses `HOSTINGER_PROD_API_KEY` and preprod uses
`HOSTINGER_PREPROD_API_KEY`. Each token sees only its own account's VM, so
using one against the other's `vm_id` fails with `403 [VPS:2000] Unauthorized`
— which is exactly what happened on 2026-09-08, when both secrets were
rewritten one second apart and preprod stopped deploying while prod kept
working. The preprod secret used to be called `HOSTINGER_API_KEY`; it was
renamed so the pair reads as a pair and neither can be mistaken for "the"
Hostinger key.

The action points Docker Manager at `compose.prod.yaml` at the released commit,
so the project on the VPS always matches the release. Keep `PROD_ENV_FILE` in
sync when a new variable is added to the compose file.

These are not checked by the deploy itself but by a `preflight` job that
every other job in the workflow depends on, and which **fails the run** — no
green skip — when any of them (plus the two SSH secrets below) is missing. The
distinction matters because the migration runs *before* the deploy:
checking the deploy configuration at deploy time meant an empty `PROD_ENV_FILE`
skipped the image roll while the migrations had already been applied, leaving
prod on the old binary against the new schema — precisely the mismatch
`docs/production-migrations.md` exists to prevent. Checking up front means an
incomplete configuration stops the release before anything on the VPS moves.

`PROD_ENV_FILE` must be non-empty in particular because the action overwrites
the project `.env` on every run, so deploying with an empty secret would wipe
the prod `.env`.

The prod stack already lives in Docker Manager as the `truemain` project
(`/docker/truemain/docker-compose.yml`), so no adoption step is needed — the
action overwrites that project's compose with `compose.prod.yaml` and redeploys.

### Which build is running

The deploy injects `APP_VERSION=<release tag>` alongside `IMAGE_TAG`, and
`compose.prod.yaml` forwards it to the web container as
`NUXT_PUBLIC_APP_VERSION`. The site footer then prints the release it is
serving, small and dimmed (`1.19.0`, with no environment prefix — see
`web/app/utils/app-version.ts`). That is the prod half of the preprod
`<base>-rc.<N>` stamp described in `docs/preprod.md`: together they make "is
this change live, and where?" answerable from the page.

Because it is a runtime variable rather than a build arg, a manual redeploy that
doesn't set `APP_VERSION` simply hides the label instead of showing a stale one.

### Applying migrations before the deploy

The `migrate` job of the rollout runs between `publish` and `deploy` and applies
pending EF migrations as an idempotent SQL script — see
`docs/production-migrations.md` for why this replaced startup migrations. Its
SSH secrets are part of the same `preflight` check: since
`Database__ApplyMigrationsOnStartup` is permanently `false` in
`compose.prod.yaml`, letting the deploy proceed without a migration
attempt would silently roll a new image against a possibly-stale schema.

| Kind     | Name                 | Value                                                        |
| -------- | -------------------- | ------------------------------------------------------------ |
| secret   | `PROD_SSH_HOST`      | the prod VPS address (same host `ssh prod` in `~/.ssh/config` points at) |
| secret   | `PROD_SSH_KEY`       | private key for a dedicated CI-only key authorized as `root` on the VPS, **not** the personal `~/.ssh/id_ed25519` — same `root` account (Docker group membership is root-equivalent anyway), but a separately revocable key |
| variable | `PROD_SSH_HOST_KEY`  | the VPS's SSH host public key, `known_hosts` format (pin this instead of trusting `ssh-keyscan` fresh on every run) |

Postgres only listens on the VPS-internal Docker network (no published port),
so the job connects over SSH and pipes the generated script into `psql`
running inside the already-live `truemain-postgres` container, using the
`POSTGRES_USER`/`POSTGRES_DB` already set in `/docker/truemain/.env` — the
same credential the app itself connects with. The deploy depends on this
job succeeding, so a failed or skipped migration blocks the image roll rather
than shipping a schema mismatch.

`PROD_SSH_KEY`'s public half is installed in the VPS's `~/.ssh/authorized_keys`
with a forced `command=` (plus
`no-pty`/`no-port-forwarding`/`no-agent-forwarding`/`no-X11-forwarding`), so a
leaked key can never get a general root shell. Since #1089 that command is
`.github/scripts/vps/ci-ssh-command.sh`, installed by hand: it accepts the
migration (no remote command, SQL on stdin, delegated to the host's
`/usr/local/bin/apply-migration.sh`, which owns the container name and runs
that one fixed `psql` invocation) and `pull <tag>` of the four application
images, and refuses anything else. Install steps, and the
`PROD_PREPULL_IMAGES` variable that turns the deploy's pre-pull on once the
script is in place, are in `docs/ci.md` (*Pre-pull before recreate*). Until
both are done, the host keeps `command=/usr/local/bin/apply-migration.sh` and
the pre-pull stays off.

### Manual fallback

```bash
cd /docker/truemain
docker compose pull
docker compose up -d
```

If `compose.prod.yaml` itself changed in the release, re-download it before
pulling. The file sets `pull_policy: always` on the five application services
(api, web, admin and both ingestor lanes)
for exactly this path: with no `IMAGE_TAG` in the env the images resolve to
the moving `:latest`, which is already present locally and would otherwise be
silently reused (#765). The CI rollout passes an immutable `IMAGE_TAG`, so a
pull is implied there anyway.

## The edge (Caddy)

Caddy is the only public entry point: it listens on 80/443, terminates TLS and
proxies to web, admin and Umami over the `truemain_edge` network. It is **its own
Docker Manager project, `truemain-edge`, deployed from `compose.prod.edge.yaml`**
— not a service of the `truemain` stack (#2179). Its configuration is inline in
that file, under `configs.edge_caddyfile`, mounted at `/etc/caddy/Caddyfile` —
there is no `Caddyfile` in the repository and none on the host. Edit the edge
compose file to change the edge; the change reaches prod with the release that
contains it (the `edge-rollout` job, `docs/ci.md`, *The edge is its own project*).

The `truemain` stack owns the `truemain_edge` network and attaches web, admin and
Umami to it; the edge project joins it as `external`. So the app deploys first
(it never needs the edge), and the edge only ever sees the three services it
proxies, never the databases or the API.

It used to be a tracked `Caddyfile` bind-mounted from the deployment directory,
but the deploy only ever writes the compose file and the `.env` (`docs/ci.md`,
*What the deploy writes on the VPS*), so the host copy stayed whatever was last
copied by hand. Compression (#1583) and the security headers (#1696) were both
released green and absent from prod until someone copied the file over —
#1598. The `edge` job of `deploy-prod.yml` now checks the live site after every
rollout (`docs/ci.md`, *Verifying the edge*).

- **Certificates.** Caddy obtains and auto-renews a Let's Encrypt certificate
  for every site address. Certificates and the ACME account live in the
  `truemain_edge_caddy_data` volume so they survive restarts; re-issuing on every
  boot would hit Let's Encrypt rate limits. Ports 80 and 443 must be open to
  the internet (HTTP-01 / TLS-ALPN-01), and the A records of `truemain.lol`,
  `www`, `admin` and `analytics` must point at the VPS, DNS-only.
- **Sites.** `truemain.lol` proxies to web, `www.truemain.lol` redirects
  permanently to the apex, `admin.truemain.lol` proxies to admin and
  `analytics.truemain.lol` to Umami.
- **Access logs.** Caddy writes none unless a site asks, so `log` is opted
  into on the public site (bot crawls, 404s, upstream errors) and the admin
  (authentication attempts) only. Output goes to stderr, capped by Docker's
  json-file driver at 3 x 10 MB per container, so it cannot fill the disk and
  `docker logs` on the Caddy container shows it. That budget is shared, which
  is why the analytics site stays silent: the Umami tracker fires on every page
  view and would evict everything else.
- **Admin `X-Forwarded-For`.** The admin site sets `X-Forwarded-For` to the
  real peer, dropping any client-supplied value. Caddy does this by default
  (the browser is an untrusted peer); stating it keeps the invariant the
  admin's per-IP login throttle relies on (it trusts the header only when
  `NUXT_TRUST_PROXY` is set) robust across Caddy versions.
- **Umami framing.** Umami bakes `frame-ancestors 'self'` into its CSP at
  image build time (`ALLOWED_FRAME_URLS` only applies to source builds), which
  would block the admin's Analytics iframe, so the analytics site rewrites that
  directive on the way out to also allow the admin origin.

## Maintenance page

Docker Manager recreates **every container of a project** on each deploy,
databases included. While Caddy was a service of the `truemain` stack, a release
stopped it too: the site answered nothing at all — not even an error — for the
40 to 60 seconds between Caddy's recreation and its restart, then a bare `502`
until web and admin listened again.

With the edge in its own project, an app rollout leaves Caddy running, and the
`(maintenance)` snippet answers in two situations:

- **Caddy cannot reach web or admin** (a dial error, a container being recreated,
  a name that does not resolve yet). This shows at once, on the request that
  failed.
- **On the public site, the stack behind web is down** (#2407, #2416). An active
  health check of `reverse_proxy web:3000` asks `/api/readyz` every 2 s. Web's own
  route (`web/server/api/readyz.get.ts`) asks the API's `/readyz` within 8 s, which
  covers the API, PgBouncer and Postgres, and answers `503` from the third failed
  check in a row. The first `503`, or a web that does not answer within
  `health_timeout 10s`, marks web unavailable, and two passes bring it back. So the
  page appears about 6 s after the API or the database starts refusing, about 12 s
  after it starts hanging and 10 s after web itself does; the way back takes 3 to
  4 s. After a web hang the page can come back once for a few seconds, while the
  probes sent during the hang time out. Isolated failures change nothing, however
  many.
- **The API is warming its cache after a start** (#2425). Its `/readyz` answers `503`
  with the body `Degraded` until the first warm pass has published, or
  `ChampionWarmup:ReadyBudgetSeconds` has gone by (300 s), so a stuck warm-up cannot
  keep the site down. Web reads that body and does not report it as a failure.
- **Web is warming its workers after a start** (#2425). Each one renders the main
  pages and reads each champion's data for itself once the API is ready, and one fetches the
  images the shared volume does not hold yet and renders every champion page into the
  workers' shared HTML cache (`x-html-cache` on an answer says it came from there). `/api/readyz` answers `503` `warming`
  until they have all finished, or `warmupBudgetSeconds` has gone by (480 s, from the
  process's start). A later aggregation run moves nothing here: the API publishes
  the new version once complete.

  The counting lives in web because Caddy cannot do it: `health_fails` adds failed
  probes up over the life of the process and a pass does not reset it. Measured on
  Caddy 2.11.7 with `health_fails 3` and one probe in ten failing, the third
  isolated failure took the site offline for 4 s.

Mongo and the ingestors are not in the probe, because the site keeps serving
visitors without them. The admin has no health check: it stays reachable as long
as its own container is, because its logs and process views are what an operator
reaches for during an incident. While the database or the API is down, each probe
also adds to the API's and web's own error logs, every 2 s at most.

In both situations the visitor gets:

- **`503 Service Unavailable` with `Retry-After: 60` and `Cache-Control: no-store`**,
  so crawlers read a temporary outage rather than a broken page, and no cache keeps
  the page once the site is back. While the stack is healthy, a `503` the app
  itself returns (a champion route that cannot render) passes through unchanged.
- **An HTML page** for any path but `/api/*`: self-contained (inline CSS, the
  M-check mark as inline SVG, no font, nothing fetched from the stack that is down),
  and it polls its own URL every five seconds and reloads as soon as the answer is
  not a `503`. A tab already open never requests a document while it navigates, so
  the site reloads the page when an API call gets the JSON body below (#2412). The
  page lives in `configs.maintenance_page`, mounted at
  `/srv/maintenance/index.html`.
- **A JSON body** (`{"error":"maintenance",...}`) for `/api/*`. The site reloads on
  it; the desktop app says TrueMain is being updated and holds its reads until the
  site is back (#2981). Both recognise it by that `error` value, so it is a contract.

It applies to `truemain.lol` and `admin.truemain.lol`, not to
`analytics.truemain.lol`: the Umami tracker script is not a page, and an HTML
body in its place helps nobody. It cannot cover a redeploy of the edge itself,
which recreates Caddy: that happens only when `compose.prod.edge.yaml` changes, and
Caddy alone restarts in about a second.

### One-time cutover to the edge project

The first release carrying #2179 removes `caddy` from `compose.prod.yaml` and adds
`compose.prod.edge.yaml`. Done once, by an operator, around that release:

1. **Before publishing it**, copy the certificates so the new edge does not
   re-issue them: create `truemain_edge_caddy_data`, then copy the old
   `truemain_truemain_caddy_data` volume into it with a throwaway
   `alpine cp -a` container.
2. **Publish the release.** The `truemain` rollout recreates the stack without
   Caddy. If Docker Manager leaves the old `truemain-caddy` running as an orphan,
   it keeps serving on 80/443 and the `edge-rollout` job fails because the ports
   (and the container name) are taken.
3. In that case remove the orphan (`docker rm -f truemain-caddy`) and re-run the
   failed `edge-rollout` job: `edge-drift.sh` sees a project that is missing or not
   running and deploys it. The `edge` job then checks the live site as usual.

The old `truemain_truemain_caddy_*` volumes and the stale `Caddyfile` left in the
stack directory can be removed once the new edge has served a day.

## Compression at the edge

Caddy compresses what it proxies for the public site and the admin (`encode zstd gzip` in the edge configuration, #1583),
choosing zstd or gzip from the browser's `Accept-Encoding`. Until then a champion page's HTML (about 200 KB), each JS
bundle (up to about 290 KB) and `/api/static/items` (about 500 KB) went out raw. Web's public assets are precompressed
at build time since #2425 (`compressPublicAssets`, brotli and gzip), and the edge leaves an encoded answer as it is.
Images from `/_ipx` are already WebP and gain little. Preprod's edge Caddy carries the same directive, so its
page-load measurements stay comparable.

## Security response headers

The edge sets the response security headers the app frameworks do not (the public site and admin shipped none). A shared `(security_headers)` snippet in the edge configuration carries `Strict-Transport-Security` (one year, `includeSubDomains`), `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: strict-origin-when-cross-origin`, a `Permissions-Policy` that turns off camera/microphone/geolocation/topics, and strips the upstream `X-Powered-By`. It is imported into the two app-owned vhosts only — never the `analytics` vhost, where Umami ships its own CSP and an `X-Frame-Options` here would fight the admin Analytics iframe that block deliberately allows.

Each app vhost then adds its own `Content-Security-Policy`, because the allowed origins differ: the public site loads the Umami tracker (so its host is in `script-src`/`connect-src`), while the admin embeds the Umami dashboard in an iframe (so its host is in `frame-src` instead). Both keep `'unsafe-inline'` for scripts and styles — Nuxt's hydration and the charts' inline styles need it, and there is no nonce pipeline — and allow the two game-asset CDNs (`ddragon.leagueoflegends.com`, `raw.communitydragon.org`) under `img-src` for the icons that do not arrive same-origin through `/_ipx`. Preprod's inline edge carries the same snippet minus HSTS (it is plain HTTP) and minus the CSP (its analytics host is an operator env value, not a fixed origin); the CSP is prod-only, where the origins are static.

## Postgres server tuning

`compose.prod.yaml` starts Postgres with explicit `-c` settings (part A of #1366).
Host facts measured on 2026-09-02: 4 vCPU, 16 GB RAM, NVMe, a ~38 GB database,
and Postgres is the dominant tenant (8.8 GB RSS, ~13 GB of the host in page
cache). Until then the server ran on the compiled defaults, sized for a 1 GB
machine: 128 MB `shared_buffers`, 4 MB `work_mem`, `random_page_cost=4` on
flash. The sizing is pgtune-style for a "mixed" workload on that host:

| Setting | Value | Why |
| ------- | ----- | --- |
| `shared_buffers` | 4GB | 25% of RAM, the usual ceiling before double buffering hurts |
| `effective_cache_size` | 11GB | planner hint only; matches the page cache actually observed |
| `work_mem` | 32MB | per sort/hash node; the 2.7M-row `match_participants` folds spilled to disk at 4MB |
| `hash_mem_multiplier` | 2 | hash joins and aggregates may use 64MB before spilling |
| `maintenance_work_mem` | 1GB | autovacuum and index builds on the 13GB snapshot table |
| `random_page_cost` / `effective_io_concurrency` | 1.1 / 200 | NVMe, not spinning rust |
| `jit` | off | pure overhead on these short analytic queries |
| `max_parallel_workers_per_gather` | **0** | **do not remove**, see below |
| `wal_compression`, `max_wal_size`, `min_wal_size`, `checkpoint_completion_target` | lz4, 4GB, 1GB, 0.9 | fewer, smoother checkpoints |
| `autovacuum_vacuum_cost_delay` / `_vacuum_scale_factor` / `_analyze_scale_factor` | 2ms / 0.05 / 0.02 | the big tables bloat faster than the stock scale factors react |
| `shared_preload_libraries` | pg_stat_statements | statement-level visibility; the extension itself is created by an EF migration |

**`max_parallel_workers_per_gather=0` is the deliberate fix for the `/dev/shm`
exhaustion incident (#589)**: parallel workers on the aggregate-pattern queries
exhausted the shared memory segment, Postgres raised `53100`, and the API and
ingestor crash-looped. Re-enabling parallelism reproduces that outage. The
container's `shm_size` was still raised from 256m to 1g, because parallel-query
and hash workers allocate their shared segments there and 256m is what got
exhausted; cheap insurance now that the server is allowed to use real memory.

Preprod (`compose.preprod.yaml`) runs the same *settings*, with the memory ones
scaled to its host rather than copied (#1558). Measured on 2026-09-14 it has
2 vCPU and 7.7 GB of RAM, shared with other containers, against prod's 4 and 16.
The rule is prod's ratio, not prod's value: `shared_buffers` at a quarter of RAM
(2GB), `effective_cache_size` at about 70% (5GB), `work_mem` and
`maintenance_work_mem` halved with the RAM (16MB, 512MB), and the WAL sizes halved
with the smaller disk (2GB / 512MB). Every setting that is not a size — jit off,
flash-priced random access, no parallel workers, the autovacuum factors — is
identical, so preprod exercises the plans prod will. Absolute timings measured on
preprod still underestimate prod's capacity: it has half the cores, and shares
them.

## Connection pools

Every service reaches Postgres through PgBouncer in transaction mode, configured by the `pgbouncer_ini` config
inline in each compose file. All services connect as the same user, to two PgBouncer databases that point at the
same Postgres database: the API to `${POSTGRES_DB}_api`, both ingestor lanes to `${POSTGRES_DB}`. PgBouncer keeps
one server pool per database, so each one gets a fixed share of the 30 server connections (#1632):

| Server pool | Server connections | Npgsql `Maximum Pool Size` of its clients |
| --- | --- | --- |
| `${POSTGRES_DB}_api` | 22 | API 22 |
| `${POSTGRES_DB}` | 8 | fetch lane (`ingestor`) 5 + aggregate lane (`ingestor-aggregate`) 3 |
| **total** | **30** (`max_user_connections`) | **30** |

- *The shares are hard caps.* Each database entry sets `pool_size` and `max_db_connections` to its share, and
  there is no reserve pool (`reserve_pool_size = 0`), so an ingestor burst cannot take a server connection from
  the API, nor the API from the ingestors. Before #1632 both pools could grow to 25 + 5 under a shared
  `max_user_connections = 30`, so whichever side was busy could hold all 30 and leave the other waiting at
  PgBouncer for up to `query_wait_timeout`.
- *The client pools add up to the server pools.* A client can then never queue at PgBouncer (`cl_waiting` stays
  at 0): a request beyond its share waits in Npgsql instead, and fails after Npgsql's 15 s connection timeout
  with a logged error rather than hanging.
- *Why this split.* The ingestors need few connections: each lane runs its steps one after another, and the only
  parallel database work is the fetch lane's match ingestion, one worker per active platform (three today). The
  fetch lane's 5 is that plus headroom, the aggregate lane's 3 its one connection at a time plus headroom; a
  fourth platform still fits. Everything else goes to the API, whose reads fan out (up to six queries at once
  for a leaderboard request).
- *Why 30 in total.* It is what PgBouncer served before the split, well under Postgres's `max_connections=100`,
  which leaves room for the direct connections that bypass PgBouncer (the migration step, an operator's `psql`).
  Raising it, or moving connections between pools, means changing a database's `pool_size` and
  `max_db_connections`, `max_user_connections`, and the client pools together, in every compose file.

The same values run in every compose file, preprod and the local stacks included; the local stacks run a single
ingestor in `Full` mode, so it takes the whole `${POSTGRES_DB}` share (8). To check the budget on a host, connect
`psql` through PgBouncer to its `pgbouncer` admin database and run `SHOW POOLS;`: `sv_active` + `sv_idle` stays
within each share and `cl_waiting` at 0. `pg_stat_activity` grouped by `application_name` shows which service
holds the backends.

| Setting | Value | Why |
| --- | --- | --- |
| PgBouncer `query_wait_timeout` | 30 s | ends a client's wait for a server connection. With the client pools sized to the server pools nobody should wait there, so it is a backstop; it was set when the longest wait measured under overload was 11 s (#1570) |
| `statement_timeout`, API only | 60 s | set by the `connect_query` of `${POSTGRES_DB}_api`, so Postgres itself cancels a runaway API read. 60 s is the visitor's own timeout in the #1570 load test, past which nobody is waiting for the answer (#1631) |
| API `Command Timeout` | 65 s | just above the server-side limit, so the server's `canceling statement due to statement timeout` is the error that gets logged, not Npgsql's client-side timeout |
| `idle_in_transaction_session_timeout`, every pooled session | 60 s | ends a session left idle inside an open transaction, which would keep its locks and hold back vacuum. Every ingestor transaction wraps writes only: the folds and Riot calls run before `BEGIN`, so the idle gaps inside one are milliseconds |
| Ingestors' `Command Timeout` | 300 s, no `statement_timeout` | the chunked folds legitimately run long (#603, #632, #988) |

These settings are applied per server connection by `connect_query`, not by a plain `SET`: in transaction mode a
session `SET` lands on whichever server connection the transaction borrowed and leaks to the next client. The
startup `options` route does not work either, since PgBouncer only accepts parameters it tracks, and
`statement_timeout` is not one. Nothing in the backend resets them: Npgsql runs with `No Reset On Close=true`, and
PgBouncer only sends its `server_reset_query` in session mode. To check them, connect with `psql` through PgBouncer (port 6432)
to `${POSTGRES_DB}_api` or `${POSTGRES_DB}` and run `SHOW statement_timeout; SHOW idle_in_transaction_session_timeout;`.

## Ingestor tuning knobs

`compose.prod.yaml` overrides the ingestor's app settings for full-volume
ingestion. The knobs are shared by both lanes (`ingestor` on `FetchWorkers`
since #1457, `ingestor-aggregate` on `AggregateLane`, #1490) through one YAML
anchor, and every step below runs on the fetch lane. Two of them deserve a note
because their unit is easy to misread:

- **`ManualSeed__BatchSize` (750).** Manual-seed intake is FIFO and strictly
  batched, so a large backlog drains at a fixed rate rather than being spent
  at once. The unit is **one batch per full pipeline cycle**: `ManualSeed` is a
  step in the fetch lane's sequence, which runs once per container pass. The
  measured cadence is what to size against, not a nominal interval: prod ran
  55 fetch passes on 2026-09-05, and the lane split raises that by taking
  aggregation out of the same queue. Since #1457 the pass is the fetch lane's
  *maintenance* pass — match fetching runs beside it as permanent workers — so
  it repeats every `INGESTOR_MAINTENANCE_INTERVAL_MINUTES` (1) after it ends,
  more often again than the sequential lane did. A draining backlog now spends
  its account-v1 calls on the regional hosts *while* the workers fetch there,
  so it can hold the workers below their target rate until it is drained.
  That unit made the previous value of 200 look four times stronger than it
  was: 200/cycle is ~2.5–4.8k seeds a day, and the per-champion dpm sweep puts
  tens of thousands in the queue in one run, two to three weeks of drain.
  At 55 passes a day, 750 is ~41k seeds a day. A resolved request costs three Riot calls (account-v1,
  summoner-v4, champion mastery, see `ManualSeedProcess.ProcessRequestAsync`);
  one whose Riot ID no longer exists stops after the first, so that is the
  ceiling on paper — the real figure is bounded by the Riot budget the lane
  actually has, and lower again by whatever share of the queue has gone stale. This is a knob for a backlog, not a steady state:
  turn it back down once the queue is drained.
- **`MatchIngestion__BatchSize`** sizes each fetch worker's claim (split across
  the three regional routes, 25 accounts each) rather than a per-cycle quota:
  the workers claim again as soon as a batch is written, so match throughput is
  set by the ramp stage `INGESTOR_FETCH_RAMP_STAGE` (stage 1 = 30 Riot calls a
  minute per regional host, production's average before #1457). Raising it
  follows `docs/ingestion-ramp.md` — one held and measured stage at a time,
  preprod first — not a tuning to do in passing.

`STORAGE_DISK_CAPACITY_BYTES` is the volume size the admin storage forecast
projects against (#925); unset means no forecast, which the panel says rather
than fitting a line to a guessed capacity.

`ALERTING_DISCORD_WEBHOOK_URL` turns the pipeline-health alerts on (#2292): the
Discord webhook the Api posts to when the `/health` verdict turns red or recovers.
Unset means no alerts, which `/health` and the configuration page both say. It is a
credential — keep it in `PROD_ENV_FILE`, never in a commit.

`PERSONA_PICTURES_YOUTUBE_API_KEY`, `PERSONA_PICTURES_TWITCH_CLIENT_ID` and
`PERSONA_PICTURES_TWITCH_CLIENT_SECRET` turn known players' pictures on (#2446). All
three or nothing: unset, players keep the placeholder, and the configuration page says
so. The YouTube one is a YouTube Data API v3 key, the Twitch pair an application from the
Twitch developer console. Credentials too — `PROD_ENV_FILE` only. Give each environment
its own Google Cloud project for the YouTube key: the 10,000-unit daily quota is per
project, not per key, so a shared project lets preprod spend prod's quota.

Setting a credential in `PROD_ENV_FILE` (or `PREPROD_ENV_FILE`) takes effect at that
environment's next deploy, which rewrites the VPS `.env` from it. Editing the VPS `.env`
alone works until then and is silently lost at that deploy. The secret cannot be read
back, so update it from the VPS `.env` minus `IMAGE_TAG` and `APP_VERSION`, which the
deploy appends.
