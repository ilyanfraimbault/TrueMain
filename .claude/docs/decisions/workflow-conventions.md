# Workflow conventions

Part of the [decision log](../decisions.md). Format: **Decision** — why — `source`.

- **Language split**: talk to the user in French; everything committed or published (code, comments, commits,
  issues, PR titles and bodies) is in English. (`docs/api.md` is in French, predating the rule.)

- **`develop` is the default branch.** All PRs target it; the only PR allowed to target `master` is the release
  PR. Feature PRs are **squash**-merged; release PRs use a **merge commit**, because squashing there creates
  false conflicts on the next release. `develop` survives release merges and is never deleted.

- **Branch names** `<type>/<issue>-<short-kebab>`, conventional commits, no `Co-Authored-By: Claude` trailers,
  no "Generated with Claude Code" footers, `Closes #N` in the PR body.

- **A PR is done** when CI is green, the Claude review verdict is clean *on the current head SHA* (verdicts
  trail ~1 commit behind pushes), and every real finding is fixed or rebutted — then merge without asking.
  Stop after ~3 non-converging iterations and report blockers instead of looping.

- **CI traps**: backend CI builds **Release** with analyzers as errors (Debug is not enough); `nuxt typecheck`
  can pass on stale `.nuxt` types while CI's `nuxt build` fails; `web/package-lock.json` must be regenerated
  with `npx npm@11.13.0` (older npm omits sharp optional deps), the version CI pins for the frontend jobs
  since #1236 — before that, CI ran whatever npm the resolved Node 24 build shipped, so the lock file's
  generator and the installer could silently diverge.

- **API wire conventions**: camelCase JSON, RFC 7807 problem details on all 4xx/5xx, no global `/api` prefix,
  `patch` normalised to `major.minor` (invalid values treated as unfiltered), canonical Riot position values,
  `pageSize`/`limit` ≤ 0 means "default" — `docs/api.md`.

- **Every issue goes on GitHub Project #2.** Scheduling and urgency are two separate fields: **Sprint** (the
  14-day iteration field) says *when* the work is planned, **Priority** (P0–P3) says how urgent it is and
  orders work inside a sprint. Priority used to double as the sprint bucket ("P0 = current sprint"); that
  overloading was dropped because it silently competed with the real iteration field the board was already
  using. No milestones.

## Source files have a hard size limit (2026-12-17)

**Decision:** `.github/scripts/check-file-size.sh` fails CI when a source file is over its limit — 500 lines
for backend `.cs` and the desktop app's Rust (`desktop/**/*.rs`), 400 for `.vue`, 300 for frontend `.ts` and
the Nitro layer's server code (`web/layers/nitro/server`). There is no exception list: a file that would cross
its limit is split in the same PR — #1430, #2863, #2895.

