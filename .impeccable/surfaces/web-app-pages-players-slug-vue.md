---
version: 1
slug: "web-app-pages-players-slug-vue"
primary_target: "web/app/pages/players/[slug].vue"
related_targets: ["web/layers/common/app/components/page/KnownPlayer.vue"]
---

# Surface: known player (`/players/:slug`)

**Mode: Operate** — a lookup: which accounts does this pro / streamer / creator play on, and how are they doing.

- **Audience / job**: a fan or a player studying a known one-trick.
- **Action**: open one of the person's tracked accounts or their channels (Twitch, YouTube, X).
- **Proof / content**: picture, name, one button per channel, accounts most recently played first with rank, W/L, mains and last played.
- **Constraints**: the UI never says "persona"; untracked accounts are not shown; server-rendered with a real 404; shared with the desktop app.
