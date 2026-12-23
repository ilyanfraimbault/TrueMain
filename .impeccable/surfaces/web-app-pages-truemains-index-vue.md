---
version: 1
slug: "web-app-pages-truemains-index-vue"
primary_target: "web/app/pages/truemains/index.vue"
related_targets: ["web/layers/common/app/components/page/Truemains.vue","web/app/pages/truemains/[nameTag]/index.vue","web/layers/common/app/components/page/PlayerProfile.vue"]
---

# Surface: truemains leaderboard and profiles (`/truemains`, `/truemains/:nameTag`)

**Mode: Operate** — the visitor looks up and compares players: sort a leaderboard, open a profile, read rank history, activity and match history.

- **Audience / job**: players looking for the best one-tricks of a champion, or checking a specific account (their own or a streamer's).
- **Action**: filter and sort the board (region, role, OTP only; LP / score / games / KDA / WR), open a profile, follow (star), expand a match.
- **Proof / content**: Truemain score with its parts, ranked card with LP curve, activity grid, mains, day-grouped match history (one `MatchRow`).
- **Constraints**: one `Account` component for every player; Riot ID written `Name#TAG`; rank in title case (`formatRank`); the profile page is shared with the desktop dashboard.