- **A plain limit, no baseline** (owner's call, 2026-12-17): the guardrail started as a ratchet (2026-12-14),
  because 41 files were over the limit when it landed and a plain threshold would have been red from the first
  run and switched off; a baseline listed them and could only shrink. Once the splits had emptied it, the
  baseline, its `--update` and the growth comparison went: they had nothing left to track.
- **Generated code and tests are out of scope**: a long test file costs far less to read than a long
  production file. Rust keeps its unit tests in the file they test, so a `.rs` file is counted without its
  inline `#[cfg(test)] mod … { }` block (column 0, the layout rustfmt gives); integration tests (`tests/`)
  and `target/` are skipped whole. A test-only file declared with `#[cfg(test)] mod x;` is still counted:
  over-counting is the safe direction.
- **The Rust and Nitro scopes landed with no file over the limit** (owner's call, 2026-12-14): the desktop
  Rust files over it were split along their module seams in the same PR rather than recorded.
- The CI job also runs on a `desktop/**` change, so the desktop app's Rust and Nuxt app are checked on the
  PRs that touch them.

## The frontends lint with ESLint, with a severity ratchet (2026-10-06)

**Decision:** `web/` (shared layer included), `admin/` and `desktop/app` run ESLint through `@nuxt/eslint` —
the recommended preset, Vue's rules and `eslint-plugin-vuejs-accessibility` — as `npm run lint`, a CI step in
each app's job — #1440.

- **Severities are a ratchet**, the reasoning of the file-size guardrail (#1430): a rule clean when the linter
  landed is an error; each rule already broken sits in its app's `ratchet` list as a warning until its last
  violation is fixed, then leaves the list (an app whose list empties drops it: the admin and the desktop app). A wall of red on the first run would have got the linter switched off.
- **Accessibility rules are all warnings first**, an owner's call (2026-10-05): the plugin is the noisiest of
  the set, and the repo's a11y work (#1402) is the reason to have it at all.
- Fixing the existing warnings is follow-up work, sized by the first run's per-rule counts in the PR.

## Code quality is measured by SonarQube Cloud, and its gate blocks the merge (2026-10-13)

**Decision:** the monorepo is analysed by SonarQube Cloud (free on a public repo) from its own workflow,
`sonar.yml`, with backend and frontend coverage — #2051.

- **Cloud, not self-hosted**: the Community Build has no PR or branch analysis and would need a JVM and
  Postgres on a host already CPU-capped.
- **Its own build**: the .NET scanner disables `TreatWarningsAsErrors` for the build it wraps, so it never
  replaces the `backend` job, which stays the analyzer gate.
- **The gate is required on `develop`** through the workflow's own `Quality gate` job, which exists on every
  PR, not the SonarCloud app's check, which is absent when the analysis is skipped — #2052.
- **Built-in "Sonar way" thresholds**, the free plan's only gate. Tuning is upstream: Roslyn diagnostics are
  not re-imported (the build owns them, #294), and Vue components count toward the 80 % new-code coverage —
  an owner's call (2026-10-13): component logic comes with component tests.

## Every PR workflow runs only what the diff can break, and the review posts blocking points only (2026-10-21)

**Decision:** `ci.yml`'s rule — plan the jobs from the changed paths, stay exhaustive on pushes — extends to
`sonar.yml` and `desktop.yml`, and the image builds on PRs — #2218. Measured before: 16–20 jobs per PR, ~26–29
runner minutes, a desktop-only PR still paying the full .NET analysis.

- **Sonar** runs coverage only for the apps a PR touches and the backend test suites only when the backend
  changed: a PR analysis rates new code, so an untouched area needs no coverage. It keeps the .NET scanner and
  its build on every PR, so the analysis reads the same files whatever changed and no second scanner is added.
- **Desktop** gates each job on its own paths: a change to the site's shared layer runs the Nuxt app job, not
  the Windows and macOS jobs, which only compile Rust.
- **Images build on PRs only when their packaging changes** (Dockerfile, `.dockerignore`, manifests and lock
  files, project files, `nuxt.config.ts`, the admin's second context); the `develop` push builds all four
  before preprod deploys, so a missed break surfaces there, before any release.
- **The Claude review posts blocking points only**, an owner's call: a clean PR gets a bare approval, no inline
  comment and no suggestion, so a review that says something is one to act on.

## Third-party GitHub Actions are pinned by commit SHA (2026-10-13)

**Decision:** every action not published by GitHub (`actions/*`, `github/*`) is referenced by a full commit SHA,
never a tag — #2052. A tag can be moved after review (`tj-actions/changed-files`, 2025); Dependabot still bumps
the pins. `dtolnay/rust-toolchain` has no releases, so its pin moves by hand.

## CodeQL runs per language, only on the code a PR touches (2026-10-13)

**Decision:** CodeQL runs from a versioned advanced-setup workflow, `codeql.yml`, not GitHub's default setup —
#2057.

- **Per language, by path**, the rule `ci.yml` already follows: default setup analysed every language on every
  PR, including a Swift build on a macOS runner that took over a quarter of an hour on a CI-only change.
- **Full baseline on `develop`** (every push, plus a weekly scan), so a PR that skips a language is compared
  against current results.
- **No Swift**: the macOS capture helper is too small to justify a macOS build per PR.
- **Tests excluded**, as for Sonar.

## Load tests run against preprod from GitHub Actions, never from the preprod host (2026-09-14)

**Decision:** the load test is a k6 script in `loadtest/k6/`, started by hand from `loadtest-preprod.yml` on a
GitHub-hosted runner, against preprod — #1559.

- **Not from the preprod host.** The host also runs other workloads, and a generator there takes CPU from the
  system under test; the result would measure both.
- **Not against prod.** A test that finds the ceiling finds it for real visitors. Preprod runs prod's parameters
  (#1558), so its results are comparable in kind; they are a lower bound in size, and are reported as one.
- **Visitors are replayed over HTTP; a few browsers time the pages.** k6's HTTP client does not run the site's
  JavaScript, so each page view requests the SSR HTML and then the calls the hydrated page makes, with the
  champion slices drawn at random so the test reaches the database rather than the cache. The request lists
  mirror the page composables and have to follow them. That makes the load, but not the page-load time: most
  of the champion page and its icons exist only once its JavaScript ran. A handful of `k6/browser` VUs load the
  same pages during the hold (and alone, in the `browser` scenario) and record data ready, view loaded and page
  loaded with every rendered image — #1572 (2026-09-15). Browsers stay few: one costs the runner what
  hundreds of HTTP visitors do.
- **Nothing published names the host.** The repository is public: requests are tagged by route template, and the
  workflow refuses to publish output containing the host.

## Agent disciplines are adapted from mattpocock/skills, not installed as a plugin (2026-10-05)

**Decision:** `diagnosing-bugs`, `grilling`, `grill-with-docs`, `domain-modeling`, `retro` and
`writing-for-agents` are copied into `.claude/skills/` and rewritten for this repo (MIT notice in
`.claude/skills/THIRD-PARTY.md`); his `code-review` and `pr` are merged into ours instead — #1938.

- **Not the plugin.** It updates behind our back and collides with what we have: his `code-review` shadows Claude
  Code's built-in one, his `pr`, `to-tickets` and `setup-matt-pocock-skills` assume their own tracker setup where
  `ship-pr`, `new-issue` and Project #2 already decide.
- **ADRs map to the decision log**, the glossary lives beside it in `.claude/docs/glossary.md` rather than at the
  root, so the knowledge base stays in one place.
- **The review gained his two axes**: `claude-review.yml` reviews **Spec** (the linked issue's scope and
  acceptance) apart from **Standards** (our written rules), so a change that follows every rule but builds the
  wrong thing is still caught; Fowler code smells were `NIT:` only, so they never blocked a merge. Since
  2026-10-21 the review posts blocking points only, smells and nits included in what it never posts (#2218).
- **PR bodies** follow `ship-pr/PR-BODY.md`: the smallest visual of the change, before/after evidence, and a merge
  danger call (one-way or two-way door, blast radius), because migrations and aggregate wipes are one-way doors
  and the body is where a reviewer should see it.

- **The repository is licensed under PolyForm Noncommercial 1.0.0** (2026-10-16). The code stays public and
  readable, and noncommercial reuse is allowed; commercial use needs a separate license from the copyright
  holder. A copyleft license (AGPL) was ruled out because it permits commercial reuse by anyone who publishes
  their changes, which is exactly what an open-source competitor does; an explicit all-rights-reserved notice
  was ruled out because it forbids even study forks and contributions. A license covers the code, not layout
  or interface ideas. — #2070

- **A lifecycle is one explicit state, not a set of flags** (2026-11-08). Anything with more than two states — a
  fetch, a run, a seed request, a draft turn, a recording — is one discriminated union (TS) or enum (C#, Rust),
  produced by one pure classifier or one guarded transition, and turned into colours, icons and copy by one table.
  Call sites switch on that value; they never rebuild the phase from `loading && !error && data`-style
  combinations or compare a status string by hand. The audit behind it (#2468) found ~60 lifecycles held as
  independent booleans, nullable fields or loose strings, and the combinations nobody meant to allow were the
  bugs: a 5xx answered to crawlers as a 404, an admin edit sent for the wrong known player, a seed request stuck
  in `Resolving` for good, a loading screen that never stops loading. Models to copy:
  `web/layers/common/app/utils/remote-read.ts` and `truemain-search-state.ts` (web), `PROCESS_STATUS_META` /
  `DETECTOR_STATUS_META` (admin), `game_recording::session::State` and the serde-tagged `PanelTrigger` mirrored
  as a TS union (desktop), `AccountExplorerVerdict.ResolveState` and `HealthAlertTransitions.Decide` (backend).
  A state stored in Postgres is made explicit in code first (a derived enum, a guarded `ExecuteUpdate`), not by a
  schema change. — #2468, #2476

- **Search Console and Umami are MCP servers declared in the committed `.mcp.json`** (2026-12-24). Claude runs
  in three places: the owner's Mac, claude-rc and cloud sessions. User-scope MCP config never reaches a cloud
  session, so the shared `.mcp.json` is the one config that serves all three. It names launchers
  (`.claude/scripts/mcp-gsc.sh`, `mcp-umami.sh`) that read the credential from an environment variable
  (`GSC_SERVICE_ACCOUNT_JSON_B64`, `UMAMI_API_TOKEN`, set on the cloud environment) or else from
  `~/.config/truemain/`. The repository is public, so no key and no Search Console or Umami figure is ever
  committed. Both packages are pinned to an exact version (`mcp-server-gsc`, which asks Google for the read-only
  scope, and Umami's official `@umami/mcp`, which has read-only tools) because they receive the credentials; a
  bump is a reviewed change. `.claude/settings.json` lists them in `enabledMcpjsonServers` so that no session
  stops to approve them. A Claude.ai connector was ruled out: self-hosted Umami authenticates with a static
  bearer key, not OAuth, and a remote Search Console server would need a deployed OAuth worker. — #2933

- **Claude reads TrueMain's data through a read-only MCP endpoint in the API, one MCP server per environment**
  (2026-12-26). Cloud sessions have no private access to an environment, so what an analysis could see depended on
  where it ran. The endpoint lives in the API (`/internal/mcp`) rather than in a new container: the drivers, the ops
  key and the deploy are already there, and preprod's disk has no room for another image. The guarantee is the
  stores' read-only roles, on connection strings of their own; the checks in code only bound the cost and close
  what a role does not cover. Mongo takes a pipeline through the driver, never shell JavaScript, which would be code
  execution on the server. Container and host state stay out: they would need the Docker socket. The server is
  named after its environment (`truemain-prod`, `truemain-preprod`) so an answer always says where it comes from. Production
  is opened the same way, with a key of its own (2026-12-26): it is the environment whose figures matter. Its edge
  relays that one path on the admin host, which already has a certificate, instead of a new name. A server is
  declared in `.mcp.json` only once its environment answers, or every session would show a failed one. — #2941, #2950
