# Performance, caching and incidents

Part of the [decision log](../decisions.md). Format: **Decision** — why — `source`.

**An expensive read path behind a TTL cache needs a single-flight, not a lock** (#870,
`Api/Services/RequestCoalescer.cs`). The cache protects steady state; the stampede happens on the first
request and at every TTL expiry, when concurrent callers all miss at once and each start the same scan — up to
50 000 scored accounts for one dedication ranking. Concurrent callers now share the in-flight `Task`. A per-key
lock was rejected: it serialises callers *and* still runs the work N times whenever the result is too large to
cache, turning a burst into a queue of full scans. The shared pass is detached from any one request's token —
a caller who walks away must not cancel the pass the others are waiting on — so only bounded work belongs in it.

**Postgres runs with `max_parallel_workers_per_gather=0` in every compose file — do not re-enable.**
2026-06-25 prod crash-loop: `53100: could not resize shared memory segment` — per-worker DSM segments
exhausting the container's 256 MB `/dev/shm` in bursts. EF flagged it as a transient failure — but no context
ran a retrying strategy then, so nothing replayed the query: the error killed the request or the pass, and
`restart: unless-stopped` turned that into an API + ingestor crash loop (corrected 2026-10-06, #1634: the entry
used to say "EF retried"). Disabling beat raising `shm_size` because it is deterministic (raising only moves the
ceiling) and the API workload is index/PK reads — #589.

**The API retries transient Npgsql failures; the Ingestor does not (2026-10-06).** The API's context runs
`TransientConnectionRetryStrategy` (`Data/TransientConnectionRetryStrategy.cs`, opted in through
`AddTrueMainData(..., retryTransientFailures: true)`): up to 3 replays, backoff capped at 5 s, on what Npgsql
flags transient — a dropped connection, a PgBouncer or Postgres restart (`57P01`), `53300` too many connections.
Safe there because the API's Postgres access is read-only and idempotent, with no explicit transaction (a
retrying strategy rejects any `BeginTransaction` not wrapped in `CreateExecutionStrategy().ExecuteAsync`).
Client-side timeouts are excluded although Npgsql flags them transient: with `Command Timeout=300` a timed-out
query would run three more times against an already slow database, and an exhausted pool reports the same way.
Cost accepted: a retrying strategy buffers each result set before materialising it; the API has no streaming
read (`AsAsyncEnumerable`), every read is already a capped `ToList`, so the copy is transient and bounded by the
same caps. The **Ingestor keeps the default non-retrying strategy**: its writes go through explicit
transactions (`IDataSession`) that are not replayable units of work, and a failed pass already replays on the
next cycle — #1634.

