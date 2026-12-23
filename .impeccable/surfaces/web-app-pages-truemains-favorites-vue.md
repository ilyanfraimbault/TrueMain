---
version: 1
slug: "web-app-pages-truemains-favorites-vue"
primary_target: "web/app/pages/truemains/favorites.vue"
related_targets: ["web/layers/common/app/components/page/Favorites.vue"]
---

# Surface: favorites (`/truemains/favorites`)

**Mode: Operate** — a personal shortlist: return to followed players and starred champions.

- **Audience / job**: a returning visitor checking the players and champions they follow.
- **Action**: open a player or champion, unstar, clear all.
- **Proof / content**: player cards with their latest 3 matches, compact champion rows; clips in the app only.
- **Constraints**: localStorage only ("Saved on this device only."), cap 30 per kind, noindex; matchups are not starrable; shared with the desktop app.
