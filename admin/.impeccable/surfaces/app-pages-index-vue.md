---
version: 1
slug: "app-pages-index-vue"
primary_target: "app/pages/index.vue"
related_targets: ["app/layouts/default.vue","app/pages/accounts.vue","app/pages/aggregation.vue","app/pages/analytics.vue","app/pages/audit.vue","app/pages/candidates.vue","app/pages/champions.vue","app/pages/configuration.vue","app/pages/database.vue","app/pages/data-quality.vue","app/pages/desktop.vue","app/pages/health.vue","app/pages/known-players.vue","app/pages/login.vue","app/pages/logs.vue","app/pages/patch-coverage.vue","app/pages/processes.vue","app/pages/riot-api.vue","app/pages/seed.vue"]
---

# Surface: operator portal (`admin/`, every page)

**Mode: Operate** — a single operator answers operational questions (health, pipeline, patch coverage, Riot budget, data quality, accounts, known players) and occasionally acts; scanability and consistency outrank expression.

- **Audience / job**: the product owner as operator, often with a tab left open all day.
- **Action**: read the verdict line, drill into a tile, filter tables, open slide-overs; rare deliberate actions (add mains, resolve conflicts, edit a known player).
- **Proof / content**: server-judged verdicts, charts through the portal's wrappers (flows = bars, stocks = lines), tables, the ⌘K palette.
- **Constraints**: `UDashboardNavbar` + optional `UDashboardToolbar` on every page; one-line captions with an info popover (`PanelTitle`); never an invented or stale count; the light/dark toggle exists here (unlike the site).
