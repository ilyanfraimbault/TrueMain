---
version: 1
slug: "web-app-pages-matchup-vue"
primary_target: "web/app/pages/matchup.vue"
related_targets: ["web/layers/common/app/components/page/Matchup.vue"]
---

# Surface: matchup tool (`/matchup`)

**Mode: Operate** — a live tool: enter your champion, your role and the role opponent (plus up to eight context picks) and get a build for that draft.

- **Audience / job**: a player in or just after champion select who wants the build for this exact lane duel.
- **Action**: click a draft card (opens the champion palette), pick the role in the centre, read the recommendation; deep link to share.
- **Proof / content**: one four-cell stat line (games used, draft match, win rate, lane win rate + verdict), core panels and build tree, the sampled-games drawer.
- **Constraints**: the board looks like champion select (#2241); cards are wordless; the role in the centre alone decides the matchup; "role opponent", never "lane opponent"; fallback states explained by a `WarningDot`, never a banner. Shared with the desktop app.
