---
version: 1
slug: "web-app-pages-champions-slug-vue"
primary_target: "web/app/pages/champions/[slug].vue"
related_targets: ["web/layers/common/app/components/Champion/Hero.vue","web/app/pages/truemains/[nameTag]/champions/[slug].vue"]
---

# Surface: champion page (`/champions/:slug`)

**Mode: Operate** — the visitor completes a task: pick the build, runes, skill order and read matchups for a champion on a lane, patch and rank, often between games or in champion select. Scanability and consistent build primitives outrank expression.

- **Audience / job**: a player about to play (or learning) the champion; arrives from "<champion> build / counter / otp" search.
- **Action**: read the build tab that matches their game, check matchups, open a truemain's profile, share the page.
- **Proof / content**: KPI tiles with patch deltas, build tabs (max 4) with top-3 variations, item context cards, trend and scaling charts, matchup spread, synergies, top-10 truemains, SSR build summary.
- **Constraints**: one champion banner shared with the desktop app; filters (role, rank, truemains, patch, opponent) above the banner; thin samples get a `WarningDot`, never a banner; no subtitle or method footnote on section cards (#1699).
- **Related**: player-scoped mirror `/truemains/:nameTag/champions/:slug` (same Operate mode, the profile's page on the champion's splash).
