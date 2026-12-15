# Backend code conventions

Part of the [decision log](../decisions.md). Format: **Decision** — why — `source`.

## Where API reads live

**Decided 2026-07-30 (#865): the documentation was stale, and now matches the code.** API reads are
purpose-built **query services** returning read-models, living in `Api/Services/<area>` beside the endpoints
they serve, injecting `TrueMainDbContext` and projecting with `AsNoTracking`.

The rule had said reads live in `Data` with `Api` staying persistence-ignorant. Measured on 2026-07-30, 83
`*QueryService*.cs` files sat under `backend/Api/Services`, 36 of them injecting the context, while
`backend/Data` held only Mongo-side query objects (`MongoLogQuery`, `CrashQuery`, `RiotApiUsageQuery`). The
contradiction was re-litigated on six separate PRs, each time resolved by following the code and leaving the
doc alone — which is the right short-term reflex and the wrong durable answer.

What was kept, because it held everywhere and is the half that matters: **no generic `IRepository<T>` for
reads.** Every read path is shaped by the question it answers, returning a read-model rather than entities.
The rejected alternative was migrating 36 services (plus tests and DI) into `Data` for an architectural
benefit no user would ever see.

`Data` still owns: the schema (entities, configurations, migrations, the compiled model) and **SQL that must not
diverge between two consumers** — e.g.
`Data/DataQuality/ChampionDimensionCanonicalKeys.cs`, read by both the dimension tables' unique-identity
configurations and the admin duplicate detector (#924; the ingestor's rune-page repair that first shared it is
retired). That last one is the durable reason `Data` holds any query text at all: a detector that groups
differently from the identity it audits reports a clean bill of health for a live bug. Code with one consumer
lives with that consumer — the Ingestor's write path in `Ingestor/Persistence` (#2481).

Counts drift with every PR — re-measure rather than trusting the numbers above:

```bash
find backend/Api/Services -name "*QueryService*.cs" | wc -l
grep -l "TrueMainDbContext" $(find backend/Api/Services -name "*QueryService*.cs") | wc -l
```

## Mongo observability code is its own project, `Observability` (2026-12-14)

**Decision:** the Mongo-backed observability code lives in `backend/Observability` (namespaces
`Observability.*`), not in `Data`: the logging sink and its query, the crash reporter, the audit log, the Riot
API usage and quota metrics, the process-run, boot, seed-request, health-alert, storage-snapshot and
desktop-telemetry stores, and the effective-configuration machinery that publishes to them. `Data` keeps the
relational schema and the SQL shared between consumers. This reverses the earlier "`Data` owns the Mongo-side
query objects" (#865's entry above). #2837

- **Why.** A schema change and an observability change touched the same project, and the Mongo code was most
  of what made `Data` hard to read.
- **Dependency direction.** `Observability` references `Core` and `Data` — the latter only for `DatabaseOptions`,
  a section of the effective-configuration catalog both hosts share. `Data` never references `Observability`,
  so the evaluation tools that only need the schema do not pull in the Mongo driver.
- **No `Mongo` sub-namespace.** The whole project is Mongo-backed: `Data.Logging.Mongo` became
  `Observability.Logging`, `Data.Metrics.Mongo` `Observability.Metrics`, `Data.Ops.Mongo` `Observability.Ops`.
  `ProcessRunStatus` and `SeedRequestStatus` moved with the documents that carry them; no Postgres table does.
- **Behaviour-neutral, one visible difference.** Collections, indexes, documents and DI lifetimes are unchanged.
  A moved class logs under its new full type name (`Observability.Ops.ProcessRunStore`, formerly
  `Data.Ops.Mongo.ProcessRunStore`), which is the category the admin's Logs page shows. The sink's own
  diagnostics stay out of the capture by the namespace of `MongoLogger`, not a hand-written prefix.

## Tables are snake_case, columns are PascalCase — and enums split by who reads them (2026-08-28)

**Written down because a review read the table names and inferred the wrong rule** (#1251). "Postgres schema,
therefore snake_case everywhere" is a reasonable guess and it is wrong here: every table is snake_case
(`champion_matchup_stats`, `riot_accounts`), and every column is quoted **PascalCase** (`"ChampionId"`,
`"IsMain"`, `"SynergyAggregated"` — see the raw SQL filters in `MatchConfiguration` and
`Data/DataQuality/ChampionDimensionCanonicalKeys.cs`). There is exactly one exception, `elo_bracket`, mapped by
hand with `HasColumnName` in seven configurations. Applied literally, the "snake_case columns" reading would
have produced new snake_case columns in the middle of a PascalCase schema — making the mix worse in the name
of fixing it.

**Nothing is renamed.** Aligning either side is a heavy migration over the largest frozen tables in the
database and buys nothing a reader cannot get from one sentence. What is guarded is the drift:
`SchemaNamingConventionTests` fails when a new table is not snake_case, or a new column is neither PascalCase
nor the allow-listed `elo_bracket`. Do not extend that allow-list — an entry there is the inconsistency
spreading, which is the only outcome this decision exists to prevent.

**Enum persistence follows who reads the column, and that was previously unwritten.** Three shapes coexisted,
each justified locally and none globally: `SeedRequestConfiguration` stores text (`HasConversion<string>`,
"readable in ad-hoc SQL"), `MainCandidateConfiguration` and `RiotAccountConfiguration` store ints — which is
why the partial index on `riot_accounts` has to spell `"MatchIngestStatus" <> 0` in raw SQL, with a comment
apologising for it — and `ProcessRunDocument` uses `BsonType.String` on the Mongo side. The rule, for **new**
enums:

- **A lifecycle state an operator reads or writes by hand goes to text.** Seed request status, anything an
  admin panel exposes, anything that turns up in an incident's psql session. The width is irrelevant next to
  a query that says what it means.
- **An internal flow flag stays an int.** Claim/lease states, fold progress markers — columns only code
  touches, sitting in hot partial indexes, whose set of values changes with the code that reads them.
- **Mongo documents always store enums as strings** (`BsonType.String`). Those collections are read ad hoc by
  definition, and a Mongo document has no migration to rescue a renumbering.

No retroactive migration: the existing three stay as they are. This settles which one a new column copies.

**Postgres columns stay quoted PascalCase; only tables are snake_case.**
#227 proposed `UseSnakeCaseNamingConvention` for columns and was **closed as won't-do on 2026-07-28**: a
full column rename is a large, risky migration for a cosmetic gain, and raw SQL, prod psql habits and the
compiled model all rely on the current naming.

**The EF compiled model must be regenerated on every schema change.**
`dotnet ef dbcontext optimize` → `Data/CompiledModels`. Originally for cold start; the operational reason is
that a stale model *silently drops columns*. Two concurrent schema PRs always conflict there — the second
merged must re-merge develop and regenerate — #242, `CLAUDE.md`.

## Configuration defaults live in the class, and the two champion games floors are two keys

**`appsettings.json` only carries what differs from the class default.** The ingestor's file used to restate
~30 keys that were already the default of their `*Options` class, which made `/configuration` (#1034) useless:
every one of them was tagged *override* though nothing was overridden, and that noise hid the single key that
genuinely diverged — `Discovery:MaxAccountsPerPlatformPerRun`, 500 in JSON against a class default of 350, so
for months nobody could say which value was in force. It was 500. That value moved onto `DiscoveryOptions`
(both deployed stacks override it anyway: 750 prod, 100 preprod) and the JSON key is gone.
`IngestorAppSettingsNoDefaultsTests` now fails the build if any key comes back equal to its class default; the
documentation-only empty sections (`Riot`, `CommunityDragon`, `Job`) and the list-valued keys stay, because a
list default deliberately lives in JSON — the binder *appends* to a non-empty list instead of replacing it
(#860).

**`ChampionsList:MinSampleGames` (10) and `ChampionsList:MinBuildSampleGames` (20) are different questions.**
The first decides whether a `(champion, lane)` line is listed and ranked at all; the second decides whether an
item/rune distribution *inside* a line is a usable sample — it splits its games across several builds, so it
needs more of them. The build floor used to be two hard-coded `20`s, each documented as a mirror of the other
with no code link between them, while an operator reading `MinSampleGames = 10` on `/configuration` or
`/patch-coverage` would infer the wrong bar for the build panel. They now read the new key, and the whole
`ChampionsList` section is on the
configuration page. The existing key was **not** renamed: a config-facing section rename breaks deployment
(#889).

**When a process needs candidate writes, it goes through `IDataSession`.** `MatchDataRetentionProcess` used to
`new` a `MainCandidateRepository` over its own `DbContext` — the only hand-built repository in the ingestor —
although the purge it wanted is already on `IDataSession.MainCandidates`. `IDbContextFactory` stays the right
tool for the set-based deletion passes in the same file, which are raw `ExecuteDelete` work over a scoped
context; a repository operation is reached through the session.

## A unit of work covers the writes and nothing else (2026-08-28)

**Transactions wrap writes, never Riot calls.** `MatchIngestionProcess` used to open its per-account
transaction *before* up to 40 Riot round-trips (20 match-v5 + 20 timelines), each able to burn the client's
whole `EffectiveTotalRequestTimeout` under a 429 backoff. The connection sat `idle in transaction` for minutes
per account, holding the claim locks and pinning VACUUM's horizon — the exact counter-model of #264, which had
already removed that pattern from MainAnalysis. Ingestion now runs in two phases: a fetch phase that
materialises the DTOs (bounded by `MatchIngestion:MatchesPerAccount`, so a few MB per account), then a
transaction around the writes only. The property the transaction was opened for is unchanged: a crash still
cannot leave a partially ingested match, and a crash during the fetch phase writes nothing at all — the replay
is idempotent through `GetExistingMatchIdsAsync` and the `TimelineIngested` flag (#1229).

**A trailing `SaveChangesAsync` after `ExecuteUpdate` calls is not a commit point.** `ExecuteUpdate` /
`ExecuteDelete` never enter the change tracker, so the save commits nothing and only makes the code *look*
atomic. `AccountValidationService` chained three of them bare: a failure between the first and the last left
candidates `Validated` while the account stayed `Processing` for a whole claim lease. All three of its exit
paths — `ValidateAsync`, `RevertAsync` and `ReleaseUningestableAsync` — now run inside an explicit
transaction, and the decorative saves are gone. The release path is the one where a partial failure hurts
most: the account would keep its place at the head of the claim ordering and be re-claimed at once, only to
prove uningestable again (#1229).

**`ChangeTracker.Clear()` is safe only when the batch owns everything it loaded.** The ingestor's long loops
(Scoring, Discovery, AccountRefresh, participant harvest) drain the tracker after each batch save via
`IDataSession.ClearTracking()` — without it every `SaveChanges` re-runs `DetectChanges` over every entity the
run has ever touched, which is quadratic in the number of batches. The catch: three of those loops preloaded
tracked entities for the *whole* run and mutated them later (rank snapshots overwritten in place, harvested
candidates re-scored). Clearing under a run-wide preload detaches them, and a detached entity accepts property
writes and persists none — silent data loss, not an error. So each preload moved inside its batch. Don't
"optimise" one back out to the top of the loop: the three loops that carry the risk (Discovery,
AccountRefresh, the participant harvest) each have an integration test that runs more than one slice and
fails if the preload is hoisted — a unit test cannot catch this, since a mocked `IDataSession` makes
`ClearTracking()` a no-op (#1229).

**The Ingestor's file heartbeat is liveness, not progress.** It used to be touched once per loop iteration, so
it went stale for a whole `Job:IntervalMinutes` (60 min) plus a whole `Full` pass; the healthcheck had to
tolerate 6 h of silence, which left it unable to detect anything short of a process dead for a quarter of a
day. A dedicated 30 s loop now refreshes it for the worker's whole lifetime and the threshold is 300 s, so a
wedged process is caught in minutes. Whether the *work* is progressing is a separate question with a separate
answer already in place: the `process_runs` heartbeat, which ages a stalled run out to `Abandoned` (#1229).

## `backend/Api` has a stated layout: controllers by resource, services by feature (2026-09-07)

**Written down because there was no rule, and the drift was measurable** (#1520). On the day this
landed, `ChampionsController` was 789 lines and 20 endpoints behind 14 injected services;
`OpsController` was 869 lines and 30 endpoints behind 25; `Services/Champions` and `Services/Ops`
held 59 and 57 files each, flat; and `Controllers/Champions/` contained five files of which three
were not controllers. Both controllers were already recorded in `.github/file-size-baseline.txt` —
the debt was registered and never repaid.

Nothing here changed a route, a read-model or a query. The 55 route templates are byte-identical
before and after, which is the property that made a move of this size reviewable at all.

**`Controllers/` holds controllers and nothing else.** Not request DTOs, not parameter parsing, not
`internal static` helpers that happen to be called from an action.

- **Request bodies live in `Api/Requests/<area>/`** — the input mirror of `Api/ReadModels/<area>/`,
  which already existed for outputs. A request type and the code that validates it into whatever the
  services take belong in the same file family (`CompositionBuildRequest` beside
  `CompositionBuildRequestMapper`): the shape of an input and the rules for a valid one are one
  decision, and splitting them lets the two drift.
- **Query-parameter parsing lives in `Api/Http/`, one file per parameter family** — patch, position,
  elo bracket, platform, granularity, Riot ID. Each holds its normalisation, its 400 message and the
  `ControllerBase` extension that produces the RFC 7807 body. Extensions rather than a shared base
  class: the controllers that take a `position` have nothing else in common, and the 400 stays
  produced by the controller itself.
  The naming matters. These used to be `ChampionQueryParameterNormalizer` under
  `Controllers/Champions`, which meant `TruemainsController` imported a *Champions* namespace to
  normalise a patch string. They are HTTP rules, not champion rules.

**One controller per resource, not per route prefix.** A prefix is a URL fact; a controller is a
cohesion claim. `/champions` is now eight controllers and `/ops` ten, each owning one route family
and injecting only the services it uses, all sharing the prefix through an abstract
`*ControllerBase` that carries `[ApiController]`, `[Route]` and the common
`ProducesResponseType`s. Abstract, so MVC never discovers the base as a controller of its own.

Putting `[Authorize]` on `OpsControllerBase` rather than on each controller is the half worth
keeping: an ops endpoint added to any of those files is authenticated by construction. A new
controller under that prefix that forgot the attribute would expose operational data
unauthenticated, and nothing in a route table would show it.

This generalises a call already made once. `ChampionItemContextController` was split off in #1451
with the argument that its parameters, its table and its concerns were not its neighbours' — and
that the file it was leaving "is already carrying more than its share of the champion surface".
That reasoning was right and applied to about seven other groups of endpoints in the same file.

**`Services/<area>/` is grouped into feature subfolders, namespaces matching.** 59 files in one
directory is a list, not a structure: nothing in it says that `CompositionSimilarityScorer` and
`ParticipantBuildFactsLoader` serve different features, or that `PatchFilter` is shared by all of
them. The largest folder is now 9 files. SQL text shared across areas — `LikeEscaping`, used by both
the account explorer and the candidate search — sits in `Services/Sql/` rather than in whichever
area happened to need it first.

**A single-implementation interface lives in the file of its implementation.** 53 interface files of
8 to 38 lines existed only to give DI and unit-test mocks a seam. They were also already
inconsistent: `IDbStorageHistoryQueryService`, `IAccountFreshnessQueryService` and
`IChampionAggregationStamp` were colocated and nobody had objected. 44 of the 53 moved into their
implementation, interface first, then the class.

**Amended (2026-12-11, #2766): an interface exists only where something substitutes it** — a test
fake, a decorator, several implementations, or a public seam over an internal class. The 70
single-implementation interfaces nothing substituted were removed: the service is registered and injected
as its concrete class, and the member documentation that lived on the interface moved onto the class.
A new read service starts as a class; the interface comes with the first fake or second implementation.

**The exception is stated, bounded and shrinking.** Nine services are already over the 500-line
limit and recorded in `.github/file-size-baseline.txt`, which ratchets a baselined file *down* only
— colocating an interface there would add lines to a file that is only allowed to lose them, and
fail CI. Those nine keep a separate interface file until the service is split (#1521–#1529), and
each exception disappears with its issue. Do not add a tenth: a new service that is too long to hold
its own interface is a service that needs splitting, which is the signal this rule is meant to
produce.

**Splitting those nine was deliberately excluded from #1520.** Each is behaviour-carrying work over
non-trivial SQL that needs its own reasoning and its own review; folded into a 200-file structural
move, neither the move nor the splits would have been reviewable.

## Api registration is owned by the feature: `Program.cs` only composes (2026-11-08)

**Decision.** `backend/Api/Program.cs` composes one `AddTrueMain<Area>()` per area (`Champions`,
`Truemains`, `Personas`, `Ops`, …) plus the middleware pipeline, and nothing else. A query service is
registered in its area's extension, next to its folder. An options class declares its section
(`IApiOptions.Section`), its startup rules (data annotations and `IValidatableObject`) and, when the
admin configuration page shows it, its `ConfigurationPage` entry. Every feature registers the options it
reads with `AddApiOptions<T>()`, which binds a section once however many features declare it. The
configuration page lists the sections the features registered, ordered by title.

**Why.** Before (#2489), Program.cs held 55 inline registrations and 12 inline validation blocks beside
17 feature extensions, and 46 of the 46 commits that touched it since the #1520 layout split were
feature commits: a new endpoint was controller + service + read model + a Program.cs line. A section
shown on the configuration page was also listed by hand in a third place,
`ApiEffectiveConfigurationCatalog`. The settled layout put the code of a feature in one folder; this puts
its registration there too.

**Not covered.** Data's and Observability's own registrations (`AddTrueMainData`, `AddMongoLogging`, …) are composed by
`AddTrueMainStores`. The `MainAnalysis` section, which the Api binds from Core, has its own
`AddMainAnalysisOptions` until it gets a single owner across the hosts (#2481, F1).

Source: #2489, #2481.

## Champion reads take a `ChampionScope`, parsed once per route (2026-11-10)

**Decision.** Every champion read — global or player-scoped — takes a `ChampionScope` (champion,
position, patch, elo bracket, population) built by `Http/ChampionScopeParameter.TryParseChampionScope`.
The scope is canonical by construction: Riot's upper-case lane, `major.minor` patch, canonical bracket;
a position or bracket that names nothing throws instead of widening. Each route names its
`PositionRule` — what a blank `position` means (rejected, the read resolves the dominant lane, or every
position) and whether the explicit `ALL` token is accepted. A matchup is a `LaneMatchupScope`, whose
factory owns the two aggregate rules (a lane is required, truemains only). One player's matchups are
their own service (`PlayerChampionMatchupQueryService`, a live join); the global matchup service takes
no account.

**Why.** Each controller re-parsed position / patch / elo by hand and each service took loose strings
plus caller-specific flags: the global matchup service carried a `riotAccountId` only its one player
caller used, a blank `position` meant "dominant lane" on one player route and "every position" on the
next through the same parser, the matchup population rule was two `if`s in a controller, and services
re-normalised their own input "in case". — #2571 (F17 of #2481)

## A child table with a natural key uses it as its primary key — no surrogate `Guid` beside it (2026-09-25)

**When every row of a table is identified by columns it already carries — `(MatchId, ParticipantId,
IntervalMinute)` for timeline snapshots, `(MatchId, TeamId, PickTurn)` for bans — that tuple is the composite
primary key.** No extra `Guid Id` is added "because the other entities have one".

`match_participant_timeline_snapshots` (#541) was created with both: a `Guid Id` primary key copied from the
default entity shape, and a unique index on the natural key that every reader and the re-ingestion dedup
actually use. The Guid PK was never scanned once, yet cost 16 bytes per row and a whole B-tree over random
UUIDs on one of the largest tables in the database — and, B-trees never shrinking on disk, it stayed at the
size of the retired per-minute grid (#1599) long after the rows were gone. #1697 promoted the unique index to
the primary key (`ADD CONSTRAINT ... PRIMARY KEY USING INDEX`: no index build, no table rewrite) and dropped
the column. #124 did the same for `participant_perk_selections`, keyed by `(MatchId, ParticipantId,
PerkSelectionCatalogId)`.

A surrogate key still earns its place where rows have no stable natural identity, or where other tables
reference the row and a wide composite FK would be copied into each of them. A leaf table nobody references
is not that case.

## Ingestor options: bounds are attributes checked by a generated validator, cross-field rules stay lambdas (2026-10-04)

**A single-property bound (`[Range]`, `[Required]`) is declared on the options class and checked by an
`[OptionsValidator]` source-generated validator (`Ingestor/Options/OptionsValidators.cs`); only what an
attribute cannot express — cross-field invariants, conditional rules, custom parsing — stays a `Validate(...)`
lambda in `OptionsConfigurationExtensions`.** Both run under `ValidateOnStart()`, so the boot fails on the same
invalid configurations as before (#271).

The generator substitutes its own `RangeAttribute` copy that ignores `ErrorMessage`, so the attributes carry
none: the stock message names the class and property (`ScoringOptions.BatchSize must be between 1 and ...`),
which is enough to find the key; what a bound means lives in the property docs. A new options class gets its
validator line in `OptionsValidators.cs` and is registered through `AddOptionsWithValidator`.

## A role is a string from `LanePositions`, and the timeline marks live once in `Data` (2026-10-04)

**The five lane positions are `Core/Lol/Map/LanePositions.All` (`TOP`/`JUNGLE`/`MIDDLE`/`BOTTOM`/`UTILITY`),
the same string the schema stores in `TeamPosition` — there is no role enum beside it.** The `LolPosition`
enum was offered as authoritative but named in two files and never persisted, so it was removed rather than
spread (#1232, DATA-11). Two entry points, one per question: `IsLane` is the exact, stored-data test;
`Normalize` canonicalises client input (trim, upper-case, `MID`→`MIDDLE`, `BOT`→`BOTTOM`) and is what every
`position` parameter goes through, so `/truemains?position=mid` and `/champions?position=mid` now agree.
Role names (`adc`, `support`) stay rejected. `ChampionCohort.CanonicalPositions` is the array form EF Core
translates, derived from `All`.

**The canonical timeline marks `{5, 10, 15, 20, 30}` are `Data/Entities/TimelineSnapshotMarks.Minutes`**, read
by the snapshot builder (what is written), match-data retention (what survives the prune, #772), the
performance score (what is iterated) and the dev seed. It is a two-way invariant: a mark removed on one side
only would drop a lead without an error, so no consumer keeps its own copy.

## Integration tests: resets in `InitializeAsync`, migration replays on a scratch database, frozen clocks (2026-10-05)

**Every integration test class that touches a store implements `IAsyncLifetime` and resets it in
`InitializeAsync` (`PostgresFixture.ResetDatabaseAsync`, `MongoFixture.ResetAsync`) — no test body opens with
the reset.** xUnit builds a class instance per test, so the reset still runs before every test; what changes is
that a test can no longer forget it. A missing reset in a test that reads is invisible on reading and only shows
up as an order dependency, which the per-test copy (some 540 lines) had already produced: classes with ten
facts and six resets (#1246, TEST-6). A helper that re-seeds *within* one test may still reset mid-test.

**A test that drives the migrator itself works on `PostgresFixture.CreateScratchDatabase()`**, a database of its
own on the shared container, dropped on disposal. The shared database is migrated once and never recreated
mid-suite: dropping it behind the fixture worked only because the collection is serialised and the final
re-migration happened to be complete (TEST-5).

**An API test whose seed and assertion are both anchored to "now" freezes the host's clock** with
`TrueMainWebApplicationFactory.TimeProvider = new FixedTimeProvider(...)` (TestKit) rather than tuning offsets,
so a run straddling UTC midnight cannot seed one day and query the next (TEST-9).

## Test methods are named `MethodName_State_ExpectedBehavior`, enforced by a naming rule (2026-10-06)

**A test method name is PascalCase segments joined by underscores — `Kda_DividesTakedownsByDeaths`,
`GetProfile_Returns404ForUnknownNameTag` — never snake_case predicates (`Kda_divides_takedowns_by_deaths`).** It
was the majority style (~1,190 methods against ~470 snake_case ones) and the only one that keeps the subject
readable as a unit. A name written as a sentence about the class under test (`AGameUnderFiveMinutesIsARemake`)
is a single segment, which the rule accepts.

**`.editorconfig` enforces it for `backend/tests/**`** with an `IDE1006` naming rule (`word_separator = _`,
`capitalization = pascal_case`: every underscore-separated word must start upper-case), so a snake_case name
fails the Release build. `IDE1006` needs its own `dotnet_diagnostic` severity: the rule's `severity` alone does
not surface in a command-line build. The ~470 snake_case names were renamed in one mechanical PR (#1246, TEST-10;
convention settled in #290).

## Analyzers: VS Threading and Roslynator on every project, tuned for bugs not style (2026-10-05)

**`Microsoft.VisualStudio.Threading.Analyzers` and `Roslynator.Analyzers` are referenced once, from
`backend/Directory.Build.props` (versions in `Directory.Packages.props`), and their severities live in
`backend/analyzers.globalconfig`.** Not the root `.editorconfig`: the Docker images build from `backend/` and
never see the repository root, so a severity kept there held in CI's solution build and not in the image build
(only the test-path overrides stay in `.editorconfig`, since tests never go through Docker). With `TreatWarningsAsErrors`, anything at warning fails CI, so a severity is a decision about
what blocks a merge (#294).

- **VSTHRD: shipped severities kept** — sync-over-async (VSTHRD002), `async void` (VSTHRD100/101), unobserved
  fire-and-forget (VSTHRD110), `null` returned for a `Task` (VSTHRD114), the `Async` suffix (VSTHRD200) and the
  rest of the defaults stay errors. The codebase had no finding on any of them when they landed.
- **VSTHRD003 and VSTHRD011 are off.** Both guard deadlocks against a `JoinableTaskFactory` / UI thread; ASP.NET
  Core and the worker host have neither, so their findings (one leaderboard continuation, the three
  `Lazy<Task<T>>` caches, ~25 test `TaskCompletionSource` awaits) were all false. The caches already evict a
  faulted load, which is the real hazard of `Lazy<Task<T>>`; `AsyncLazy<T>` would add a runtime dependency on
  `Microsoft.VisualStudio.Threading` for nothing.
- **VSTHRD103 is a suggestion.** 590 of its 594 findings were `DbSet.Add`/`AddRange` (EF Core documents
  `AddAsync` as needed only for async value generators such as HiLo — `Add` is the correct call) and Mongo's
  `Aggregate()` (a fluent builder that does no I/O). The rule offers no per-method exclusion, so an error would
  only teach people to suppress it.
- **Tests:** VSTHRD200 (fakes mirror the names of what they replace) and RCS1194 (one-off test exception types)
  are off.
- **Roslynator: its catalog stays at its shipped info/hidden severities** — IDE hints, never a build failure.
  Promoting the stylistic rules would churn hundreds of files and catch no bug. The few rules it ships as
  warnings are kept (their 4 findings were fixed: 3 missing `<summary>`, one `ToUpper() == ToUpper()`), and nine
  rules that catch real defects are promoted to warning: RCS1044 (`throw ex`), RCS1059 (lock on a public
  instance), RCS1075 (empty `catch (Exception)`), RCS1202 (`as` then member access), RCS1210 (`null` for a
  `Task`), RCS1215 (always-true/false expression), RCS1229 (task returned from inside a `using`), RCS1234
  (duplicate enum value), RCS1261 (sync dispose of an `IAsyncDisposable`, whose 8 test findings became
  `await using`).

Promoting another rule is a one-line `.editorconfig` change, made in the PR that fixes its findings.

## `riot_accounts` carries no concurrency token (2026-11-04, reverses the 2026-10-13 call)

The fetch lane writes these rows in raw SQL at any time (`LastSeenInMatchAtUtc`, the summoner profile, the ingest
status). Under the whole-row `xmin` token of #231, any such write between a tracked load and its save matched 0
rows and raised `DbUpdateConcurrencyException`, which dropped the rest of the run. #2046 moved two timestamps to
set-based stamps and kept the token "for the columns two writers really share". The failures went on in
AccountRefresh, Discovery and LadderSync: nearly all of AccountRefresh's fell outside every other tracked writer's
run, so the token was firing on columns the save never writes.

The token is gone. EF writes only the columns a save changed. Those have one writer (`Status`, the Riot ID, the
PUUID) or several writers of a fresh Riot reading (the rank bookkeeping, the summoner profile), where the last
write is the right one and the next reading corrects it. A process's own timestamp is still stamped set-based
(`RiotAccountRepository.Stamps.cs`), since it has no reason to load the accounts at all. The ingest status moves
only through predicate-filtered `ExecuteUpdateAsync`. One accepted cost: two rank writers racing over an account's
first reading of the day can each append a snapshot, which only bends the one-row-a-day storage cap. `main_candidates`
keeps its token: its statuses are a state machine, and it has not produced a conflict — #2046, #2448.

## Benchmark counters are upserted once per transaction, in conflict-key order (2026-11-04)

Every ingesting account increments the same hot rows of `pace_benchmark_stats` and `form_benchmark_stats`, and an
upsert holds each row until its transaction commits. Batches locking overlapping rows in first-seen order deadlocked
(`40P01`). The order lives in the statement (`ORDER BY` the conflict key), so no caller can get it wrong, and
`TimelineIngestionService` folds the whole plan once, after its last save: a transaction upserting per save batch
would still take the rows in several passes, which no statement order can reconcile, and would hold them through
the rest of the account's writes. Pace before form, everywhere — #2448.

## The API's TypeScript types are generated from its OpenAPI document, which is committed (2026-11-08)

The site, the admin and the desktop app read the API through types generated from the API's OpenAPI document, not
copied by hand from `Api/ReadModels`: about 75 read models had three hand-kept TypeScript mirrors, and a rename only
broke at runtime. `AddTrueMainContract` (`backend/Api/OpenApi`) owns the wire: enums travel by name everywhere —
the C# name, or a `JsonStringEnumMemberName` that keeps a spelling clients already read (a read model types a status
as its enum, never as a `ToString()`; text persisted outside a response goes through `WireNames`), and the document says what the API
writes — every response field present (`T | null` when nullable), numbers as numbers, JSON only. Request bodies keep
C#'s rule: only `required` members are required.

`web/shared/contract/openapi.json` and the `openapi-typescript` output `web/shared/contract/api.ts` are both
committed: a frontend builds without the .NET SDK and a contract change shows in the PR diff. A stale one fails CI
(`OpenApiContractTests`, `npm run contract -- --check`). The front end imports the generated names (the C# names,
`ProcessRunReadModel`) — no alias layer; hand-written types remain only for shapes the front end builds itself. The
admin's `useOps` / `opsCall` are typed by path through `contract/routes.ts`, so a renamed route is a type error. An
ordered list of an enum's values comes from the contract too (`--enum-values`: `performanceComponentKindValues`), never
a copied array. An enum some read model holds as nullable is the exception: the generator lists `null` among
the component's values, so its union carries `null` (a table keys on `NonNullable<…>`) and no `…Values` array is
emitted; a test that needs that list keeps a typed copy (`ItemContextAxis`, #2550). A wire value the API relays from storage it does not own (log level, link kind), or one with no name for every row
(the region slug is `""` on a shard without a region), stays a `string`: the front end narrows it where it keys a
table, with a fallback. Regenerating:
`docs/ci.md` → "The API contract" — #2493, #2481.
