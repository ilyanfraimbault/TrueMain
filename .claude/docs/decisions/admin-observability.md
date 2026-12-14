# Admin portal — observability data

Part of the [decision log](../decisions.md). Format: **Decision** — why — `source`.

## Admin-portal data lives in Mongo, not Postgres (2026-08-01)

**Decision:** everything stored *for the admin portal* belongs in the Mongo observability database
(`truemain_logs`), not in the SQL schema. Postgres keeps the TrueMain product data — matches, accounts,
candidates, aggregates — i.e. what ingestion produces and the public site reads. This finished what #416
(logs), #93 (Riot usage), crashes and #925 (storage snapshots) started: the last two admin-only tables,
`process_runs` and `seed_requests`, moved to Mongo collections of the same names.

Consequences that matter later:

- `process_runs` finally has retention (180 d TTL index on `startedAtUtc`) — the SQL table had none and grew
  forever. `seed_requests` has **no** TTL: it is a functional operator queue, not telemetry, and its store
  **throws** when Mongo is unconfigured instead of silently dropping an operator's request (the
  observability stores no-op by design).
- The ManualSeed claim (`Pending→Resolving`) is a single guarded Mongo update — same no-TOCTOU semantics the
  SQL `ExecuteUpdate` gave. The Riot-ID idempotency check uses a strength-2 collation (case-insensitive,
  accent-sensitive) instead of escaped ILIKE.
- Seed requests and process runs each have one transition table, and every store write is filtered on the
  source status it allows (#2474): `SeedRequestTransitions` (Pending→Resolving, Resolving→{Pending, Ingested,
  Failed}; the terminal writes only leave Resolving), `ProcessRunStatusExtensions` (only Running moves, and
  only to a terminal status — a late finalize never turns Abandoned into Success). The lane that runs
  ManualSeed returns every `Resolving` request to `Pending` at boot, like the run and match-claim
  reconciles: it is single-instance, so a claim at boot is a dead predecessor's. A failure after the SQL
  writes committed gives the claim back instead of marking the request `Failed`. The stale→Abandoned rule
  (`ProcessRunStaleness`) lives in Data and every store count judges the effective status, so a dead host's
  Running row counts toward the failure streak that opens the per-process alert. Mongo-only, no schema change.
- Run summaries are stored as **raw JSON text** (`summaryJson`), not nested BSON, so what the admin renders
  is byte-identical to what the recorder serialized — no BSON→JSON number reshaping.
- Documents store Guids and enum names as plain strings, deliberately: shell-readable, and the one-shot
  SQL→Mongo backfill stays a dumb `row_to_json` transform.