**Consequence: every heavy aggregate runs single-threaded, so batch work must be chunked.**
Three separate 300 s command-timeout incidents followed — pattern aggregation's `DISTINCT ChampionId` scan
(#603), timeline leads (#594), and harvest candidate aggregation (#632, dead since 2026-07-03). The last one
is instructive: *no code changed*, it was a slow threshold crossing.

**Aggregation is chunked per champion to bound memory.**
The ingestor was OOM-killed at ~6 GB managed heap because the source reader materialised every live-patch
participant *with* its item/skill event JSON and the builder held a second copy. An OOM bypasses the
per-process try/catch, and `restart: unless-stopped` replayed the same step — a crash loop that took the whole
VPS down — #600.

**A heavy `CREATE INDEX CONCURRENTLY` must never be a startup migration.**
The #595 covering index exceeded the migrator's `Command Timeout=300` (CONCURRENTLY also waits for the
ingestor's in-flight transactions to drain) → `TimeoutException` → API crash-loop retried on every restart →
deploy aborted on an unhealthy container, leaving an INVALID index that needed its own cleanup migration —
#597 / PR #598.
**Refinement, not a reversal:** once `match_participants` shrank to ~2M rows / ~11 GB after #680, the index was
rebuilt as a *plain transactional* migration — the timeout risk no longer held at that size, and
`CONCURRENTLY` plus a manual pre-create step meant prod's schema was not reproducible from migrations alone.
Accepted: a `SHARE` lock stalls the ingestor for the tens of seconds of the build — PR #750.
👉 The rule is about **heavy** index builds, not about partial single-column indexes on a table of this size.
**Generalised (#1227): no migration may contain a statement Postgres refuses inside a transaction — at all.**
`migrationBuilder.Sql(..., suppressTransaction: true)` does not buy an escape hatch on the real deploy path.
That flag only has an effect for `Database.MigrateAsync()`, and `ApplyMigrationsOnStartup` is permanently
`false` in preprod and prod. Deploys run `dotnet ef migrations script --idempotent` piped into
`psql --single-transaction`, which defeats it twice over: `--idempotent` wraps *every* statement in a
`DO $EF$ ... END $EF$` PL/pgSQL block (Postgres: `CREATE INDEX CONCURRENTLY cannot be executed from a
function`), and `psql` opens an explicit transaction around the whole file (so a procedural `COMMIT;` inside a
`DO` block is an `invalid transaction termination`). Six migrations carried one or the other. It was silent
because preprod and prod already had them in `__EFMigrationsHistory` and the idempotent guards skipped their
blocks — it would only have surfaced on the first database built from scratch: a new preprod, a DR restore,
onboarding. All six were rewritten as plain transactional DDL, which is free: their bodies now only ever
re-execute on an empty database. The `migrate-fresh` CI job applies the generated script to a blank Postgres
on every PR so this cannot come back.

**Npgsql pools are capped per service against Postgres `max_connections=100`.**
Two unbounded pools defaulting to 100 each could request 200 connections; once truemain.lol went live this
produced `53300: sorry, too many clients already` and a total API outage. The caps shipped first — #437, #461,
#462 — and PgBouncer (transaction pooling, 25 server connections plus 5 in reserve) later went in front of
Postgres, so the Npgsql caps now bound client connections to PgBouncer, not Postgres backends.

**Since #1570 the API's pool matches what PgBouncer can serve, and a wait at PgBouncer is bounded.** The API ran
`Maximum Pool Size=100` against a PgBouncer pool of 25 + 5: under the 200-visitor load test, 74 clients queued at
PgBouncer with waits up to 11 s, and API requests hung until the visitor's 60 s timeout. The API pool is now 30
(PgBouncer's default plus reserve pool), so excess requests queue in Npgsql and fail after its 15 s connection
timeout with a logged error; PgBouncer's `QUERY_WAIT_TIMEOUT` is 30 s for every client, ingestors included, well
above the longest wait measured under overload (11 s), so it only ends a wait that would otherwise last minutes.
The ingestors kept their own caps (40 each) until #1632 sized every pool to a fixed share of the server
connections (API 22, ingestors 8): see *Each service gets a fixed share of PgBouncer's server connections* in
`infrastructure-and-deploy.md`.

## Postgres enforces server-side timeouts, scoped through PgBouncer databases (2026-10-06)

**The API gets `statement_timeout = 60s`, every pooled session `idle_in_transaction_session_timeout = 60s`, and
the migration script `lock_timeout = 5s`.** Until then the only guard was the client-side `Command Timeout=300`:
a runaway API read kept running on the server, a session idle inside a transaction held its locks and vacuum back
(#1366), and a migration's DDL waiting on a lock queued every later query on that table behind it.

- *Where each one is set.* The API and the ingestors connect as the same Postgres user and, in transaction
  mode, share server connections, so neither a role setting (`ALTER ROLE … SET`) nor a session `SET` can tell
  them apart, and PgBouncer refuses a `statement_timeout` passed in the startup `options` because it cannot
  track it. PgBouncer therefore serves two databases on the same Postgres database, `${POSTGRES_DB}` for the
  ingestors and `${POSTGRES_DB}_api` for the API, whose `connect_query` sets the timeouts on each new server
  connection. A separate API role would have done the same with new secrets on both hosts; it is not needed
  for this.
- *The ingestors keep their 300 s budget.* Chunked folds legitimately run long (#603, #632, #988), so they get
  no `statement_timeout`. Their transactions wrap writes only (the folds and Riot calls run before `BEGIN`),
  which is why 60 s idle-in-transaction is ample.
- *Capacity was unchanged.* Two databases meant two pools of 25 + 5; `max_user_connections = 30` capped them
  together at what the single shared pool allowed. #1632 then gave each database a fixed share of those 30 (API 22,
  ingestors 8, see `infrastructure-and-deploy.md`).
- *A blocked migration fails, then retries.* The script is applied in one transaction, so a lock timeout leaves
  nothing behind; the `migrate` job retries it three times, 30 s apart, and a failure blocks the deploy.
  `ON_ERROR_STOP` is part of the script itself, so a failure can never exit 0.

Source: #1631; `docs/prod.md` (*Connection pools*), `docs/production-migrations.md`.

## Postgres ships tuned settings in compose, and parallelism stays off (2026-09-02)

**The server no longer runs on compiled defaults.** Until now the only setting either compose file overrode
was `max_parallel_workers_per_gather=0`; everything else was stock `postgresql.conf`, sized for a 1 GB
machine, on a host where Postgres is the dominant tenant (prod: 4 vCPU, 16 GB RAM, NVMe, a 38 GB database,
8.8 GB RSS and ~13 GB of the host in page cache, measured 2026-09-02). `compose.prod.yaml` now passes a
pgtune-style "mixed" set of `-c` flags and `compose.preprod.yaml` the same *settings* at roughly half the
*values*, because preprod is a smaller host sharing its box with the whole preprod stack — same plans
exercised first, smaller footprint (#1366, part A).

**Why the risky ones.** `shared_buffers=4GB` is the conventional 25 % ceiling past which double buffering
against the OS page cache costs more than it returns. `effective_cache_size=11GB` is a planner hint only, and
it matches the cache actually observed — at the old 4 GB the planner under-priced index scans it should have
preferred. `work_mem=32MB` with `hash_mem_multiplier=2` is per sort/hash *node*, so the real ceiling is
several multiples of it per connection; it is affordable here only because pgbouncer caps the pool, and it is
what stops the 2.7 M-row `match_participants` folds from spilling to disk at 4 MB. `random_page_cost=1.1` and
`effective_io_concurrency=200` say the volume is flash, not a spinning disk. `jit=off` because JIT compilation
is pure overhead on queries this short. The autovacuum scale factors drop to 0.05/0.02 because the largest
tables bloat far faster than the stock 0.2 reacts.

**`max_parallel_workers_per_gather=0` stays, permanently.** It is not a leftover to clean up while tuning the
neighbouring settings: it is the fix for the /dev/shm exhaustion incident (#589), where parallel workers on
the aggregate-pattern queries exhausted the shared-memory segment, Postgres raised 53100, and the API and
ingestor crash-looped. Both compose files carry a comment saying so. `shm_size` went 256m → 1g as insurance
now that the server is allowed real memory, but that does not make parallelism safe to re-enable.

**`pg_stat_statements` is preloaded by compose and created by a migration, and the migration is tolerant.**
`shared_preload_libraries` is a start-up setting, so `CREATE EXTENSION` fails on any server that does not
carry it — a developer's local Postgres, the integration suite's throwaway container, a restored dump. The
migration wraps the statement in a `DO` block that catches the failure and raises a `NOTICE`, so a database
without the preload does not break the migration chain. The consequence, and it is the general rule for any
migration that depends on a setting shipped with it: the `migrate-*` job runs *before* the deploy restarts
Postgres, so the first run always takes the NOTICE branch and is stamped in `__EFMigrationsHistory` anyway —
nothing retries it. Each environment gets one manual `CREATE EXTENSION IF NOT EXISTS pg_stat_statements;`
after the restart, documented in `docs/production-migrations.md`.

**Both changes only take effect on a Postgres restart.** `shared_buffers` and `shared_preload_libraries` are
start-up settings. Preprod restarts on the next deploy from `develop`; prod moves only on a published
release.

## Champion reads are cached until the data changes, not for 60 seconds (2026-09-02)

The champion reads were each caching themselves, with their own `TryGetValue`/`Store` pair and a 60 s TTL —
and five of them (`ChampionBuildsQueryService`, the live matchup fold, `GetTrioSynergiesAsync`,
`ChampionTrendQueryService`, and the since-removed `ChampionPatchDiffQueryService`) were not caching at all. `RequestCoalescer`
existed but only the truemains leaderboard used it. With 173 champions × 5 lanes × rank brackets, a 60 s TTL
means practically every visit to a non-top champion pays the cold price, and nothing stopped ten concurrent
visitors from each paying it at once.

**One entry point, because the two halves only work together.** `IChampionReadCache.GetOrComputeAsync` caches
*and* single-flights *and* sizes the entry. A cache without single-flight turns each expiry into a stampede of
identical multi-second scans; single-flight without a cache re-runs the pass for the next visitor; and an
entry without a `Size` is silently dropped by the size-limited shared cache (see `ApiCache`). Leaving those
three as three things a new service must remember is how you get a read that looks cached and is not.
`ChampionReadCacheRegistrationTests` walks `ChampionsController`'s constructor — the DI surface of the
champion reads — and fails if any service behind it takes a raw `IMemoryCache` or no cache at all.

**Keyed by aggregation version, not by a clock.** The reads served from the aggregate tables only change when
the ingestor rewrites them, once per cycle and never in between, so a 60 s TTL was throwing away answers that
were still exactly right. The key carries a token derived from `MAX("AggregatedAtUtc")` over
`champion_aggregate_scopes`; a new cycle changes the token and retires every entry at once, with nothing to
enumerate or evict. The token read is itself cached for 5 s and single-flighted, so it costs at most one
`max()` every five seconds no matter how much traffic arrives — the one thing that must not happen is the
version probe becoming the new hot query. An empty database is just another version (`none`), so a first-ever
fold invalidates the empty answers by moving the token.

**For the live folds the backstop *is* the freshness bound, and that is the trade.** The trio synergies,
the live branch of matchups, mains-comparison and the composition selection (scaling and item timings too, until
#1368 folded the first and dropped the second) read `match_participants` directly, so they also move with match ingestion — which since #1374 runs in a lane
of its own, decoupled from aggregation. The token does not track that, so those answers can sit up to the
30-minute absolute expiry where they used to sit one minute. Accepted knowingly: these are precisely the reads
that measured 2–5 s cold, the staleness is bounded and never a wrong answer, and part B of #1368 moves them
onto aggregate tables of their own, after which the token covers them too. The absolute expiry also remains
the guard against a token that somehow stops moving.

**The owner of a coalesced pass waits it out.** `RequestCoalescer` grew an `ownerAwaitsToCompletion` flag for
this. The champion reads run on the caller's request-scoped `DbContext`, so if the caller that *started* the
pass abandoned its wait, its scope would be disposed underneath the shared work and every joiner would fail on
a disposed context. The leaderboard does not need the flag — it creates its own context — and it does not get
it.

## A leaderboard miss is computed once, and the champion page never asks for it during SSR (2026-09-15)

**Decision:** concurrent requests that miss the same leaderboard page share one computation
(`RequestCoalescer`, owner waits); the champion page's mains comparison fetches the mains list in the browser
only; the leaderboard's per-page reads on `main_champion_stats` filter on `PlatformId` as well as `Puuid` — #1570.

- **Why.** The first 200-visitor preprod load test saturated the database pool. Three leaderboard statements
  took most of its database time, at 5–7 s a call. Champion pages asked for their mains list during SSR on every
  render (the #1231 opt-out only covered the card, not the comparison picker), and every concurrent miss ran
  the count, the page and six hydration queries again.
- **Why the platform filter.** A puuid is global, so it filters nothing, but the only index that leads to
  `Puuid` is `(PlatformId, Puuid, ChampionId)`. On `Puuid` alone Postgres walked the whole index: 300 ms for a
  page's top champions on preprod, 1.5 ms with the filter.

## A Riot ID resolves through a functional index on the lowered name and tag (2026-09-15)

**Decision:** `riot_accounts` carries `IX_riot_accounts_game_name_tag_line_lower` on
`(lower("GameName"), lower("TagLine"))`, created by a plain migration, and `TruemainAccountResolver` keeps the
exact `lower(col) = @p` expression that index serves — #1570.

- **Why.** Every name-tag route (profile, rank history, activity, matches, the player-scoped champion panels,
  the mains comparison) resolves through that lookup, a profile view four times over. With no index it scanned
  and sorted the whole table: 2.8 s a call under the 200-visitor load test, 4.3 s at rest on preprod.
- **Why a plain migration.** `CONCURRENTLY` cannot run in the deploy's single-transaction script (#1227), and a
  btree over two short text expressions on a table of a few hundred thousand rows builds in seconds; the write
  lock is held that long, once, at the release that ships it.

## The public web server runs one Node worker per useful core (2026-09-15)

**Decision:** the web app builds with Nitro's `node-cluster` preset, with `NITRO_CLUSTER_WORKERS` set per
environment (prod 3; preprod 1 since 2026-09-16, its host being shared) — #1579.

- **Why.** Once the database kept up (#1570), the 200-visitor preprod runs failed at the web container itself:
  about 130,000–150,000 accept-queue overflows per run, 20,000–36,000 edge `502`s, one Node process at 30–80 % CPU,
  pgbouncer idle. Rendering is single-threaded per process, so more cores only help with more processes.
- **Workers, not replicas behind Caddy.** Same container, same port, same health check and deploy; no Caddy load
  balancing or service duplication to keep in sync.
- **Explicit counts.** The preset defaults to `os.cpus()`, which is the host's core count inside a container.
- **Accepted cost.** In-memory caches (`/_ipx` bytes, Nitro cached functions) are per worker: colder caches
  and more memory, bounded by the caches' own caps.


## The live draft reads never touch the table's heap (2026-09-23)

**#1659 moved the composition recommender's role-opponent filter into SQL, and cold responses on preprod
still ran 11–25 s.** The second request for the same champion answered in ~1 s, on all five pairs benched,
whichever draft variant went first — and since the two variants have different cache keys, that second call
ran the query in full. What made it fast was Postgres' buffer cache, so what remained was disk reads, not
computation. Filtering the matchup in SQL had made the *result* small, not the *scan*.

Reconstructed locally at production scale — 200k matches, 2M participants, 776 MB, rows padded to the real
main-tuple width — the plan says where it goes: the planner drives from the rarer side (the opponent's
`(champion, lane)` index), and then, for each candidate match, reads **all ten participant rows from the heap**
to find the one it wants. The indexes carried no payload, so every probe was a random heap fetch.

**Both indexes on `match_participants` now carry the columns those reads project**, making the probes
index-only. Measured cold (server restarted, OS page cache dropped) on the same vacuumed table, so the gain
is the index and not the vacuum:

| | buffers read | cold |
|---|---|---|
| before | 24 556 | 699 / 718 ms |
| after | 1 715 | 101 / 100 ms |

The unpinned read — where the pool is the champion's own history rather than one matchup's — goes 405 ms →
307 ms with the co-participant index alone, → 211 ms once the `(champion, lane)` index is covering too, which
is what earns that second one its place. `Puuid` and `Win` are the expensive pair to carry and the reason it
works at all: without them the probe falls back to the heap for every row and the plan gains nothing. Cost is
~25% on the table's total size.
↳ **An index-only scan is only index-only once the visibility map is set.** On the freshly loaded bench table
the "after" plan still did 20 780 heap fetches and saved nothing; `VACUUM` took it to zero. In production
autovacuum keeps that true, but a bulk backfill followed by an immediate benchmark will not show the win —
which is the trap this note exists to spare the next person.
↳ **The migration builds first and swaps last, because what matters is how long each lock is held.** The
deploy path applies every pending migration in *one* transaction (`psql --single-transaction`), and Postgres
releases nothing before commit. `CREATE INDEX` takes SHARE on the table — writes wait, reads flow — while
`DROP INDEX` takes ACCESS EXCLUSIVE, which blocks reads too. The shape EF generates for an `INCLUDE` change
drops first, which would have held ACCESS EXCLUSIVE through both builds and stalled every page the outgoing
release was still serving. So the covering indexes are built under temporary names, and the old ones dropped
and the new ones renamed into place as the last statements. Checked on the bench, with a read fired mid-
transaction under a 1 s timeout: drop-first → blocked, build-first → answered. This was *not* the same case
as #563's precedent, which was a bare `CREATE INDEX` with no drop — reasoning that initially claimed it was,
and review caught it. `CONCURRENTLY` stays unavailable: the idempotent script wraps every statement in a
`DO` block, where Postgres rejects it (#1227). What remains is the brief queue any ACCESS EXCLUSIVE acquisition
causes behind reads already in flight, and a write stall for the length of the builds — longer in production
(~11 GB) than the bench's 3.6 s — #1663.

## The payload is inlined on first load and extracted for client navigation only (2026-10-04)

**Decision:** the web app sets `experimental.payloadExtraction: 'client'` (Nuxt 5's default; Nuxt 4.5 defaults
to `true`) — #1618.

- **What it actually touches.** At runtime Nuxt extracts a `_payload.json` only for routes with a `cache`/`isr`
  rule or prerendered ones. Here that is `/about`, `/privacy` and `/terms` (their `swr` rule is a `cache` rule);
  nothing is prerendered. The homepage, `/champions` and the champion pages always inline their payload under
  any setting — the premise that they paid an extra request on first load did not hold.
- **Measured** on two local production builds (same commit, only this option differing), served on one worker
  and proxying to the preprod API, read from the browser's resource timings:
  - first load of `/about` — before: HTML 44,054 B plus a `/about/_payload.json` fetch (356 B transferred,
    56 B body: the text pages fetch nothing of their own); after: HTML 43,902 B, no payload request. Same on
    `/privacy` (45,004 → 44,848 B) and `/terms` (43,516 → 43,364 B), whose HTML no longer points at a payload file;
  - first load of `/`, `/champions`, `/champions/ahri` — identical HTML sizes, no `_payload.json` either way;
  - client navigation to `/about`, `/privacy`, `/terms` still fetches their `_payload.json` (one request,
    300–356 B) before and after; navigating to the SSR pages fetches none in either build.
- **Why enable it.** A smaller HTML and one round trip fewer on the text pages' first load, for no cost: the
  argument for `true` is CDN caching of the payload file, and there is no CDN — the request went back to the
  same container. The gain is small (one tiny request on three low-traffic pages); it is taken because it is
  free and aligns with the next major's default, not because it moves the main pages.

## Paginated reads stay on offset paging; keyset waits for a measured cost (2026-10-06)

**Decision:** every paginated read keeps `page`/`pageSize` offset paging. An endpoint moves to keyset (seek)
pagination with an opaque cursor only once `EXPLAIN (ANALYZE, BUFFERS)` in preprod, at a page actually reached,
shows the skipped rows costing something the rest of the query does not already pay — #1635 (product owner,
2026-10-05: "measure first", P3).

Why, endpoint by endpoint, from the code:

- **`GET /truemains/{nameTag}/matches`** (`MatchSummariesQueryService`) — the only public SQL `OFFSET` of the
  four the issue listed. Its depth is one player's ranked history. The `COUNT` that feeds the page control
  already reads every match the slice could skip, through `match_participants ("Puuid", "MatchId")`, and no
  index hands a player's matches pre-sorted by `GameStartTimeUtc` (the filter is on participants, the order on
  matches), so Postgres sorts the player's whole set whatever the page. A seek would save the top-N sort's
  extra rows, not the scan — and would cost the jump-to-page the UI offers. The ordering gained an `Id`
  tie-break so it is unique: without it two matches sharing a start time could repeat or vanish across pages.
- **`GET /ops/candidates`** (`CandidateQueryService`) — admin-only, paged by an operator. Same shape: the
  numbered pager needs the filtered `COUNT`, which reads the whole filtered set, and the free-text `ILIKE`
  search cannot seek an index anyway. Its ordering was already unique (`Score`, `DiscoveredAtUtc`, `Id`).
- **Composition games** (`CompositionRecommendationQueryService.GetGamesAsync`) and **`GET /ops/data-quality`**
  (`IncompleteMatchesQueryService`) — no SQL offset at all: both slice an in-memory list (the cached match
  selection; at most `CandidateScanLimit` = 5000 scanned headers), so their depth is bounded by construction.
- **The leaderboard's rank ordering** does run `LIMIT … OFFSET` on `IX_riot_accounts_score` (only the
  dedication and stat orderings slice an in-memory id list). It stays too: its `COUNT` evaluates the same
  eligibility `EXISTS` over the whole population, and each page's response is cached.

↳ **What keyset would have cost.** An opaque cursor drops "go to page N" and the shareable `?page=` URLs the
match history and the leaderboard carry, for a gain bounded by what the `COUNT` already spends. Revisit only
when a measurement shows otherwise — and for a migrated endpoint, check that an index serves the chosen
`(sort key, Id)` ordering first, since a seek without one is still a sort.

## No ops read counts `match_participants` on request; a failed cold pass backs off (2026-10-19)

**The admin Overview and Health pages failed whenever their cache was cold** (#2132): the operator champion
stats grouped the whole participant table (the unfiltered Overview top-10 call), and the cockpit counted it
exactly for its raw-corpus block — both ran into the API's 60 s `statement_timeout` (57014), and both caches
stored successes only, so the next refresh re-ran the same scan.

- **Champion stats read a rollup.** `champion_game_counts` holds stored participants per (platform, patch, queue,
  position, champion) — every filter of `GET /ops/stats/champions` is one of its dimensions, so any combination
  is a `SUM` over a few thousand rows. `champion_aggregate_scopes` is still not a substitute: it covers tracked
  accounts' own games only, never the untracked teammates and opponents the count includes. The games figure is
  now as fresh as the last `ChampionGameCountRefresh` run (at most every 30 min, aggregate lane) rather than live;
  an operator page reading it on a 10-minute cache loses nothing it used.
- **The cockpit's raw-corpus totals are planner estimates** — `pg_class.reltuples` scaled to the table's
  current size, the planner's own arithmetic, since #2301 (they were `pg_stat_user_tables.n_live_tup` at first,
  but the cumulative statistics are discarded on crash recovery and read a near-empty table until the next
  autovacuum; the Overview and the Aggregation panel share the same read, `PlannerRowEstimates`, #2800),
  table-wide rather than queue-filtered — storage is ranked-only (#680) — and the block degrades on its own: a
  failed read nulls the two counts with `countsUnknownReason` instead of failing the payload, like any composed
  signal. A table with no density yet (`reltuples = -1` before its first VACUUM or ANALYZE) falls back to
  `n_live_tup`: autovacuum analyzes it after `autovacuum_analyze_threshold` changes, so it is small or new, and
  the alternatives are a scan or `EXPLAIN`'s ten-page guess. An empty file reads zero.
- **A failed pass is not re-run for a short window** (`FailureBackoff`, a negative entry through `ApiCache`): one
  minute for champion stats, one 30-second tick for the cockpit. Callers get a `ReadBackoffException` at once
  instead of queueing another identical timeout, answered `503` with `Retry-After` (the time left in the window,
  rounded up, at least 1 s) by `ReadBackoffExceptionFilter` — an MVC filter, so Development maps it the same way.
  The ProblemDetails body names neither the read nor the failure behind it.

Source: #2132, #1427, #1631.

## The scaling chart reads a fold, and item timings is gone (2026-10-21)

**Decision.** `GET /champions/{id}/scaling` sums rows of `champion_scaling_stats` — per (champion, lane, patch,
elo band, game-length bucket) games and wins of the champion cohort — folded once per match by
`ChampionScalingAggregationProcess` on the incremental pattern (its own `ScalingAggregated` flag, the shared
`AdditiveUpsert`, retention drops a stale patch's rows with the others). The bucket edges live once, in
`Ingestor/Processes/Components/IncrementalFolds/ChampionScalingBuckets.cs`. `GET /champions/{id}/item-timings` was deleted end to end instead of
being pre-aggregated: no client had called it since power spikes replaced the panel (#628); the `ItemEvents` it read
stay, they feed builds and the item-context fold.

**Why.** Scaling is drawn on every champion page and its live fold over `match_participants` measured 33–44 s cold on
production (Gwen TOP, Thresh UTILITY, Jhin BOTTOM, 2026-10-05) for an answer that never changes once a match is in.
The fold composes `ChampionCohort` and the `matches.Patch` column exactly as the live read did, and
`ChampionScalingAggregationParityIntegrationTests` keeps the old SQL as its oracle and checks the two agree on every
(champion, lane, patch, band) cell of a mixed corpus — so the chart did not change meaning when it moved.

**What changed for a reader.** Two edges, both shared with the matchup rows: the cohort and the elo band are
judged at fold time (a participant stamped after its match was folded stays in the band it had), and "all
patches" now also sums frozen patches whose matches retention has removed. The table ships empty and the retained
history drains in batches (`ScalingAggregation:MatchBatchSize` 1 000, `MaxMatchesPerRun` 100 000), so right after
the deploy the chart counts fewer games until the backlog is through. The directory rollup and the warm-up pass
moved to #1945, conditional on a cold-p95 measurement after this ships.

Source: #1368, #628, #1945.

## A warm pass fills the next version before anyone reads it, and the site waits for the first one (2026-11-03)

**Decision.** With `ChampionWarmup:Enabled`, the API replays the site's own requests over loopback at boot and
after each aggregation run (`Services/Champions/Warmup`). A pass computes under a version of its own, and
`ChampionReadVersion.Publish` moves every reader to it once it is complete. `/readyz` answers `503` `Degraded`
until the first pass has published, or `ReadyBudgetSeconds` has gone by, which keeps the public site on the
maintenance page. This revises the 2026-09-02 entry above on one point: a new stamp no longer retires what readers
are on. Off by default, so a local API and the test hosts still follow the stamp — #2425, product owner: every page
under one second, cold or hot, "on reste sur la page maintenance pendant le chauffage".

- **Why a version flip and not a stale-while-revalidate entry.** Every champion read computes on the caller's
  request-scoped `DbContext`, so a read that answers stale cannot refresh itself once its request ends. A refresh per
  entry would need each of the 36 call sites to say how to recompute it from nothing. The pass needs none of that, and
  a reader never sees two versions on one page.
- **Why requests, not calls into the query services.** The URLs are the ones the site sends, so what is warmed is what
  is read; a call that normalised one parameter differently would warm an entry nobody hits. They also warm what a
  direct call would not: routing, serialisers, the first run of each query.
- **What is warmed.** The directory and the tier list on every rank, population and patch that still has builds;
  each champion's page as it opens (default rank, active patch, each of its lines); the leaderboard's counts and
  rankings. A rank or patch picked on a champion page afterwards reads on demand, and those reads do not touch the
  directory's cost. A leaderboard combining a filter with a non-default sort is still read on demand.
- **The directory reads a patch once** (`ChampionDirectoryTopBuilds`, `ChampionDirectoryScopeGroups`). Each slice used to
  run the same scans with a different filter and bring the same dimensions up with it. Games and wins add up across
  rank bands and populations, so the rows are kept per band and population and a slice is a walk over them in memory.
  Filling every slice went from a pair of scans per slice to one per patch. The patterns read runs under a
  `statement_timeout` of its own, in a transaction: a smaller host takes close to a minute over it, and each slice of the
  patch ran it again after a timeout. Per champion, every statement is short but each row costs a random heap read,
  where the single read scans the table. A failed read is not retried for a minute (`failureBackoff`).
- **The leaderboard's count and rankings moved onto the read cache.** The count was nearly all of what a page of the
  default board cost, recomputed every 30 s for a figure that only sizes the pager. The rankings were not cached at
  all any more: their entry cap dated from a much smaller population, so each page of a sorted board rescanned. Their
  order now moves with the aggregation version; the figures on a row still come from the 30 s response.
- **The leaderboard reads its population once (`LeaderboardPopulation`, #2431).** Every account it can show and their
  mains, per aggregation version: any combination of filters and sorts is then a walk in memory, where each shape used
  to re-run its eligibility at seconds a shape, and rarely came up twice within its cache. The figures behind the stat
  sorts are read once for everyone and narrowed the same way, and the dedication order is scored in memory, which
  retires the 50,000-candidate cap and its truncated tail. A rank-sorted board's first pages stay on SQL, whose order is
  live; past 1,000 rows it reads the population's order, up to a pass old, rather than skip that many rows. The rows of
  a page are always read fresh.
- **The cache's cap went from 1 024 to 32 768 entries**, because a pass alone fills several thousand, twice over while
  it replaces the version readers are on.
- **A pass that does not publish is resumed, and a site let in cold reads the pass (#2807).** A retry on the same stamp
  fills the version the failed attempt started, so it only computes what that attempt left cold, while the version is
  younger than `MaxPassAgeMinutes`. Until a first pass publishes, visitors read the pass begun last, not the stamp: a
  site opened cold by `ReadyBudgetSeconds`, web's own warm-up included, joins the pass's single flights and is served
  what it has computed, instead of running the same reads beside it. Before, each retry started a fresh version and
  every visitor read ran next to the pass's copy of it, the patterns read included.

**Web warms behind the same gate** (`server/plugins/warmup.ts`). Once the API is ready, each worker reads the static
data, renders the main pages a few times and reads what a champion page keeps in memory, for itself, since V8's
optimised code and the Nitro cached functions are per process; one of them then fetches the catalogue's images onto the shared disk. `/api/readyz` answers
`503` `warming` until they have all finished, or `warmupBudgetSeconds` has gone by. The workers report through files in
a directory named after the primary's start time: Nitro's cluster preset owns the primary, which also loads the
plugins and serves nothing, and a restarted container keeps its `/tmp`.

Rejected: a rollup table written by the aggregation lane (#1945). It would make the directory free at boot, but moves
the tree-walk out of the API for a gain the warm-up already gets without a schema change.

Source: #2425, #1945, #1368.

## Every cached Api read goes through one door; an unavailable measurement is a value (2026-11-10)

**Decision.** `ApiCache.GetOrComputeAsync(key, lifetime, compute, ct, size, failureBackoff)` is the one
read-through primitive of the Api: presence-checked cache, a shared single flight whose pass runs detached from
any one caller (the owner waits for it, its scoped `DbContext` being borrowed), a sized entry, and an optional
failure backoff (keyed apart from a versioned key, so a failed read is not retried because the version moved).
`ChampionReadCache` is that door plus the aggregation version; the leaderboard, the in-game lookup, the nav
counts, champion stats, benchmarks, apex cutoffs, region balance, run baselines, activity bounds and the player
performance panel go through it instead of `TryGetValue` + `Store` (+ coalescer, + backoff) by hand. A cached
read kept warm in the background is registered by one helper (`AddWarmCachedRead`). An ops measurement that
fails is a `Measured<T>` from one guard (`Measurements`): logged once, its reason never raw exception text in
production — the patch-coverage and data-quality panels used to echo `ex.Message`.

**Why.** Five caching primitives and four services hand-composing them, each restating the "request-scoped
`DbContext` inside a detached task" caveat; seven more reads with no single flight; the decorator + warm-payload
pair wired by hand four times; eight "measurement unavailable" catch blocks with eight result shapes. — #2575 (F15
of #2481; the warm pass's ambient version is #2577)

