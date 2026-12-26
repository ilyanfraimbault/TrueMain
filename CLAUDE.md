# TrueMain — working conventions

TrueMain is a League of Legends analytics site: champion/player stats computed from Riot API data.

## Repo map

- `backend/` — .NET solution (`TrueMain.sln`): `Api` (REST), `Ingestor` (Riot data pipeline), `Data` (EF Core → PostgreSQL), `Observability` (Mongo: logs, crashes, audit, metrics, ops stores), `Core`, `tests/`.
- `web/` — public Nuxt + Nuxt UI frontend. `web/layers/common` is the Nuxt layer the site and the desktop app (`desktop/app`) both extend: the pages they share, their components, the design system (#1732, its `README.md` lists what each app provides). `web/layers/nitro` is the one the site and the admin both extend: the server code they share (#1625, same `README.md` convention).
- `admin/` — standalone Nuxt admin portal (separate app, not a `/admin` route).
- `desktop/` — Tauri desktop companion (`src-tauri` Rust shell, `app` Nuxt UI extending `web/layers/common`). Its own version (`desktop/src-tauri/tauri.conf.json`) and release cycle, never the site's: every app change merged to `develop` builds a `desktop-vX.Y.Z-beta.N` pre-release that preprod serves; a version bump also builds the production one, served on truemain.lol by itself once the site release in production runs what it reads — the `desktop-release` skill, #1772, #1799.
- `compose*.yaml` — Docker stacks, both deployed by CD (`.github/workflows/deploy-preprod.yml`, `deploy-prod.yml`) via the Hostinger Docker Manager API:
  - **Preprod** auto-deploys from `compose.preprod.yaml` on every push to `develop` — a plain feature merge reaches preprod automatically a few minutes later, no manual step.
  - **Prod** auto-deploys from `compose.prod.yaml` only when a GitHub Release is **published** — merging to `develop`/`master` alone does not reach prod; cutting a release does (see the `release` skill).
  - Both jobs publish immutable `:<sha>`/`:<version>` image tags alongside the moving `:preprod`/`:latest` ones, so compose always resolves to a tag Docker Manager is forced to pull — a mutable-tag redeploy would otherwise silently keep the stale image running.
  - Both `compose.preprod.yaml` and `compose.prod.yaml` run with `ApplyMigrationsOnStartup: "false"` — migrations apply out-of-band, via the `migrate` job of the shared `rollout.yml` workflow, which pipes an idempotent SQL script into the VPS's Postgres container over SSH before the deploy job rolls the images (`docs/production-migrations.md`, #208, #1058).
- `docs/` — project docs; `docs/ci.md` explains every workflow, Dockerfile and compose choice — the config files themselves carry no comments, keep it that way.

## Project knowledge base — read before proposing work

- `.claude/docs/features.md` — **what already ships**, page by page (web, admin, backend pipeline). Read it
  before proposing a feature or hunting through the code for whether something exists.
- `.claude/docs/decisions.md` — **index** of settled product/architecture decisions, one line each, grouped by
  area. The full entries (decision — why — source) live in `.claude/docs/decisions/<area>.md`. Scan the index
  to know whether a call already exists, then open only the area file you need — never load them all.

- `.claude/docs/glossary.md` — **the project's language**: what each League and TrueMain term means and which
  word to use. Use its terms in code, issues and PRs; settle a new or ambiguous one with the `domain-modeling` skill.

Any PR that ships a user-facing feature, removes one, or reverses a decision **updates these files in the same
PR**: the entry in its area file *and* its line in the index. Stale entries are worse than missing ones.

## Operator-only context (never committed)

Hosts, SSH aliases, container names, database access patterns and any prod/preprod operational detail live in
`CLAUDE.local.md` at the main checkout root — gitignored, loaded automatically in every session (worktrees
included, through the parent directory). Nothing that describes how to reach or authenticate against an
environment goes into a commit, an issue, a PR body or a `.claude/` file that is tracked; live prod metrics and
infra details stay out of public GitHub artifacts too.

## Live data — ask the MCP servers first

Every Claude environment (the Mac, claude-rc, cloud sessions) is connected to the same sources. When an answer depends on
live state, query the server that holds it, unprompted, before reading code to guess it or reaching for SSH, `curl` or a
browser. Their tools may be deferred: load them with ToolSearch.

| Question | MCP server |
| --- | --- |
| What TrueMain's databases, logs, crashes, ingestor runs and admin views hold | `truemain-prod` for the site visitors use, `truemain-preprod` for a change on `develop` — how to query: the `truemain-data` skill |
| Google rankings, clicks, indexing, sitemaps | `gsc` |
| Visitors, pages, referrers, events, Web Vitals | `umami` |
| The servers as Hostinger sees them: state, backups, panel firewall | `hostinger-prod` / `hostinger-preprod`, or the claude.ai Hostinger connector in the cloud. Reads only; there is one account per environment, so check which machine answered |

A server that is missing or signed out is reported as such, with what it leaves unmeasured. Its figures stay in the
conversation: this repository is public.

## Language

- Talk to the user in French.
- Everything committed or published — code, comments, commit messages, issues, PR titles/bodies — is in English.

## Comments

A comment says **why**: a non-obvious reason, an invariant, a constraint the code cannot express. It does not
narrate history (what the code used to do, which incident or PR changed it — that is git, and `decisions/` for a
settled decision), restate the code, or quote production figures. An issue reference only points at an open issue
the code is waiting on. Class summaries stay a few lines.

## Git & PR workflow

- Default branch: `develop`. All PRs target `develop`; the only PR allowed to target `master` is the release PR from `develop`.
- Branch names: `<type>/<issue>-<short-kebab>` (e.g. `feat/526-rank-scoped-builds`). Rename autogenerated worktree branches before the first push. Never a `claude/` prefix.
- Conventional commits, no `Co-Authored-By: Claude` trailers, no "Generated with Claude Code" footers on PRs. `.claude/settings.json` turns Claude Code's commit and PR attribution off for every session, cloud included (#2143).
- PR body contains `Closes #N` to auto-link the issue.
- Feature PRs are **squash**-merged into develop; release PRs (develop→master) use a **merge commit** (squash there creates false conflicts on the next release).

## Merge policy — finish the job

A PR is **done** when, on its current HEAD: CI is green, the Claude review verdict is clean (check the review's `commit_id` against the head SHA — verdicts trail ~1 commit behind pushes), and every real finding is fixed or rebutted in a comment.

- When done: **merge without asking** and delete the branch (`gh pr merge --squash --delete-branch`). The user has delegated the merge decision.
- Never delete `develop` or `master`; develop survives release merges.
- Don't push cosmetic-only commits to a PR that is already done. After ~3 fix iterations that don't converge, stop and report the blockers instead of looping.

## Working autonomously

- **Start of a session in a worktree**: the branch is an autogenerated slug and `node_modules` / `launch.json` are missing — the `setup-worktree` and `start-issue` skills cover it. Don't ask which port or branch name to use; the skills decide.
- **Verify, don't ask the user to check.** Preview the web/admin change in the browser pane (`web-mock` runs the web app without a backend), run the backend on the alternate port from the `setup-worktree` skill, and report what was actually observed — never a result that wasn't read.
- **Ingestor changes are only verified in preprod**: CI cannot see pacing, timeouts or 429 storms. After such a merge, check the preprod process runs, 429 rate and restart counts before calling it done (the `ship-pr` skill's post-merge step).
- **No fabricated numbers**, on pages or in reports: a metric comes from an endpoint or a measurement, or the figure is omitted.
- **Out-of-scope findings become issues** (the `new-issue` skill), not local TODO files and not silent scope creep.
- **Worktrees are disposable**: a landed one is removed without asking. `ship-pr` sweeps after each merge, and a `SessionStart` hook prompts the `cleanup-worktrees` skill past 5 worktrees outside the app's own.
- **Prod/preprod access is pre-authorized for reads**; restarts, deploys and database writes are confirmed separately, every time.

## Project board

Every issue goes on GitHub Project #2 ("TrueMain"). No milestones. Three fields, all set with
`.claude/scripts/project-set.sh <issue> <Status|Priority|Sprint> <value>`:

- **Status** — `Todo` / `In Progress` / `Done`.
- **Sprint** — the project's iteration field (14 days): **when** the work is planned. "mets ça sur mon sprint"
  means the *current* iteration. Values: `current` | `next` | `none` | an exact title like `"Sprint 4"`;
  `current`/`next` are resolved by date at call time because iteration ids rotate. Unplanned backlog carries
  no sprint.
- **Priority** — `P0`/`P1`/`P2`/`P3`: urgency only, orthogonal to the calendar. It orders work *inside* a
  sprint; it does **not** encode which sprint. Default `P2` unless the user signals urgency.

## Build & verification (CI traps)

- Backend: CI builds **Release** with code-style analyzers as errors — run `dotnet build backend --configuration Release` before pushing backend changes, not just Debug.
- Schema changes: regenerate the EF compiled model (`dotnet ef dbcontext optimize`, output in `Data/CompiledModels`). Two schema PRs merged concurrently always conflict there — the second one must re-merge develop and regenerate (a stale model silently drops columns).
- Schema naming: **tables snake_case, columns PascalCase** (`"ChampionId"`, not `champion_id`). `elo_bracket` is the single historical exception — do not propagate it, and do not "fix" the schema towards snake_case columns. `SchemaNamingConventionTests` fails on drift; enum persistence rule in `decisions/backend-conventions.md`.
- Frontends: `nuxt typecheck` can pass on stale `.nuxt` types while CI's `nuxt build` fails — verify type-level changes with a fresh build.
- `web/package-lock.json`: regenerate with `npx npm@11.13.0` — the version CI pins for the frontend jobs (`ci.yml`, "Pin npm"); older npm omits sharp optional deps. Bump both sides together.
- CI only runs the jobs the diff can break (a `changes` job gates them on paths, see `docs/ci.md`); pushes to `develop`/`master` always run everything. Docs-only PRs get no CI run.
- **File size is a hard limit.** `.github/scripts/check-file-size.sh` fails CI when a file is over its limit (500 lines for backend `.cs` and desktop `.rs`, 400 for `.vue`, 300 for frontend and Nitro-layer server `.ts`). A file that would cross it is split along its seams in the same PR; there is no exception list. Generated code, tests (a Rust file's inline `#[cfg(test)] mod` block included) and the dev API mock are out of scope; the exclusion list lives in the script.
- Startup migrations must stay fast — a heavy `CREATE INDEX CONCURRENTLY` in a startup migration blows the command timeout and crash-loops the API.
- API reads are **purpose-built query services** returning read-models, living in `Api/Services/<area>` next to the endpoints they serve, injecting `TrueMainDbContext` and projecting with `AsNoTracking`. **No generic `IRepository<T>` for reads** — every read path is shaped by the question it answers. `Data` owns the schema (entities, configurations, migrations, the compiled model) and SQL that must not diverge between two consumers (e.g. `Data/DataQuality/ChampionDimensionCanonicalKeys.cs`, shared by the dimension tables' identity and the admin detector). The Mongo-side stores and query objects live in `Observability`.
  - `AsNoTracking` goes on **every** `DbSet` a read touches, joined sides included, even when the final projection is anonymous and nothing would be tracked anyway — it is the explicit mark that this is a read. Query services that go through `Database.SqlQuery<T>` are tracking-free by nature and take no such call; that is the rule, not an oversight to "fix" file by file.
  - Champion reads take a `ChampionScope` (canonical lane, patch, bracket — `PatchFilter` holds the patch rule), and every cached read goes through `ApiCache.GetOrComputeAsync` (key, lifetime, single flight, size, backoff) — the shared cache runs with a `SizeLimit`, so an entry written without a `Size` is silently dropped.

## Skills

Reading live data: `truemain-data`. Prefer the project skills for lifecycle steps — they encode all of the above: `start-issue`, `ship-pr` (verify → PR → babysit → autonomous merge), `new-issue`, `release` (site → prod), `desktop-release` (app bump → preprod beta → promotion to prod), `cleanup-branches`, `cleanup-worktrees`, `setup-worktree`.

Disciplines, adapted from mattpocock/skills (`.claude/skills/THIRD-PARTY.md`): `diagnosing-bugs` (a red feedback loop before any hypothesis), `grilling` (round-based interview before open-ended work), `domain-modeling` (glossary and decision log), `writing-for-agents` (editing skills and steering files). User-invoked: `/grill-with-docs`, `/retro` (improve the agent environment after a session).
