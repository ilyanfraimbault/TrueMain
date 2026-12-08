# Product

<!-- impeccable:product-schema 1 -->

<!--
App-specific product record for the operator portal. The public product is described in the root
`PRODUCT.md`; this file overrides it for everything under `admin/`. Written by `/impeccable init` from
`.claude/docs/features.md` (admin section) and `decisions/admin-*.md`, without a live interview.
-->

## Platform

web

A standalone Nuxt 4 + Nuxt UI v4 SPA (`ssr: false`) on its own domain — not a `/admin` route of the site.
Desktop browser first (assumption — to confirm with the product owner; no mobile requirement is written down).

## Users

One operator: the product owner, signed in with a single username/password (no user store, no roles). They
open the portal to answer operational questions — is the pipeline healthy, is the current patch servable, why
does this player not show up on the site, what did the Riot budget go to, what changed and when — often from
a tab left open all day, sometimes right after a deploy.

## Product Purpose

The portal is the observability and curation cockpit of TrueMain's data pipeline: health verdicts, ingestion
and aggregation state, Riot API budget, database growth, data-quality detectors, logs and crashes, effective
configuration, desktop-app usage, the audit trail — plus a few operator actions (add mains, curate known
players, resolve conflicts). Success is the operator getting a trustworthy answer in one glance and acting on
it without opening a database shell.

## Operating Context

- Navigation by question, not by table: four sidebar groups — **Monitor** (Overview, Health, Processes, Logs),
  **Data** (Champions, Aggregation, Patch Coverage, Data Quality), **Accounts** (hub: Pipeline / Trace /
  Add mains), **System** (Database, Configuration, Analytics, Desktop app, Audit) — plus Known players.
- ⌘K palette that recognises Riot IDs, match IDs, known players and champion names.
- Every page: a `UDashboardNavbar` with title and one refresh button, a `UDashboardToolbar` only when there are
  filters. Reads are stale-while-revalidate; live panels refresh every 30 s while visible.
- Browser tab title and favicon carry a non-green health verdict.

## Capabilities and Constraints

- A panel answers in one line; method notes and caveats live behind an info popover (`PanelTitle`).
- A health panel may not pass what it did not measure; "unknown" is distinct from amber.
- One status vocabulary and one duration ladder across the portal.
- Charts: flows are bars, stocks are lines/areas, categorical top-N are horizontal bars; every chart goes
  through the portal's wrappers.
- Never a stale or invented count (sidebar badges disappear after a failed fetch).
- Uses the public site's vocabulary (`.claude/docs/glossary.md`); internal names (persona, dedication) may
  appear where the operator needs the code's word (assumption — to confirm with the product owner).
- The portal keeps a light/dark toggle (`UserMenu.vue`), dark by default — unlike the dark-only site.

## Brand Commitments

Same product, same foundations: `rosegold` primary and `ink` neutral since #1409, so the portal reads as part
of TrueMain. It is an internal tool: no marketing voice, no decoration.

## Product Principles

1. **Answer before report.** A verdict line first, depth one click away.
2. **Measured or marked unknown.** Nothing green that was not measured.
3. **One question per page.** Destinations are organised by the operator's questions.
4. **Read-mostly, actions explicit.** Destructive or costly actions are deliberate controls, never side effects.
