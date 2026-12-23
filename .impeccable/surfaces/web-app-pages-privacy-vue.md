---
version: 1
slug: "web-app-pages-privacy-vue"
primary_target: "web/app/pages/privacy.vue"
related_targets: ["web/app/pages/terms.vue"]
---

# Surface: legal pages (`/privacy`, `/terms`)

**Mode: Read** — the visitor (or Riot's reviewer) understands what is collected and the terms of use, and can opt out of analytics.

- **Action**: read; toggle the analytics opt-out on `/privacy` (`AnalyticsOptOut.vue`).
- **Constraints**: required for the Riot production key; `Prose*` components; runtime-cached (`swr`), never prerendered.
