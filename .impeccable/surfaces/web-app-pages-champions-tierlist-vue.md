---
version: 1
slug: "web-app-pages-champions-tierlist-vue"
primary_target: "web/app/pages/champions/tierlist.vue"
related_targets: ["web/layers/common/app/components/page/TierList.vue","web/app/pages/champions/index.vue","web/layers/common/app/components/page/Champions.vue"]
---

# Surface: champion directory and tier list (`/champions`, `/champions/tierlist`)

**Mode: Operate** — the visitor scans, filters and sorts a table or tier wall to choose a champion; dense, native table patterns earn their place.

- **Audience / job**: a player choosing what to pick or ban this patch on a lane and rank.
- **Action**: filter (role, champion, rank — default Master+, truemains, patch), sort from headers, open a champion page.
- **Proof / content**: server-computed tiers (one tier per lane row, identical on both pages), WR/PR/BR, runes and core build in the directory.
- **Constraints**: one shared filter row (`Champion/ListFilters.vue`); the tier mark is `TierBadge` on the medal ladder; rates coloured on the one-sided data axis; both pages render in the desktop app (`web/layers/common`).