- The SQL tables were **not dropped in the same PR**: the code switch shipped first (no schema change, no
  compiled-model churn), the historical rows were copied preprod/prod once the frozen tables had no writers,
  and a follow-up PR drops the tables + regenerates the compiled model (#1244, which also dropped `personas`).

**The disk figure sums Postgres and Mongo, because there is one disk** (#1023). The panel and the forecast
measured Postgres only, while Mongo holds the logs, crashes, audit events, Riot rollups, process runs and seed
requests — two of those (`audit_events`, `seed_requests`) with **no TTL at all**, i.e. the collections most
likely to surprise us were exactly the ones nothing watched. Verified on prod before building: every named
volume uses the default local driver and lands on a single `/dev/sda1` (193 GB), so the saturation date was
optimistic by construction. The daily rollup therefore takes one reading per engine and **sums** them; taking
the max — which is what grouping by day alone did — would have reported whichever engine is larger as the
disk. The snapshot grain gains an `engine` discriminator, and the upsert key becomes `(day, engine, name)`:
`process_runs` and `seed_requests` existed as both a (frozen) Postgres table and a Mongo collection (until #1244), so without
it one engine's reading would overwrite the other's every day. Pre-#1023 documents are stamped `postgres`
on the next index pass — they are Postgres readings by construction, and leaving the field absent would make
the engine-filtered upsert insert a *second* document for the same day and table, silently doubling it.

**A step change in what is measured is not growth, so the forecast restarts at it** (#1023). The day Mongo
first gets measured adds its whole footprint at once. Fitted whole, the series reads that one-off jump as a
daily rate and predicts a saturation that is not coming. The forecast is therefore fitted only over the
trailing days that measure the *same set of engines* as the most recent one — so it goes absent for three
days after the change, which is a state the panel already explains, rather than confidently wrong for ninety.
Splicing the series or backfilling a Mongo number for days nobody measured were both rejected: the honest
answer to "we changed the instrument" is a gap, not a reconstruction.

**Ingestion throughput is measured from the run summaries, not from `matches.CreatedAtUtc`** (#1025). The
overview's existing chart buckets `GameStartTimeUtc` — when the games were *played* — which is a property of
the player population: it barely moves when ingestion stalls, and a backfill makes it grow in the past. The
portal therefore carried no signal for "did the pipeline keep up", which is exactly what the two retention
crash-loops (#982, #988) needed. `matches.CreatedAtUtc` exists and is the obvious source, but retention deletes
out-of-window and non-tracked-queue matches, so an old bucket shrinks over time and the curve rewrites its own
history. The `MatchIngestion` run summaries in Mongo are retention-proof by construction: deleting a match does
not rewrite the run that ingested it. The cost is a 180-day ceiling (the `process_runs` TTL), which the
response reports so the panel states the bound rather than drawing the tail beyond it as zero ingestion.
The two charts stay side by side and separately labelled — they answer different questions and merging them
would lose one.

**The counters are summed in memory because the summary is stored as opaque JSON text** (#1025).
`ProcessRunDocument.SummaryJson` is a string on purpose (#990: the admin receives byte-identical bytes to what
the recorder wrote), so Mongo cannot `$sum` a field inside it. The split is the one that plays to each side:
the server does the indexed `(processName, startedAtUtc)` range scan and projects two fields, the read parses
and does the arithmetic. Three consequences are deliberate. A run with **no** summary — failed, abandoned, or a
no-work pass whose shape differs — still counts as an attempt with absent counters, because dropping it would
make a crash-looping ingestor read as an idle one. Quiet periods **inside** the observed range are zero-filled,
since a stalled pipeline is the thing the chart exists to show. And nothing is filled **before** the oldest
surviving run: that period was not measured, and zeros there would assert a repose we have no record of.

**The candidate funnel measures Validated and Demoted, its only exit and only negative outcome** (#1024).
The issue asked for a rejection counter, on the reading that rejections were the funnel's missing outcome. They
were not missing — they did not exist: `MainCandidateStatus.Rejected` was read in five places (the pruning
predicate, the harvest's refusal to resurrect, the manual seed's requeue list, the admin filter, the overview
breakdown) and **assigned in none**, so the `Rejected` bucket the portal had always shown was structurally zero.
Adding the requested counter would have shipped a permanently flat series dressed as a measurement. What the
funnel genuinely lacked was its *exit*: `AccountValidationService` promotes Processing → Validated without
feeding any summary counter, so nothing recorded how many accounts cleared ingestion. That counter
(`MatchIngestionSummary.AccountsValidated`) is what got added, alongside `MainAnalysisSummary.DemotedAccounts`,
which already existed and is the pipeline's only real negative outcome. Whether a rejection verdict should
exist at all was a product question, left to #1029 rather than smuggled into a chart; #1029 removed the status
(`decisions/product-mains.md`).

**A forward-only counter renders as absent, not as zero, and key presence is what says which** (#1024).
`accountsValidated` did not exist before this deploy, so every `MatchIngestion` run already in the 180-day
window lacks the key. Summing absent-as-zero would have drawn months of "the pipeline validated nobody", which
is the exact failure #924 named. The series therefore reports the *first run whose summary carried the key* and
nulls every bucket before it. The boundary is global rather than per-bucket on purpose: past it, a period whose
only runs were no-work passes really did validate nothing, and a null there would hide a genuine stall behind
the same signal used for "not instrumented yet".

**`ValidatedAtUtc` had never been written in production, and the queue-latency snapshot is why that surfaced**
(#1024). The column, its migration and its API field had shipped long ago, but every Validated transition went
through `SetStatusForAccountAsync`, whose `ExecuteUpdateAsync` sets `Status` and nothing else — so the column
was null on every row, and the admin's candidate detail had been rendering an em dash for it since it existed.
The promotion now goes through a dedicated `MarkValidatedForAccountAsync` that stamps both in one statement,
rather than a flag on the generic setter: this is the only transition that owns that column. One behavioural
consequence is deliberate and was previously dead code — `PruneStaleNeverPromotedAsync` filters on
`ValidatedAtUtc == null`, so a candidate that was validated and later demoted is now genuinely exempt from the
stale prune, which is what "never promoted" always claimed to mean.

**Queue latency is a snapshot over retained rows and is labelled as one, rather than being faked into a series**
(#1024). `main_candidates` carries the three timestamps, so percentiles per past week look computable — but
retention prunes stale candidates, so any historical bucket would be computed over a survivor set that keeps
shrinking. The snapshot is the honest version of what those columns can answer, and it ships with its own bias
stated (pruning skews the survivors towards candidates that moved) and its sample count next to each percentile.
It takes no window parameter, which is the API making the same point structurally: there is no period to select.

**The candidate stock is snapshotted hourly, because it cannot be reconstructed afterwards.**
The funnel (#1024) measures flow from the run summaries and the status list measures the stock, but only right
now. The level over time is neither: a period that promotes everything it scores leaves the level flat, and so
does a pipeline that has stopped. Deriving it from `main_candidates` after the fact is impossible in principle,
not merely unimplemented — there is no `QueuedAtUtc`, so Scored and Queued are indistinguishable in the past,
and pruning and the demotion drain delete rows, so every past level would be understated by whatever has since
been removed. Hourly rather than daily because two of the six statuses are transient by construction: Scoring
drains the whole `New` backlog each run and `Processing` is a claim held for one ingestion pass, so a daily
reading shows both at 0 forever and can say nothing about scoring falling behind or leases not being reaped
(#1344). The platform stays in the key though the panel sums it away — the per-region split is the subject of
#1149/#1150, and a stock summed at write time could never be broken back down — #1403.

**A recorded zero is a measurement; an unmeasured period is absent.**
The candidate-stock snapshot writes every status for every observed platform, zeros included, because `New: 0`
is the healthy state (scoring drained its backlog) and has to stay distinguishable from an hour nobody
measured. On the read side the inverse holds: periods with no snapshot are left out of the payload entirely,
and the chart expands them back onto the period grid with undefined values so an outage stays a gap in the
curve. Joining across it would draw the one shape that reads as "nothing happened" over what was a stall —
#1403, #924.

**A stock is sampled across time and summed across platforms — never the other way round.**
A period holding several hourly readings reports its last one; adding two readings of the same 419,000 queued
candidates would report 838,000 of them. Within one reading the per-platform counts *are* summed, because those
are disjoint populations at a single instant. The two reductions are not interchangeable, which is why the
query service does them in that order and the tests pin it — #1403.

**The candidate level is charted in rows or accounts, with the unit stated; accounts are snapshotted, not derived at read time.**
A candidate row is one (platform, PUUID, champion), so a row count moves whenever rows per account do: when the
queue cap (#1361) started demoting all but each account's best champion, Validated rows fell ~4x overnight while
accounts validated per day did not move, and the chart read as if intake had stopped. The state chart therefore
offers both units, names the selected one in its title and latest-reading line, and prints rows per account
under it — that ratio is what tells a throughput change from a change in rows per account. The accounts figure
(distinct `(PlatformId, Puuid)` per status and platform) is written into the same hourly snapshot document
rather than computed at read time, for the same reason the level itself is snapshotted: a past reading cannot be
recomputed from the rows that survive today. Summed across platforms (disjoint), never across statuses (an
account can hold candidates in several). Snapshots recorded before the field read as unmeasured, not 0, and an
hour where any platform lacks it reports no accounts at all rather than a sum missing a region — #1534.

**Daily storage snapshots go to Mongo and are keyed on the day, not the run.**
Storage history is append-only, time-ordered, ops-only telemetry with no relational joins — the exact
criteria that put logs and metrics in Mongo below — and a native TTL index prunes it for free instead of
needing its own retention arm in `MatchDataRetentionProcess`. Keying the document on `(day, table)` rather
than on the capture instant is what makes the writer safe to run every pipeline pass: prod runs the ingestor
`RunOnce` + `restart: unless-stopped`, so it re-runs back-to-back many times a day, and a day-keyed upsert
turns that into "refresh today's reading" instead of "append another point". No scheduler, no "have I run
today" guard, and a container restart can neither lose nor duplicate a day — #925.

**The disk forecast is absent rather than approximate when the data can't support it.**
It declines to project on fewer than 3 days of history, on flat or shrinking storage, on a crossing more than
a century out, and when no disk capacity is configured; the panel prints which of those applies. A forecast is
the one number on the admin that is invented rather than measured, and an operator who cannot tell a fitted
date from a placeholder will either ignore all of them or act on a fabricated one. Related: the projected
figure is measured `pg_database_size`, not the sum of `pg_total_relation_size` over public tables — the sum
excludes catalogs and would under-report what actually fills the volume that #680 filled — #925.

**Logs and metrics live in MongoDB, not Postgres, with two different guarantees.**
Mongo has native TTL retention and suits append-heavy time-ordered payloads. `logs` is lossy (bounded channel,
batched, drop-on-overflow — fine for diagnostics); `audit_events` is lossless and synchronous. Existing
Postgres log rows were deliberately not migrated — #416.

**Ops logs are signal-only: Polly retry noise is not persisted, domain events are.**
Every Riot 429 emitted `Execution attempt` + `OnRetry` warning pairs — dozens per minute while rate-limited —
burying everything useful — #444. This does not apply to `riot_api_call_rollups`: that collection exists
specifically to count every physical attempt including retried 429s (#93), a different data path from the
structured logs #444 is about.

**Riot API caller attribution uses an `AsyncLocal` ambient context, mirroring `IterationContext`.**
`riot_api_call_rollups` needed a "who spent this budget" dimension (#1035) but the three typed Riot clients
are shared `HttpClient`s across every `IIngestorProcess`, so there is no per-caller `HttpClient` to key on.
`Worker.RunModeAsync` opens a call scope (`ICallerContext.BeginCall(process.Name)`) around each process's
`RunCoreAsync`, the same shape `IterationContext` already uses for the pass-level iteration id; the metrics
handler reads it ambiently. The rollup's upsert key widened from `(bucket, endpoint, statusCode)` to include
`callerProcess`, so the unique index had to be dropped and recreated (`MongoLogContext.EnsureRiotApiCallIndexesAsync`)
rather than just adding a field — two different callers in the same minute/endpoint/status are two documents,
which the old 3-field unique index would have rejected as a duplicate key.

**The budget-headroom estimate (#1035) requires 24h of rollup history before it will extrapolate, and picks
the app rate-limit window with the smallest daily ceiling as "binding".**
Riot returns several simultaneous app-limit windows (e.g. `20:1,100:120`); the one that binds first under
sustained load is the smallest `limit * 86400 / windowSeconds`, not the one with the highest current-instant
usage ratio (that's what the existing app-rate-limit card already shows). Below 24h of observed history the
page renders an explicit "not enough data" state instead of extrapolating a daily cost from a thin window —
same reasoning as the disk forecast's absent state below. Implementation:
`RiotApiUsageQueryService.BuildHeadroom`/`ResolveBindingLimit` (`internal static`, unit-tested directly).

**Since #1894 the estimate is computed per routing host, and the tightest host binds.** Riot meters each
routing host separately (#1458), so the original figure — the app's total 7-day volume against the limit of
whichever host answered last — described no real budget. Each host's calls/day, from route-keyed rollups
only, is divided by tracked accounts and set against the binding window of the limit *that host* advertised;
the host with the fewest additional accounts caps the headline and is named, on the tab and on the `/health`
tile alike. New accounts are assumed to cost each host what the current ones do (the current regional mix).
The 24h guard now counts route-keyed history only, rates are measured over the covered span rather than the
nominal 7 days, calls whose host could not be read belong to no budget and are left out, and a host with no
parseable limit header keeps its cost row but cannot bind.

## The configuration viewer is an allow-list, and each host reports itself (2026-08-08)

**Decision:** `/ops/configuration` (#1034) exposes sections through a hand-declared allow-list
(`EffectiveConfigurationCatalog`) that names an options type and, when needed, an explicit
`IncludeProperties` subset — never a full options dump filtered for secrets afterward. A deny-list is one
forgotten property away from returning the Riot key, connection string or `X-Ops-Key`, and the property
that leaks is always the one added after the filter was written. A name-shaped backstop
(`EffectiveConfigurationRedaction.IsSecretName`) drops anything credential-shaped that slips into a
catalog entry anyway, and a unit test walks both production catalogs asserting that backstop never has to
fire — so a new section with a secret-shaped property fails a test, not a review.

**The Api and the Ingestor report themselves through two different mechanisms, on purpose.** The Api reads
its own `IOptions<T>` live, on every request — it can introspect its own container, so there is nothing to
cache. The Ingestor cannot be introspected by the Api (different container, and its options classes live
in an assembly the Api does not reference), so it publishes a snapshot of its bound options to Mongo
(`effective_configuration`, one document per process, **overwritten** at every boot — it runs `RunOnce` +
`restart: unless-stopped`, many boots a day, and the page wants "what is it running now", not a log of
every past boot) via a boot-time `IHostedService`, registered ahead of the pipeline's own worker since a
fast `RunOnce` pass can end the process before a later-registered service would run. Consequence: the
Ingestor's "as of" timestamp can be older than the page load without meaning anything is stale, while the
Api's is always "now" — the page states this per process rather than presenting both timestamps the same
way.

**"Servable" is a share of the settled patches' median, never an absolute line count.** The patch-coverage
verdict (#1033) asks whether enough `(champion, lane)` lines clear `ChampionsList:MinSampleGames` for the
directory and tier list to mean anything — and the honest bar for that moves with the corpus. The number of
lines clearing ten games grows every time tracked accounts are added, so a hard-coded "300 lines" would read
permanently green on production and permanently red on preprod, which is the same as having no check. The bar
is therefore `PatchCoverage:ServableLinesRatio` (0.6) of the **median of the patches strictly older than the
one being served** — the settled ones. The served patch and anything newer are excluded from their own
reference on purpose: a still-filling patch dragged into the median pulls the bar down to whatever it
currently is, and the check goes green on an empty patch. That is the same "the edge patch is not comparable"
rule the patch-volume detector already applies (#924). `PatchCoverage:ServableLinesMinimum` is the fallback
when a database holds a single patch (preprod's normal state) — crude, and still an answer rather than a
shrug.

**A fold that shipped mid-corpus reports `null`, never `0`, on the patches it predates.** Raw match payloads
are not kept, so #920's bans and #957's per-opponent spikes can never be backfilled: their absence on an older
patch is a property of when the fold shipped, not a failure. Printing `0 rows` there sends an operator hunting
a bug that does not exist, so the read model carries `measured: false` with the first patch the fold ever
wrote a row on, and the page prints "not measured before *patch*" **in place of** the counts rather than
beside them. The first-measured patch falls out of the same grouped scan that produces the per-patch numbers,
so distinguishing the two costs nothing — `PatchCoverageQueryService`, #1033.

**The patch-coverage page's current patch is the directory's own answer, never a second resolution.** The page
used to take the newest patch holding any aggregate row, while the patch-less public reads serve the newest one
clearing `ChampionsList:MinServablePatchLines` (#1109): right after a patch landed, it described as served a
patch the site was not on. It now asks `IChampionSummariesQueryService.GetServedPatchAsync`, the directory's
cached resolution itself, rather than re-implementing the rule, so the two cannot drift again; the headline
names every newer patch the site declined and why (unaggregated, or short of the servable bar) — #2799.

## The pipeline chain is drawn per lane, not as one flat list (2026-09-02)

**The chain view groups an iteration's runs by the lane that ran them, and shows each lane at its own newest
iteration.** The panel was built when a pass ran all 20 steps: it drew `PIPELINE_CHAIN` in full and annotated
whatever the iteration did not contain as `notRun`. Since #1362 an iteration belongs to *one* lane, so on a
two-lane deployment every pass painted the other lane's dozen steps as grey "Not run" chips — a claim that is
simply false, and one that pushed the two lanes into looking like one broken pass. Grouping says the true
thing instead, and the tree it produces (chain → lane → steps) is also the shape the operator reasons in: the
lanes are what run concurrently.

Three details. **A `Full` iteration lights up both branches**, so prod's current topology renders under the
same code path rather than a special case — the branches are the pipeline's shape, not the deployment's.
**The top block reads each lane's newest pass** (`GET /ops/process-iterations/latest`, #2547): the lanes have
different cadences (preprod runs about three fetch passes per aggregate pass), so the slower lane's newest
iteration sits a few positions down a newest-first list, and showing "the newest iteration" would hide whichever
lane started earlier. **A branch still in flight has no duration**: a running run's `finishedAtUtc` is `null`
(#2547; the store mirrors its start there so the iteration's last-activity stamp advances, which used to make a
lane running for minutes read as `0ms`).

The lanes and their steps come from the API's pipeline catalog (`GET /ops/pipeline`, `Data/Pipeline/PipelineCatalog.cs`,
#2488), read once per session (`usePipelineCatalog`, #2556) — the admin used to keep a copy of each, and a step
missing from a copied lane was not misplaced, it stopped being drawn at all. A run whose process no lane declares
(an older pass of a retired step, or every run while the catalog has not loaded) still renders, in a trailing
branch under its raw name — #1399, #1362, #1314.

## An admin number is either actionable or it is not printed (2026-09-03)

**The below-floor list on `/patch-coverage` names a champion's primary lane only, and `/champions` has no
`Ext. samples` column.** Both were true numbers that answered nothing, and they failed in the same way: a
figure that is 0 (or noise) on every row trains an operator to skip the panel it lives in.

The below-floor list exists to give a thin patch a **cause** — "16.17 is four lines short, here is which
ones". Measured on production, of the 146 below-floor lines on 16.16 and the 194 on 16.17, **not one** was on
the champion's most-played lane of that patch: they are one-game Kai'Sa TOPs and Riven UTILITYs, short of
games because nobody plays the champion there, not because the patch is short of matches. Naming them buried
the lines that were genuinely two games off under a wall of picks no amount of ingestion will ever move. The
primary lane is read off the patch's own lines (the lane holding the most of the champion's games there),
never from a hard-coded role: the patch a champion is being flexed on is exactly the case a fixed role gets
wrong. It lives in `ChampionDirectoryLines` with the definition of a line itself, not in the query service —
the same reason the line count does.

`belowFloorCount` now counts what the list is drawn from rather than every line under the floor, and the tail
is **derived** rather than carried in a second field: every below-floor line is `lines - linesPastFloor`, both
of which the card already prints, so the off-role remainder is a subtraction the page states in its own
sentence. Dropping the difference silently was the one option ruled out — a number that quietly stops adding
up is how a page loses trust. When every below-floor line is off-role, that sentence *is* the section: an
empty list under "146 lines below the floor" reads as a bug, and "no champion is short of games on its own
lane" is the answer.

Two follow-ups from reading it in preprod. The list is drawn on **the current patch only**: it is a to-do,
and the only patch anything can still be done about is the one the site serves. An abandoned patch has every
champion a game or two short, so its card printed 51 names carrying one game each — and a reader who had
scrolled past the card's heading took them for the served patch's, which is how a champion sitting on 738
games of the live patch appeared to be nine short of the floor. And each line prints `3 / 10 games` rather
than `3 · 7 short`: a shortfall against a bar the row does not state is not a number anyone can read.

`Ext. samples` counted the mains that only cleared the *relaxed* per-champion play-rate threshold (#407) —
a diagnostic of the coverage relaxation, not a property of the champion. On production that is 111 rows out
of 68 056 mains, at most 5 for any one champion and exactly 0 for 123 of the 173, so as a sortable column it
was a column of zeros with no label saying what it measured. It now rides under the **Mains** figure it
qualifies, as "N relaxed", rendered only when non-zero and explained in the panel's info popover. The
`/ops/stats/champions` payload is unchanged: the field was never the problem — #1442, #1033, #407.

## Request failures reach the ops logs as counted signal, not as request logging (2026-09-14)

**Decision:** the API reports four request-side outcomes as ops events, so they reach the Logs page at its
default Warning floor: `RateLimitRejected`, `RequestFailed` (a 5xx answer), `RequestAborted` (the client gave up)
and `LogRecordsDropped` (the log channel itself overflowed). A row written during a request carries that request —
method, path, status, duration and `traceId` — in its own fields. Successful and 4xx requests are still not
logged — #1555.

Preparing a 200-visitor load test showed that none of the errors such a test provokes would have been visible.
A 429 was reported at Debug. A 5xx left the framework's "unhandled exception" line with no path. An abandoned
request left nothing. And when the bounded channel overflowed, it evicted the oldest records — a burst's first
and most useful errors — without a trace.

- **A 429 flood costs a handful of rows, not one per rejection.** Each partition (visitor) gets one row the first
  time it is rejected in a window, carrying the request that tripped the limit; every rejection is counted, and
  when the window closes one row per partition rejected more than once states the exact count. At most 50 such
  rows are written per window, plus one totalling the rest. One row per 429 would have made the flood evict
  everything else from the channel — the failure this work exists to expose.
- **5xx and aborts are logged by the outermost middleware, ahead of the exception handler**, so it sees the 500
  that handler writes. The handler's line keeps the exception, this row carries the request, and the traceId
  joins them. That traceId is `HttpContext.TraceIdentifier` — what ProblemDetails hands the client — not the W3C
  activity id, which would match nothing a user can quote.
- **Rows written by anything else during a request pick the request up from the hosting scope**
  (`RequestId`, `RequestPath`): the Mongo provider now reads external scopes instead of discarding them, so EF
  and framework errors gain a path too. A template that names a field wins over the scope.
- **Dropping stays the channel's overload policy; dropping silently does not.** The channel counts what it
  evicts, and the sink writes the count as a row built directly into the batch — logging it would feed the
  full channel.
- Npgsql's own logger is wired to the host's, so failures below EF Core (connection, pool, protocol) are no
  longer invisible.

This stays inside "signal-only" (#444): nothing here records a request that went well.

## The frontends report their server errors through the API, with a key of their own (2026-09-15)

**Decision:** the public site's and the admin portal's servers forward their own failures to
`POST /internal/logs`, which writes them to the same log channel as the API's rows, under process `Web` or
`Admin` — #1556.

What reaches the Logs page from them: every request their server failed with a 5xx — a render error, a handler
that threw, a proxy that could not reach the API (`FrontendServerError`) — and every 429 or 5xx the API answered
through their proxies (`FrontendUpstreamErrors`). Until then all of it went to container output only, so a load
test that saturated the web tier would have left the admin page looking healthy.

- **Through the API, not straight into Mongo.** The frontends have no Mongo connection and should not get one;
  the API already owns the channel with its batching, truncation and drop accounting, and forwarded rows go
  through exactly that path.
- **A dedicated key, and an optional one.** The public site's server is the most exposed process in the stack;
  it gets the right to write its own rows, not the ops key. An environment without a key has the whole path off
  instead of a failing deploy.
- **What a key holder can write is bounded.** Process allow-list (`Web`/`Admin`, so `Api` and `Ingestor` rows
  cannot be forged), event allow-list, Warning and above only, 50 entries, capped lengths, timestamps clamped to
  the server clock. The public `/api` proxy refuses `/internal` after decoding, dot-segment removal and
  case-folding, since ASP.NET would route every one of those variants.
- **Aggregated before sending, dropped rather than retried.** Identical errors fold into one entry with a count
  per 5-second flush, distinct ones are bounded (the excess becomes one warning), and a failed send is dropped.
  The forwarder is busiest precisely when the API is struggling, and a retry would add to the load it reports.
- **Route templates, not paths** (`/api/truemains/{nameTag}/matches`): aggregatable, and free of player names and
  query values.

## A request the client abandoned is reported by the frontend that saw it, and cancels its API call (2026-09-15)

**Decision:** the public site's and the admin's servers report every page or API request a client left before
it was answered as `FrontendRequestAborted`, counted per route template like their other errors, and their
proxies cancel the API call with the client — #1569.

- **Why.** The 200-visitor load test ended with about 2,000 requests the edge proxy logged as abandoned and a
  single `RequestAborted` row: the proxies kept calling the API after the visitor left, so the API never saw an
  abort, and nothing on the frontend side wrote one. Those orphan calls also held database connections while the
  pool was saturated.
- **Watched on the response, not the request.** A response closed before it finished is the one signal that
  holds for every client and every Node version; the request's own `close` also fires on a normal end.
- **Bundles and images are left out** (paths under `/_`): a visitor leaving a page abandons dozens of them at
  once, and their hashed paths would each become a route.
- **A cancelled proxy call returns quietly.** It is not a failure to report as `FrontendServerError`; the
  abandonment is already counted.

## The edge's own failures are relayed by the admin from Caddy's error log (2026-10-24)

**Decision:** the edge Caddy streams its error log (`http.log.error`) as JSON lines over TCP to the admin's
server, which reports each 5xx the edge generated itself as `EdgeProxyError` under process `Edge`, counted per
site, status and error, through the existing forwarder and `POST /internal/logs` — #1580.

- **Why.** A 502 from the edge (a dial timeout to a saturated web container, #1570) reaches no process that
  logs: the 200-visitor run produced over 20,000 of them and not one row. Caddy's access log was the only trace.
- **The admin, not the site and not a sidecar.** The site is the server that fails in that incident, so it
  cannot be the receiver. A sidecar in the edge project would need its own image or inline code and the ingest
  key; the admin already sits on the edge's network with the forwarder, its aggregation and the key. The API is
  not on that network and stays off it.
- **Caddy's `output net`, not a file reader.** The edge is its own Docker Manager project, so sharing a log file
  with the app stack would mean a cross-project volume; reading `docker logs` would mean the Docker socket.
- **Lossy, like the rest of forwarding.** While the admin is down, Caddy falls back to writing those lines to its
  stderr, and they are not counted. That window is a deploy or an admin outage; the access log still has them.
- **Bounded.** Caddy deletes the client address and headers before the line leaves it; the site comes from the
  logger name in the config (`log web`), never from the request; the API accepts `EdgeProxyError` only under
  `Edge` and nothing else under `Edge`, so neither frontend's rows and the edge's can pass for one another. The
  relay port is unauthenticated, reachable only from the edge network, and can write nothing but those rows.

## The Ingestor's own meter is folded into Mongo, with no OpenTelemetry pipeline (2026-10-05)

**Decision:** the `TrueMain.Ingestor` meter (`IngestorMetrics`) is collected by a `MeterListener` in the Ingestor
(`IngestorMeterExporter`) that folds every measurement into per-minute rollups — one document per minute,
instrument and tag set, in `meter_rollups` — read back by `GET /ops/ingestor-metrics` and drawn at the bottom of
the Riot API tab of `/processes`. No OpenTelemetry exporter, no tracing — product owner, #1636.

- **Why.** The meter had been declared with nothing collecting it: run failures, rate-limit waits and 429s were
  recorded into the void. A Prometheus endpoint or an OTLP collector would need a scraper or a collector and more
  containers on a VPS that has no room for them, and the admin portal already reads every other observability
  figure from Mongo (#416).
- **Generic on both ends.** The rollup carries the instrument's own name, kind, unit and description, and the admin
  card draws whatever instruments the payload holds, so a new instrument on the meter is visible with no change
  outside `IngestorMetrics`.
- **Only this host's meter.** The listener matches the meter by name *and* by the `IMeterFactory` that created it:
  a listener is process-global, and a same-named meter from another factory must not leak in.
- **Lossy by design.** A failed flush drops its minute and logs a warning; telemetry is the one thing the pipeline
  may lose. The exporter is registered before the `Worker`, so it stops after it and the final flush carries the
  last pass; that flush gets 5 seconds, so a hung Mongo costs a minute of telemetry rather than the shutdown.
- **Absent, not zero.** An instrument with no rollup in the window is not listed; with no rollup retained at all the
  card says nothing was measured (#924).
- **Hot-path logs are source-generated** in the same change: the rate limiter, match ingestion (process, claim,
  validation, timelines) and the per-account lines of account refresh and main activity go through
  `[LoggerMessage]` methods, the two ops events among them keeping their `OpsEvents` id and name
  (`OpsEvents.Ids` holds the constants the attribute needs).

## The ops scripts report their runs into `process_runs` (2026-10-19)

**Decision:** the ops scripts kept outside the repo — the persona scraper and the OTP seeder — report each run to
the ops API: `POST /ops/process-runs` starts it, `POST /ops/process-runs/{id}/heartbeat` keeps it alive with its
current summary, `POST /ops/process-runs/{id}/finish` closes it as Success, Failed or Cancelled. The runs land in
`process_runs` beside the Ingestor's and the admin Processes page shows them on a **Scrapers** tab
(`?view=scrapers`) — product owner, #2119.

- **Why `process_runs`.** A run with a start, a heartbeat, a terminal status and an opaque JSON summary is exactly
  what that collection already models: the runs table, the slide-over, the 180 d TTL and the stale-heartbeat rule
  (a Running run silent for two minutes reads as Abandoned, so a host that dies is visible) all apply unchanged.
  A second collection would have duplicated each of them.
- **Allow-listed names, guarded writes.** The API only starts runs of `PersonaScraper` and `OtpSeeder`
  (`ExternalProcessRunService.ExternalProcessNames`), and heartbeats or finishes only a Running run of one of
  them: the ops key cannot forge or close an Ingestor run. A finished run answers 409, so a late retry cannot
  rewrite an outcome. The summary is a JSON object of at most 64 KiB: a report, not a log.
- **One summary convention, read by the admin.** `steps` (each phase with `name`, optional `label`, `status`
  running/done/failed/skipped, its start/finish and its own `counters`), `currentStep` and a `progress` gauge
  (`done`, `total`, `label`, `etaSeconds`) for the phase in flight; since #2125 also `run` (`kind` — weekly / sweep /
  targeted / manual —, `version`, `args`: the invocation as asked, not every default), `results` (labelled groups of
  headline numbers, each item with an optional `success`/`warning`/`error` tone) and `errors` (per source: `count`,
  the `last` few messages, `blocked` when the source was dropped). Every other key is the run's report, rendered
  as-is. A summary that ignores the convention still renders whole.
- **The card answers the operator's questions first** (#2125): what kind of run and how it was invoked (header
  line), how far and how long left (progress + ETA on the step in flight), what it produced (results grid), what
  went wrong (errors block, with the last messages) — the full report stays one click away.
- **The scripts never depend on it.** Reporting is best-effort: a script whose API call fails keeps working and
  logs the failure. The run's report on its host stays the reference.
- **Not on `/health`.** The pipeline-health verdict lists the Ingestor's processes only; a weekly scraper is not
  pipeline health, and its own tab answers "is it running, where is it, what did it do".

## Iterations are paged from a header per pass, not grouped from the runs (2026-10-19)

**`process_iterations` holds one header per pipeline pass (`_id` = iteration id, earliest `startedAtUtc`,
`jobMode`), and `GET /ops/process-iterations` pages it; the runs are loaded for the page's iterations only.**
The endpoint used to group the whole `process_runs` collection on every request and page the grouped result,
so its cost followed the 180-day history rather than the page: on 2026-10-19 preprod read all 158k runs (73 MB)
to show 8 iterations, about 8 s in Mongo on the throttled VM, and the Processes page ran it twice per load plus
once every 30 s for the live chain. The header makes the page an index read and the total an index count.

- **Written by the store, not by the Worker.** `ProcessRunStore.InsertAsync` upserts the header of every
  iteration-stamped run (`$min` on the start, `jobMode` on insert), so an iteration has a header exactly when it
  has a run — the definition the grouping had — and the recorder's fallback insert is covered for free.
- **In flight is still read off the runs.** `finishedOnly` leaves out the passes holding a `Running` run with a
  fresh heartbeat, found through a partial index over `Running` runs; a header carries no status that a dead
  host could leave stale.
- **Backfilled once, by the first read.** When the oldest iteration-stamped run predates the oldest header by
  more than two days, one `$group` over the runs is merged into the headers (`keepExisting`). The margin keeps
  the leftover runs of a pass whose header the shared 180-day TTL reaped a moment earlier from re-triggering the
  scan. #2124

## The Aggregation panel prints estimates and index probes, never a pass over a fold table (2026-10-26)

**Decision:** `GET /ops/stats/aggregations` reads every Postgres figure from the catalog or an index: table rows are
the planner's estimate (`reltuples` scaled to the table's current size, the cockpit's raw-corpus read, since #2800; shown `≈`), distinct champions an index skip scan
on `ChampionId` (mains: the active-main partial index), and the two backlogs counts over partial indexes holding
only the pending rows (`IX_matches_synergy_pending`, and `IX_match_participants_elo_bracket_pending`, added for it).
Distinct patches and the per-family newest-row timestamp were **dropped**, and the payload is cached two minutes. #2303

- **Why.** The page took over a minute cold: exact `count(*)`, `DISTINCT` and `max()` over every fold table,
  sequentially, and the elo backlog walked the whole tracked-participant index to count a few thousand rows.
  None of those figures needs exactness to be acted on.
- **Why drop rather than estimate patches and freshness.** No fold table is indexed on its patch or timestamp
  column, so either figure is a full scan or a guess. `/patch-coverage` already measures every fold per patch, and
  the producing process's last success says when the family last wrote — the "Last aggregation" tile reads that
  now. Same rule as #1442: a figure that is not acted on is not paid for.

## Ops request latency is measured by the Api, per route template, into per-minute histograms (2026-10-26)

**Decision:** the Api times every request that routes to an `/ops/*` endpoint and folds it into
`request_latency_rollups` — one document per minute, route template and method, carrying count, sum, max,
timeouts, 5xx and a fixed histogram of duration buckets. `GET /ops/request-latency?window=24h|7d` reads p50/p95
off the summed histogram; the admin shows it as the *Performance* tab of `/processes` — #2307, epic #2300.

- **Why.** Nothing said which admin reads were slow: #2300's list came from timing every endpoint by hand, and
  slow paths regressed silently (#2132 fixed pipeline-health, the Overview kept the same pattern).
- **A fixed histogram, not stored samples or exact percentiles.** Percentiles do not add across minutes; bucket
  counts do. The bounds (10 ms to 30 s, dense around 1 s and 5 s) are part of the stored format — changing them
  is a new collection. The estimate interpolates inside a bucket and never exceeds the measured max.
- **Route templates, not paths**, like the frontends' error forwarding (#1556): `/ops/accounts/{puuid}` is one
  row, and no account id is stored.
- **Server-side only.** The figure starts when the request reaches the Api; the admin proxy's hop and the
  browser are not in it. A client that gave up, a cancellation, a 408/504 count as timeouts; other 5xx as server
  errors — never both.
- **Buffered, bounded, dropped rather than retried.** The middleware updates an in-memory fold under a lock no
  I/O holds; a background flusher writes it every 30 s and on shutdown. Past 2,000 pending keys a new key is
  dropped, and a failed write is dropped too; both are counted and shown on the tab (measured but not persisted
  since the Api started), so a gap never reads as a quiet route.
- **Retention 30 days**, a TTL on `bucketStartUtc` like the Riot and meter rollups
  (`MongoLogging:RequestLatencyRetention`).
- **Slow = p95 over 1 s**, the epic's target; the tab sorts by p95 and badges those routes.

## The cockpit payloads are kept warm, only while someone reads them (2026-10-26)

**Decision:** pipeline health, the data-quality detectors, the Overview counters, the aggregation stats and the patch
coverage are recomputed in the background by one hosted service (`CockpitCacheRefresher`) shortly before their cache
goes stale (75 % of the TTL), and a value older than its TTL is **served stale, with its own computed-at time**, while
the refresher catches up. Only a payload with no value at all makes the operator's click wait. The detector suite,
which used to run on every call, is cached one minute. #2305

- **Why.** The first click after a cache expiry paid the whole cold path — tens of seconds for the cockpit and the
  detectors on a busy host — although none of these figures moves faster than the pipeline cadences behind them.
  Serving the last value is honest because every payload states when it was computed and the admin prints it.
- **Only while read.** A payload is refreshed only if it was read in the last 15 minutes and never before its first
  read, so an admin nobody has open costs Postgres nothing; the last value is kept 24 h for the next visit.
- **One at a time.** The refresher runs at most one computation per 5-second tick, most overdue first, through the
  same single-flight key as the request path — refreshes never pile onto Postgres together, and a refresh never
  duplicates a cold request's pass.
- **A failure keeps the last good value.** A failed refresh leaves the cached value and its computed-at time in
  place and opens the payload's failure backoff (#2132), which the refresher also waits out.
- **Not pre-warmed at startup.** A deploy's first click on each page still pays the cold path once: warming
  everything on every API start would spend the scans whether anyone looks or not.

## The audit trail's wording is one backend catalog, and a History is the events that target the entity (2026-10-26)

**Decision:** every action name an `IAuditLog` writer records is a constant of `Observability/Logging/AuditCatalog.cs`
(`AuditActions`, with `AuditActors` and `AuditTargets`), and the same table holds the plain words the admin shows.
`GET /ops/audit-events` words each row (`label`) and carries the catalogs on every page, like `/ops/logs` carries
its event types; an action with no words is shown by its name. A known player's **History** is the events whose
target is that player (`targetType=Persona&targetId=<id>`, served by `ix_target_timestamp`), nothing inferred from
metadata. #2288

- **Why one backend catalog.** The Api and the Ingestor both write the trail; words kept in the admin would drift
  from the names the writers emit, silently, while a constant without words fails `AuditCatalogTests`.
- **Why target-only History.** A conflict resolution targets the conflict and a merge the kept player; the
  players they touch appear only as slugs in metadata. Matching metadata text would mix in a homonym's events, so
  the History shows exactly what targeted the player and the Audit page's search covers the rest.


## A process run is compared with the median of its last 20 successes, flagged at twice or half (2026-10-26)

**Decision:** every successful run on `/processes` (runs table, run slide-over, iteration summary) carries a
`baseline` computed by the Api in the process-runs reads: the median duration and the median of each top-level
numeric summary counter over the last 20 successful runs of the same process **and** job mode. A metric is flagged
at ≥ +100 % or ≤ −50 % of its median; nothing is compared under 5 runs (or under 5 runs that recorded a counter).
The thresholds live in one place, `ProcessRunBaselinePolicy` in the Api, and the admin only reads `flagged` — #2298.

- **Why the median, not the mean.** One pathological run must not move the reference it is judged against.
- **Why successes only, and per mode.** A failed or skipped run stops short by definition, and a `Full` pass does
  not do the work of one lane; mixing them would flag every normal run.
- **Why the current baseline for every row, not the history before each run.** One bounded index walk per
  (process, mode) on the page (`ix_process_finished`, limit 20), cached 60 s, instead of a lookup per row.
- **Why top-level counters only.** Nested breakdowns (per platform, per step) are not comparable field by field.

## The pipeline-health verdict is announced on Discord, on transitions only, from the cockpit's own payload (2026-10-26)

**Decision:** a hosted service in the Api (`PipelineHealthAlerter`) evaluates the `/health` payload every 5 minutes
and posts to a **Discord webhook** (`Alerting:DiscordWebhookUrl`, `ALERTING_DISCORD_WEBHOOK_URL` in the stack env)
when something changes: a cockpit signal opening an incident (red for 2 evaluations in a row), a process reaching 3
consecutive failed runs, and either one recovering. One message per evaluation, naming the signals that changed and
linking to `/health` (`Alerting:AdminBaseUrl`). No webhook → the service is off, and both `/health` and the
configuration page say so. Each alert is recorded in Mongo (`health_alerts`, 90-day TTL) and the last ones are listed
on `/health`; the incident state is one versioned document (`health_alert_state`). #2292

- **Why Discord.** It reaches the operator's phone with no mail server, no push provider and no account to run;
  e-mail and push were the alternatives considered.
- **Why the cockpit payload, read without counting as a visit.** The alerter must never judge differently from the
  page it links to, so it reads the same warm payload (#2305) — but through `WarmPayload.GetUnreadAsync`: a read
  through the normal path would keep the background refresher recomputing it every few seconds all day, while this
  costs one evaluation per 5 minutes at most, none while an open cockpit keeps it fresh.
- **Why transitions, a 2-evaluation debounce and a 1-hour cooldown per signal.** A held red is one incident, not a
  message every 5 minutes; one bad sample (a cold read timing out, a deploy) is not an incident; a flapping signal
  costs one message per cooldown, and is announced then if it is still failing. `unknown` neither opens nor closes.
- **Why the state lives in Mongo and the first evaluation after boot only observes.** A deploy must neither
  re-announce an open incident nor forget it, and a freshly started host's first reads are its least trustworthy.
  The state is saved before the message is sent, conditioned on its version, so two Api containers evaluating at
  once during a rolling deploy cannot both announce one transition; a refused delivery is recorded and retried.
- **The webhook URL is a credential.** It is never committed, never logged (its HTTP client has no request loggers),
  and the configuration page shows `Enabled` in its place; `webhook` joined the secret-name fragments.
