# Desktop companion

Part of the [decision log](../decisions.md). Format: **Decision** — why — `source`.

**The app is laid out like the reference client (DPM): a sidebar to every section the site has, and the gameflow
phase still opens the draft.** #1671 made the phase *the* navigation; the product owner asked for the reference
layout instead, so the player can reach the site's sections from the app. The phase rule survives as a push: entering
champion select opens the draft, and leaving it returns home — but only from the draft, so a page the player opened
by hand is never pulled away (2026-09-27) — #1671.

**The draft shows no win probability; the strip over the teams carries the phase clock, and the middle column the
lane duel.** The reference apps show a probability out of a model we do not have; a number that comes from neither
an endpoint nor a measurement is not one the app shows. The clock bar is neutral-coloured on purpose: a blue-to-red
bar in that slot would read as the probability it replaces. The duel shows the lane win rate over the games behind
the build and nothing else — the gold gap at 15 was cut as noise at a glance (2026-09-27) — #1671.

**One card on the board is selected, ringed in the primary colour: the champion whose build and lane duel are on
screen.** It is the player's own slot by default, even empty, since the picks ranked are for it; clicking any other
placed champion, ally or enemy, selects it and shows its build against its lane opponent, and clicking it again
returns to the player. Its lane opponent across the board carries a faint ring of the same colour, so the duel reads
as a pair — the marker follows the selection rather than staying on the player's own opponent. The board had carried
a ring per role in several colours (ours, the viewed one, our lane opponent, the slot being filled) and the product
owner read them as competing selections; the slot being filled now pulses its side's hairline instead of taking a
ring (2026-09-28; the cards carry no side hairline since 2026-12-26, #2944) — #1671.

**Champion select is the live draft only; a draft played by hand is a development tool, fed to the shell as a
client would feed it.** The simulator first had its own sidebar entry, then lived on the champion select page (as a
control bar, then as a board to fill); the product owner wanted none of it in the product — it exists so a developer
can test champion select without launching a game. So `/draft` shows the live draft or waits for the next one, and the
simulator is `/dev/draft-sim`, dropped from builds: a champion select filled by clicking — our position, any pick or
ban in any order (a turn order to follow read as broken) — that posts the client's payloads (phase, summoner, mastery, the `/lol-champ-select/v1/session` body) to a dev-server relay, which a
debug build of the shell polls when `TRUEMAIN_LCU_SIM` is set (`npm run tauri:sim`) and applies like live events. That
keeps the whole path under test — parsing, state, phase navigation — without a fake client: the shell pins Riot's TLS
root, and a fake LCU would need a hole in a binary that ships (the reason `lcu::tape` replays above the transport). A
card shows its lane glyph inside while empty and under it once filled, never both (2026-09-28) — #1671.

**An enemy's lane is corrected from its lane icon, and a guessed lane carries no doubt mark.** The icon under each
enemy card opens the five lanes; picking one swaps the enemy with whoever held it, pinned like a drag (which still
works). The "?" beside an uncertain guess and the pin beside a corrected one were read as noise: a wrong lane is simply
the one to correct, and the "Reset lanes" button says corrections exist. The build view's header is the champion's
icon, name and lane icon — no "Your pick"/"Ally" wording — and the draft build's heading is "VS" with the opponent's
icon (2026-09-29) — #1671.

**The app has no browser chrome: no back/forward arrows and no patch label in the top bar.** Both made the window
read as a web page; the sidebar is how the app is navigated, and the bar keeps only the ⌘K search
(2026-09-28) — #1671.

**Picks are ranked from the player's pool or from the whole lane, never from a "meta" slice.** "My pool" is the
player's ten most-mastered champions (LCU champion mastery) that the tier list has on the lane; off, every champion
the tier list has on the lane, split into requests of 40 (the endpoint's ceiling) and merged in the endpoint's own
order — each candidate's score depends on it alone, so the merge is exact. The ranking itself is the endpoint's
(lane first, blind safety before the enemy shows our lane opponent — #1906); the enemy-team component is #1713
(2026-09-27) — #1675. Player comfort (mastery, the player's recent games on the champion) decides the pool and is
shown as a reason; it never enters the score or breaks ties — no composite player score, #1671/#1683 (2026-10-05)
— #1906. The reason is counted from the last 20 non-remake games of the client's history (`utils/draft-comfort.ts`,
2026-10-21), shown since #2804 as a chip on the card ("12 of last 20"), the card's hover tooltip gone.

**With no lane from the client, the draft ranks for the lane left free, or the one the player picks.** Blind pick
and custom games assign the player no lane (the bots of a custom lobby keep the one the lobby gave them), and the
draft used to fall back to the build view with nothing ranked. When the four allies hold four different lanes, the
fifth is ours; otherwise the "Your pick" header offers the five lanes (`RolePicker`), preset to that free lane when
there is one, and nothing is ranked until one is chosen — two open lanes are never guessed between. The chosen lane
then stands in for an assigned one everywhere (candidates, bans, build), through `useDraftLane`. A five-cell side
only: Arena has no lanes to offer (2026-11-08) — #2461.

**The draft asks for the player's tier and above (2026-10-21).** Both draft requests carry `eloBracket` =
`<TIER>_PLUS` from the player's Solo/Duo standing as this machine last saw it (the rank history the overlay's pace
panel reads), bare `CHALLENGER` at the top, and nothing — every bracket — when no tier is known. Not the tier alone:
most of what is folded is high-elo, so one low tier would shrink every delta to nothing; not every bracket either,
which answers a Gold player with Iron games. "And above" keeps the sample of the tiers they will meet and play
against as they climb. The lane prior and the team composition ignore it (pooled on purpose). `useDraftEloBracket`,
`utils/draft-elo.ts` — #1906.

**A suggestion card leads with its strongest reason, never with the score.** The score is a ranking key built from
shrunk deltas and weights; printed as "+2.1%" it reads as a chance to win, which the draft never shows. The card's
figure is its first reason's own measured figure (a delta in points, a lane-phase or ban rate), the reason sits in one
line under the name, every reason in the hover — no pop-up, no extra panel. The words live in one util
(`utils/draft-reasons.ts`) so every number on a card is a field of the answer (2026-10-05) — #1906.

**Bans are suggested on our ban turn, and in ranked planning once we have declared a pick.** Before we hover, the
planning phase is for choosing that pick, so the strip keeps ranking picks; once we hover one, it protects that pick.
The pool the bans protect without a declared pick is the "My pool" one, weighted by its mastery order (the client
hands the app the order, not the points). Same strip, a `mode` prop — not a second component (2026-10-05) — #1906.

**The draft shows each team's damage mix, notes a pick that answers it, and names the items the draft moves —
measured, never scored by hand (2026-10-05).** Under each team a thin physical / magic / true bar, in the damage
colours of the item-context wording (physical = AD orange, magic = MR cyan, true = white: a damage-type bar is that
vocabulary, the one place those colours fill a shape), the type the team deals most of as the only figure, the
pick-by-pick split on hover. Locked picks only, plus our own pick being weighed (hovered in the client or opened from
the suggestions) drawn hatched, with a tick where the mix stood without it; other allies' hovers and enemy hovers are
not counted. Each pick weighs by the damage it deals per game, exactly `DraftAxisEvaluator.DamageWeightedShare`,
held to it by a fixture both test suites read (`backend/tests/TrueMain.UnitTests/Fixtures/team-damage-share.json`).
A fallback (#1905) or unprofiled champion is listed as unmeasured, never given a split; two of them on a side leave
the bar without a figure — `DraftSide.IsUsable`. A flex champion counts as its blended expectation, tagged AD/AP in
the hover. The pick ranking gains **no** damage bonus (#1675's measured-deltas rule): a candidate whose damage answers
a one-sided team (ally magic-damage axis Low and the candidate High, or the reverse, with at least two measured allies)
carries a "+ Magic damage" / "+ Physical damage" chip that leaves the order untouched; a measured `damageMixDelta`
component waits for #1906. Runes: nothing shipped; the measured route
recommended for a follow-up is a composition-build vote weighted by damage-band similarity, not a rule — #1907.

**Champion select shows no item advice above the draft's build (2026-12-30).** A card used to name the boots and the
first legendary the draft moved up most, from the next-item read asked with an empty inventory. Moved most is not taken
most: it put forward boots that a clear minority of the mains take in that same draft, right above a build
recommending others. The build is already computed against the draft, and the in-game panel answers the situation
once there is a game to read, so the card was removed rather than given a stricter threshold — #2983.

**The app draws the site's components, as labelled twin copies, not look-alikes** — superseded page by page by the shared layer above (#1732): a component that moves into the layer loses its twin. Hand-ported versions (a skill
order with plain letters, icons without tooltips) were rejected as "not the site". The copies follow the web↔admin
twin rule (`web-frontend-rules.md`): a header names the twin, differences are marked app-specific, and the app's
behaviour sits in shims beside them (`useSiteShims.ts`, `utils/data-dragon.ts`) so the copies stay verbatim. The
shared types and utils live under `desktop/app/shared/` at the site's paths so `~~/shared` imports resolve
unchanged. A verbatim copy over the size limit (`LeaderboardRow.vue`) is recorded in the size baseline beside its
twin rather than split away from it. The app's window is narrower than the site's pages, so where a site
row does not fit, the twin carries marked width adjustments (the leaderboard row gives the Riot ID its content width
and reserves the sub-mains column only where it shows) and the build view's narrow column uses the site's compact
home-page row instead, with the tag under the name — a truncated name was the first thing reported. The layer that would end the copies was #1687
(2026-09-27); it shipped as #1732 and #1756 (build core view).

**The pages the app shares with the site are one implementation, in a Nuxt layer both apps extend (2026-10-01).**
The product owner's call: champions, tier list, matchup, truemains and favorites must be *the same pages* in the app
and on the site, not look-alikes kept in step by hand — the twin copies below drifted at the page level, where nothing
was copied, and every layout request applied to one side left the other behind. Those pages, and everything they are
built from, move into `web/layers/common`: the site registers it on its own (`web/layers/*`), the app `extends` it.
The layer sits inside `web/` because the site's image builds from `./web` alone. A shared page is a component
(`components/page/*`) that each app's route wraps with what is its own — the site's head tags, the app's scroll
container. The environment differences are a short host contract (the layer's `README.md`): `useApiFetch` (the site's
Nitro proxy; the app's shell, with the site's `/static/*` answered from Data Dragon in the same shapes),
`useChampionSlugs`, `useCanonicalIcon`, and two components the app cannot draw the site's way (`SkeletonImage`,
`RankIcon`). The design system (`theme.css`), the Nuxt UI theme and dark mode come with the layer, so the app's own
pages take the site's materials too, and the app reads the site's `shared/` instead of a copy. What stays the app's:
the dashboard, the draft and the champion page. The pages moved one PR each — tier list, champions, truemains, favorites, matchup — and the
twins they used went with them; the twins left serve the app's own pages (2026-10-01) — #1732.

**The build pane shows the site's core without its build path, and a true main's own build on a click.** The
site's core blocks (`Champion/Core/*`) keep the site's layout — summoners over starter, skill order over boots,
spread by flex, the rune block in a 272 px column beside them at the heights the site matched (148 / 152 px) — but
the runes go beside the rest from a 36rem container instead of 48rem, since the pane is ~630 px, and the build path
is left out: the build tree right under the core draws the same path item by item, and in a short pane the line
said it twice. A build with no branch to draw (a thin sample) states the path instead of the tree. The tree twin
takes its node size and gaps as app-specific props (28 / 10 / 20 px against the site's 36 / 22 / 44). The build rows
are icons alone — the keystone with the secondary tree as its badge, three items, the win rate — since an item's
name spelled out said less than its icon and cost the width; the column went from 22rem to 18rem, the most a
15-character Riot ID still fits. A true main in the list opens *their* build on the champion (the player-scoped
champion endpoint, their latest patch with enough games; on the lane asked, else across lanes) in place of the lane
build, with a line saying whose it is and a link to their profile — the reason to list them in a draft is to copy
what they run. The shell reads that one path pattern beside its fixed list (2026-09-28) — #1671.

**In champion select, a true main's build is their draft build: the composition build read from their games alone,
else their usual build.** A click on a main (listed, or picked in the list's search) showed their usual build on the
champion whatever the draft; the product owner wanted the draft's answer in that main's context. So the same
`composition-build` takes an optional `player` (a Riot ID, resolved like every player route, 404 when unknown) that
restricts the sampled games to that player's, every other rule unchanged — the role opponent, when pinned, is still a
hard filter. A main who never faced the lane opponent (or never played the champion on the lane) answers
`matchupFound: false` or no game, and the view falls back to their usual build, saying "no game against this draft";
a found one says "against this draft" with its game count, however small. The app asks it through the shell's shared
POST without the draft's `replaces` key, which would cancel the draft's own build. Outside a draft
(a champion's page) nothing changes (2026-10-08) — #1987.

**Icons are bundled at build time, routes live in the hash, and images are drawn without a `load` gate.** The
packaged app has no server to resolve an icon and a CSP that reaches only Data Dragon and Community Dragon
(`icon.provider: 'none'` + `clientBundle.scan`); Tauri's custom protocol serves files, not an SPA fallback, so a
history-mode path would 404 on reload; and WKWebView never reported `load` for images inserted after the first,
which left fade-in-on-load art invisible for good — the twinned `SkeletonImage` therefore draws as soon as it
decodes (2026-09-27). The loading skeleton (#1949) waits for no event either: `img-skeleton` paints it as the
opaque picture's own background, which the decoded picture covers, pulsing for a few cycles only. Transparent
pictures (lane glyphs — bundled, so instant — runes, rank crests) get none, since it would show through them
(2026-10-06).

**The beta ships unsigned, as GitHub pre-releases resolved by the site, and updates itself.** The product owner chose
an unsigned beta over paying for Apple notarisation and a Windows certificate before anyone has used the app; the
download page carries the one-time Gatekeeper / SmartScreen steps, and signing waits for the public release. The
installers are `desktop-v*` pre-releases on the site's own repository — pre-releases because GitHub's "latest" must
stay the site's, and `deploy-prod.yml` skips those tags because it runs on every published release. The site resolves
the newest one server-side (`/api/desktop/download/{platform}`, `/api/desktop/latest.json`), so neither the page nor
the installed app names a version and a new build needs no site deploy. The Tauri updater ships from the first beta —
without it every tester stays on whatever they installed — offering the update in a toast and never restarting on its
own, since a restart mid champion select would cost the draft. The download page is public, marked beta
(2026-09-28) — #1719. Revised: the app checks its feed every fifteen minutes, not only at launch, downloads
a new build in the background and installs it itself at launch when no champion select or game runs — see below.

**The app is versioned by hand, built on every bump for preprod, and promoted to production by hand.** A site release
is not an app release, so the app keeps its own version (`tauri.conf.json`), bumped in a PR; merging a bump to
`develop` builds it and publishes a `desktop-v<version>` pre-release, which preprod's site serves (channel `beta`).
Production (channel `stable`) serves only the one release promoted through the `Desktop promote` workflow — a
version typed in by the product owner, not computed from commits, and not tied to the site's release because the
promotion must wait for the endpoints the build reads to reach production. Supersedes "tag `desktop-v*` to ship";
the updater keeps polling production only, so testers install beta builds by hand — revised by #1779: each build polls its own site (2026-10-01) — #1772. Revised by #1799: every app change builds a preprod beta, and a bump
reaches production without a hand promotion, once production runs what it reads — see below.

**Every app change ships to preprod; a version bump ships to production once production runs what it reads
(2026-10-02).** The product owner's call: a tester should not wait for a throwaway bump to try an app change, and
nobody should have to remember a promotion. Each push to `develop` touching the app (`desktop/`, `web/layers/`,
`web/shared/`) builds the preprod flavour as `desktop-vX.Y.Z-beta.N` — the run number, not the commit SHA, because
the updater installs only a strictly greater semver; the SHA is in the notes, `X.Y.Z` the bumped version or its next
patch once that one has its production build. Only the version stays by hand: a bump builds the production flavour
as a draft, served on truemain.lol as soon as the site release running in production contains the bump commit or
does not differ from it on `web/` and `backend/{Api,Core,Data,Observability}` — checked after the build and after every site
release's rollout — so the production app is never newer than the production API it calls (the gap #1772's hand
promotion guarded against). `Desktop promote` remains for rollbacks. The last ten betas are kept, and the site reads
up to five pages of releases, so the stable one is never lost behind them — #1799.

**The dashboard is read from the player's own client, not from TrueMain's API, and built from the site's profile
components.** The dashboard is for whoever installed the app, and TrueMain only tracks true mains, so the site's
profile endpoints would leave most players with an empty page until #1682 settles an intake. The client already knows
every player: the shell reads the ranked standing, the profile background skin and the latest 20 games from the LCU
on demand (a Tauri command, not the pushed state — the record only moves when a game ends), each game's full
scoreboard once per launch (kill participation, damage share, both teams) and, since #2075, its timeline with it (the
performance score's marks; a remake's is not read), all cached by game.

**Installing the app never feeds the ingestion pipeline (2026-10-06).** The intake #1682 was waiting on is not built:
the dashboard (profile, history, form tiles, LP curve) and the draft's "My pool" (the client's champion mastery) are
complete for any account from the local client alone, so an install never enters the mains population nor spends
the regional ingestion budget — the two things a self-serve intake would have had to defend. A tracked main gets a
link from the dashboard to their site page (#1942); an untracked player gets no prompt and no empty state. To be
revisited once the production key (#1363) widens the budget, and in light of DevRel's answer on app-driven intake
(#1680) — #1682.

The layout went through three rounds. A DPM-style page of widgets of its own (ranked card, recent-games list,
last-game card, champion podium, chips on the banner) was "not the site"; the site's profile components dropped in
verbatim then read too tall and out of step with the rest; and the site's match-detail panel, twinned into the
accordion, was a different colour and far too big inside a row (2026-09-30). So the ranked card (LP curve, shared since #2029 — its
chart a plain-SVG stand-in for the site's vue-chrts wrapper) is the site's own, and the rest is derived from the
site's and names its source (`components/dashboard/`): 54 px match rows as separate cards (no container around the
history), a result edge instead of a tint, the build shown as on the site (spells over each other, keystone over the
secondary tree, the site's item grid); an accordion that stays on the row's surface with no card inside the card, its tabs the site's link tabs across the
whole row — Scoreboard on 40 px lines with each build laid out as on the match row, Build (laning @15, per-minute
figures, build order, the skill order centred as on the site, for any of the ten), Runes as small tiles (portrait and
keystone beside the page, the name in the tooltip), five a side — fed in the site's detail shape by `player_game`. The
history pages ten games at a time with the site's pagination; the banner and the cards read the latest 20, and a page
past what is loaded reads the client's older pages (`player_history`, 20 at a time, up to 100 games), the pager
offering one page more while the client still has some. Every card is the same `surface rounded-lg`. The champions
and roles cards first carried the heading inside like the ranked card, as forks of the site's; since #2029 they are the
site's own components (`ProfileMainChampions`, `ProfilePositionBreakdown`) with the dashboard's figures in their slots,
so they take the site's frame (heading above the list) and the site's role labels — one design for one concept. The champions card reads performance (games, KDA,
win rate) where the site's reads play rate: the product owner asked for how they fare on their champions. The banner
keeps the player's skin with the site's header vocabulary (name, region flag, level) and repeats nothing the cards
beside it say.

The client keeps no LP history, so the app notes the Solo/Duo standing on this machine at each read, only when it
moved, 90 days deep; the curve and each game's LP gain come from those snapshots — the last before the game against
the last after it and before the next Solo/Duo game, null across a promotion or with a side missing — and start empty
on a fresh install rather than being estimated. The detail's laning @15 and first-to-level-2 are read from the
timeline by the site's rules (the frame at 15:00 against the opposing lane; the second skill point). A participant's
rank is not in the client's data and is not shown. (The performance score is now shown — #2075, below.) The form tiles are the last
five games against the whole sample, in the ranked card's delta idiom (a trend arrow on the data axis, no sign); a
flat move or a too-short sample shows no delta. No composite player score. Remakes are kept out of the list and of
every average. The patch's best picks by lane stay as the no-client state (2026-09-30) — #1683.

**The dashboard's games carry the site's performance score, MVP and ACE, graded on the client when TrueMain does not
hold the game (2026-10-20, reverses the "no score" half of #1683).** #1683 held that the score was not in the client's
data; it is — the score is a pure function of each player's scoreboard line and their leads over the lane opponent at
the canonical marks, and the client serves both. The shell reads each listed game's timeline with its scoreboard (a
remake's is not read) and reduces it to every player's gold, CS and XP at 5/10/15/20/30 by the ingestor's frame rule
(nearest frame within 30 s, `lcu::marks`); the app grades the ten with a TypeScript port of the model
(`utils/performance-score.ts`, `utils/match-performance.ts`) rather than a public scoring endpoint: no game data leaves
the machine, it works offline and on every game the client lists. One model, two runtimes, held together by shared
vectors (`web/shared/fixtures/performance-score-vectors.json`) that the C# and the app's suites both run — the model
changes on both sides or fails on one. A row prefers TrueMain's stored score when TrueMain holds the game (one read of
the player's latest 50 per session; a 404 for an untracked player grades everything locally), and the opened game's
scoreboard is graded the same way, so the row and its detail always agree. A game without its scoreboard and a remake
carry no score. Still no composite *player* score: this is the per-game score the site prints — #2075.

**The app's lists are tables with fixed columns under headers; the tier list is the site's.** (The champions, truemains, favorites and matchup pages have since become the site's own, shared through the layer — #1732; a link to a page only the site has, such as a player's profile, opens it in the browser.) The truemains
leaderboard drawn with the site's `LeaderboardRow` did not line up at the app's width — the row sizes its columns with
flex spacers around a name that takes its content width, so lanes, champion, score and rank drifted from row to row
— and the product owner asked for the table the app's tier list had: a header of column labels and one grid shared
by every row (`utils/truemains-table.ts`, `leaderboard/TruemainsTableRow.vue`, derived from the site's row). The page
carries the site's search, filters and pagination (`LeaderboardFilters` twinned; `TruemainSearch` searches
`/truemains/search`, champions first to filter by). The champions page took that table (champion × lane, most picked
first) in place of a portrait grid, and the tier list became the site's — a card per tier of lane-badged portraits,
its rank, truemains-only and patch filters (`Champion/TierChip`, `EloFilter`, `TruemainToggle`, `SectionCard`
twinned). A champion's true mains list gained the same search, limited to that champion's mains, so any main can be
reached by name, not only the top five (2026-09-30) — #1719.

**The site announces the app right under the home hero, above the strongest picks and their mains, and shows the
real app rather than describing it.** The card under the two teasers and a download page stacked from an alert, a
status line and an accordion were read as unpolished; a first redesign in icon-tile cards was read as generic,
"AI-made". So `/download` is left-aligned typography over one large capture of the app in champion select, the
features are plain columns under a hairline. The home banner shows the app's dashboard instead, whole rather than
cropped — the product owner's call. The capture is the real UI over live API answers: `desktop/app`'s `npm run dev` on the `draft-locked` scenario
(whose build, win rates, games and tiers come from the production API through the dev proxy) at the 1180×760 window,
2× scale, with the dev scenario picker and the fixture player card hidden. Scenarios that carry a fixture
`recommendation` — the ranked-picks podium — are not captured, since those deltas are not measurements. The
dashboard capture is the one exception to "no fabricated numbers" on the site: it can only be taken on the `lobby`
scenario's fixture record (the synthetic player `Synthetic#TAPE` and invented games), and the product owner accepted
those figures for a picture of the app; it carries no TrueMain statistic (2026-10-01) — #1725.

**`/download` follows a game moment by moment, with the app's UI drawn live in HTML (2026-10-16).** Competitor
desktop pages show the product moving; ours described one moment with a still, while the app had grown an overlay,
recordings and goals (since removed, #2074). The page keeps the #1725 capture of champion select under the hero and the left-aligned,
card-free typography, then one section per moment — champion select, in game, recordings — each
with a scene redrawn from the app's components in HTML/CSS (`web/app/components/desktop/landing/`): the ranked
picks and the hover beat (the rune import was cut from the scene: off-topic at that step, the product owner's call), the five overlay panels (the objectives strip since #2193) arriving at their default anchors as the steps scroll
by, the recap with a clip cut and saved. Every drawn value is the app's own overlay-preview
sample (`utils/desktop-landing-sample.ts`, the shape of `overlay-sample.ts`; the win probability runs the shared model
on it) or a sample, and the ranked picks carry no figure, for the same reason the podium is never captured.
The game under the overlay and in the recap is real: a frame of one of the product owner's own games
(`public/desktop/game.webp`, Yone at 13:23, taken from a clip they published), since a champion's splash read as a fake
— the product owner's call, which reverses the first version's "no game capture". The overlay sample follows that
frame (our champion, the clock, the creep score) so no panel contradicts the HUD beside it, and the drawings copy the
app's components class for class: the in-game window's plain frame, the recap's player, timeline marks and Clips
tab. No "after the game" section: the goals card drawn there read as filler — the product owner's call. No caption under the scenes ("Sample values" read as noise), no table of contents under the hero, and short lines in "And between
games". Scenes render their final state on the server and under `prefers-reduced-motion`, and only play while on
screen: they start once they reach the middle of the viewport, and rewind only once fully off it. No performance strip until `docs/desktop-footprint.md`
records a run — #2072.

**`/download` speaks the site's current language and draws the app 0.7 (2026-12-04).** The product owner found the
page dated next to the rest of the site and its scenes no longer the app's. Revises the #1725/#2072 typography above:
- **#2552's clean-up applies here too**: a plain title ("TrueMain desktop app" with its Beta badge) instead of the
  two-tone slogan, each moment titled by its name ("Champion select", "In game", "Recordings") with no eyebrow, no glow
  and no black shadow behind the capture or the scenes.
- **The site's cards replace the hairline columns**: the champion-select points, "Between games" and the download
  block (installers, what it needs, the first launch) sit on `UCard`/`SectionCard` surfaces, the questions in one card;
  icons are muted, not rose gold, since the accent stays scarce. The capture is still a capture, never a card of icons.
- **The scenes follow the app's components again**: champion select draws `DraftTopStrip` (both sides' bans, the
  clock), both teams as tall cards with the lane duel between them, and the podium whose card itself hovers and whose
  bar under it locks (#2465) — no Hover chip, no lock in the strip; the recap gains its header, the zoom bar and
  each clip's origin icon. Still no figure on the pick cards and no lane win rate in the duel: a sample has none.
- **The champion-select capture is retaken on 0.7** with the #1725 method (production API through the dev proxy).
- **Reduced motion no longer freezes the in-game scene.** The visitor's own scroll drives its steps, so under
  `prefers-reduced-motion` the panels still follow the step and only the transitions go; the self-playing scenes (draft,
  recap) still hold their final state. Windows' "Animation effects" off — common on gaming PCs — had left the screen
  static with every panel on, read as "the animation is gone" — #2707.

**`/download` keeps as little text as it can (2026-12-04).** The product owner found the page wordy and the TAB step
noise. One short line under each section title and under the hero; the champion-select points, "Between games" and
the questions stay but as titles alone (no body on the cards, one-line answers, the OS-warning question dropped since
the "Opening it the first time" card says it); "What it needs" folds into the Download line. The in-game scene is four
steps: the TAB step (lane-gold plates and item value) is gone. The drawn champion-select scene comes first, the
capture of the real app under it, inside that section — #2707.

**On a phone, `/download` sends the page to the computer; the home banner stays where it is (2026-12-14).** The
product owner's calls on #2721. A phone cannot install the app, yet its hero offered the macOS installer as the solid
button. So on a phone (`useDesktopPlatform().onPhone`, iPadOS included) the hero's one action is "Send this page to my
computer" — the native share sheet where there is one, else the link copied with a toast (an action's outcome, which
#1661 allows) — and the two installers are plain text links under the line saying the app runs on a computer. A
computer keeps the platform-first buttons (call 2, option b). The page keeps no eyebrow (#2707, call 7). The home
banner keeps its place right under the hero on mobile too, capture included: #1725 applies to every width (call 1,
option a, keep) — #2721, #2725.

**`/download` renders the app's own components, not drawings of them (2026-12-14).** The product owner's call on
#2836. The scenes were the app's UI redrawn by hand, about 1,200 lines that drifted from the app at each release
(#2707 had to redraw them after 0.7). Each scene now mounts the components the app itself renders, fed with the
page's static sample (`utils/desktop-landing-sample.ts`): the draft strip, lane duel and pick cards
(`DraftTopStrip`, `DraftLaneDuel`, `DraftSuggestionCard`, beside the shared `DraftCard`), the overlay's panels
(`OverlayNextItemCard`, `GameBuildPath`, `GameBuildOrder`, `OverlayWinProbabilityBar`, `OverlayStats`,
`OverlayObjectivesStrip`) and the recap (`RecapHeaderBar`, `RecapPlayerControls`, `RecapTimeline`,
`RecapSidePanel`). Those moved to `web/layers/common` as presentational components taking plain props; what reads
the shell, the client or the store stays in `desktop/app` and hands them its data. A scene's frame, beats and
pointer stay the page's own (`components/desktop/landing/`), and the scenes stay inert. So the page shows whatever
the app draws, the app's Lock in button and its empty slot ringed included; a change to one of these components
changes `/download` in the same PR — #2836.

**Game recording asks the player for two things, the resolution and the frame rate, and derives everything else.**
The product owner wants the app to record games and replay them with the player's kills, deaths and assists marked
(Outplayed's job), and to choose the best setting for their machine "without a configuration as complex as OBS",
tuned to break as little as possible. So the settings are `Native`/`1440p`/`1080p`/`720p` and 30/60 fps, plus on/off
(off by default), the queues recorded, a disk budget and a folder. The codec (H.264 in fragmented MP4, so a crash
mid-game still leaves a playable file), the bitrate (one bits-per-pixel constant, not a table per preset) and a
one-second keyframe interval are derived; a preset taller than the game window records at the window's size rather
than upscaling. The settings file is read field by field, a bad value falling back alone. The default is 1080p at
30 fps until #1745 measures what recording costs in game. The highlights come from the game's timeline in the match
history, the live feed noted during the game being the fallback; game time is mapped onto the video by an anchor
fitted from game-clock reads, segmented so a pause or a reconnect moves it. The disk budget deletes the oldest
unpinned recordings first and only the files the app wrote. Two consequences were accepted up front: the app stays an
unsigned beta even though macOS may then drop the Screen Recording permission at each update (the app must notice and
ask again, never record a black video), and a GPL capture library (libobs) is allowed, which would put the desktop app
under a GPL-compatible licence (2026-10-01) — #1744, #1754. H.264 is the only codec: both helpers once also took
`--codec hevc`, which the shell never asked for, and the product owner had it removed with the argument itself. The
shell and the two helpers ship together in the app bundle, so the protocol changed without a compatibility shim
(2026-12-17) — #2891.

**The running game is read through the game's own Live Client Data API, polled every 2 s only while the phase is
`InProgress`, and the frontend receives a snapshot and then changes — never the payload on every poll.** The source is
`allgamedata` on `127.0.0.1:2999` (documented by Riot for third parties, no credentials, no memory reading), verified
against the same pinned Riot root as the client. Two seconds because nothing on the board moves faster than a
purchase, a level or a death, and the respawn timer counts down on screen between readings; the wait doubles to 5 s
while the game loads. Only what moves at the pace of the game is diffed — items, level, K/D/A, death (with the respawn
time read once, at the death) and respawn; creep score, gold and stats change on every reading and stay out until a
panel needs them. Updates are numbered so a missed one is answered by re-reading the state, not by drawing a board
with a gap. The derivation, the diff and the end-of-game rule live in one place (`live_client::GameFeed`) fed alike by
the live poll, a tape and the simulator, so a replay proves what the live path does. A tape keeps game readings raw,
unlike the client readings, because the panels still to come read fields the app does not parse yet (2026-10-01) —
#1748.

**The game opens its own page the way champion select opens the draft — but only from home or from the draft it
started out of.** A player who opened another page by hand during a game is never pulled away from it; the sidebar's
"Game" entry, badged "Live", takes them there. The game's end returns home only from the game page. On its own the page
shows what the in-game scoreboard shows — the ten players lane by lane, ours left and theirs mirrored right, items,
levels, K/D/A, spells, death timers, each side's kills and the clock — and nothing derived from it: it is the frame the
#1747 panels land in. What the API reveals about enemies out of vision (live or last-seen items, death timers) is
undecided until checked in a live game; the gold and next-item panels may only read enemy information the player can
see (`desktop/README.md`, "Reading the game") (2026-10-01) — #1748.

**The Game page's player lines say who each player is, not what the scoreboard already shows** (reverses #1748's
"shows what the in-game scoreboard shows"). Items and K/D/A are on the game's own TAB scoreboard; a second copy in
the companion told the player nothing. Each line keeps the portrait, level, death timer and spells, and carries
instead what the loading screen read through the client (#1753): the Solo/Duo standing (a ranked Flex one when there
is no Solo/Duo standing), whether the role is the player's own — at least half of their recent role-assigned games
in it — or an autofill — under a quarter — the games, win rate and KDA on the champion among their last twenty
("First time" with none), a streak of three or more, and the last ten games as bars. One more client request per
player (the standing); still never TrueMain's Riot key, still no composite score (#1671). Premades and other players'
mastery wait on a live check of what the client answers (2026-10-04) — #1828.

**Each lane on the Game page carries an estimate of the side it favours** (revises #1828's "still no composite
score" for the lane, never for a player). The product owner wants the face-offs read at a glance: an arrow between the
two players towards the favoured side, with its chance. It starts from TrueMain's head-to-head of the two champions at
the position, pulled towards 50 % by 30 games of an even record, and moves in log-odds by each player's form on the
champion they are on — their last ten games on it, looked for up to a hundred games back: win rate (pulled by four
even games) and the gold, CS and XP leads over that game's lane opponent at fifteen minutes (the opponent is the same
slot on the other team in a role queue, so one timeline request a game, through the client). Weights per role —
win rate / gold / CS / XP: top and mid 40/25/20/15, jungle 50/30/0/20, bot 40/25/25/10, support 70/15/0/15 — since a
jungler's farm and a support's gold say little. Anonymous or unread players count as even. Tuned after real games
(2026-10-04) — #1863. The figures behind it are shown since #2985 (below).

**The Game page is one board from the loading screen into the game, with one lane's matchup under it** (revises #1828's
line content, #1863's "the figures behind it are not shown" and #1753's win/loss bars). The loading screen had its own
smaller board that the game then replaced with another layout; the product owner wanted one dense screen that says
more. A recent game is drawn as the champion played, since ten wins on another champion say little about this one; the
bar under it keeps the result, its length as well as its colour. The matchup is ours by default and the hovered row's
while the pointer is on it — tabs were mocked up and refused: pointing at a lane is enough, and leaving the board brings
ours back. It says what the lane's chance is made of: the head-to-head, then the points each player's form moves it by.
Those points are a part of the lane's estimate, never shown as a score of the player outside it. They are taken between
printed percents, ours counted before theirs, so a favoured lane's three parts add up to its arrow; a lane called even
prints 50 % while its parts may end within two points of it. The win rate and games beside them are the last twenty
games', as on the board, while the form weighs the last ten on the champion: each part names its own record. The
streak, "Main role" and "Secondary role" chips are gone: the ten games show the first, and only an autofill is news
(2026-12-30) — #2985.

**The dashboard reads a game's roles from the participant slot, and its build and skill orders from TrueMain.** The
client's history lane is Riot's old position guess and files a roaming laner as a second jungler (a top Yone counted
twelve jungle games out of twenty). On a queue that assigns roles (normal draft, Solo/Duo, Flex, Swiftplay, Quickplay,
Clash) Riot lists each team in role order, participants 1–5 blue and 6–10 red, the order the client's scoreboard draws;
TrueMain's copy of the same games (Riot's `teamPosition`) agreed player for player. Other queues get no role and count
on no lane. The client's game timeline carries kills, buildings and epic monsters only, never a purchase or a skill
point, so the detail panel asks TrueMain's API for the game first (`/truemains/{nameTag}/matches/{matchId}`) and falls
back to the client, leaving the build and skill order sections out rather than announcing them empty (2026-10-01) —
#1768.

**Screen capture runs in a native helper process per platform, not inside the app.** On macOS a Swift executable
(`desktop/capture/macos`) captures with ScreenCaptureKit and encodes with AVAssetWriter through VideoToolbox; the
shell drives it over JSON lines on stdout and `stop` on stdin, and sees it as `game-recording`'s `Capture`. Swift
because those are first-class Swift APIs, where Rust bindings to them would be written and debugged blind; a separate
process because a crash in capture or the encoder must not take the app — or a champion select — down with it, and
because the Windows helper can then be whatever Windows captures best with, behind the same protocol. The output
size, bitrate and keyframe interval are still computed in Rust (`Quality::output_for`) and passed in, so the rule
has one implementation. The spike (`capture-spike`) ran this pair outside the app first; once a real game recorded
cleanly through it (1080p60, 0 dropped frames, no in-game FPS cost), the helper shipped inside the app bundle
(`Contents/MacOS`, beside the app's binary, ad-hoc signed before bundling) rather than as a Tauri sidecar with a
target-triple name, and the app drives it through one crate (`capture-helper`), which the spike shared until it was
retired (#2559). The same helper cuts the clips (an AVFoundation passthrough export) and takes the thumbnails, so the
media stack that wrote a file is the one that reads it (2026-10-01) — #1745, #1744.

**On macOS the app records the game's display with only the game's windows drawn, not the game's window.** A
full-screen game is not composited by the window server, so ScreenCaptureKit's window capture of it delivers only
idle frames: a full-screen ranked game left a black 21 s file for a 33 min game. The display filtered to the game's
app gets the picture whether the game runs full screen or windowed, and still leaves the overlay's panels out.
Windows keeps the window: its helper's display source is the whole monitor, with no per-app filter (2026-10-03) —
#1826.

**Recordings reach the webview through the app's own `recording` scheme, not Tauri's asset protocol.** The asset
protocol answers every range with at most 1000 KiB, and WebKit's MP4 reader asks for each box of the `moov` in one
explicit range and drops the track when the answer comes back short. A video's sample table passes 1000 KiB at about
36 minutes of 60 fps, so a 43-minute game played as a black screen with its sound. The shell's scheme
(`recording/files.rs`) answers an explicit range in full, up to 64 MiB, cuts only open-ended ranges into chunks, and
serves nothing outside the recordings folder; the asset protocol is off entirely (2026-10-04) — #1830.

**The Windows capture helper is a Rust executable behind the same protocol, added to the installer at release time
only.** `desktop/capture/windows` (`truemain-capture.exe`) speaks the macOS helper's commands and events exactly, so
neither the shell, the runner nor the pages have a Windows branch. It captures the game's window with
Windows.Graphics.Capture (no injection, no elevation), converts each frame to NV12 on the GPU with the D3D11 video
processor and hands the surfaces to Media Foundation's sink writer with hardware transforms on (NVENC, AMF or
QuickSync, a software encoder only where the GPU has none, reported in `started`), in fragmented MP4 like the macOS
file. Sound is the game's own process tree through WASAPI process loopback — not the system mix, which would carry a
voice chat. Rust rather than C++ or C# because the `windows` crate already in the app's lockfile covers every API,
type-checks from Linux, and keeps one toolchain; a separate process for the same reason as on macOS. It is not in
`tauri.conf.json`: a Tauri sidecar must exist for every build, `tauri dev` included, so `desktop-release.yml` builds
it and adds it as `externalBin` for the Windows bundle alone, and a development build finds it in `target/`. Windows
asks no permission to capture a window, so `access` reports whether the OS has window capture at all (10 1903+), and
an older Windows reads as unsupported. Without a tester with League on Windows, CI's smoke test records a repainting
window on a GPU-less runner — it proves the protocol, the file, the clip and the thumbnail, not the game or the
hardware encoder (2026-10-02) — #1797.

**The app records only against a real client, into a folder the player can find, and asks for Screen Recording
itself.** A tape or the simulator plays the client's events, not a game window, so neither starts the recorder. The
default folder is the system's videos folder (`~/Movies/TrueMain`), not the app's hidden data folder: the clips are
files the player keeps and shares. The game's objectives on the recap's timeline come from the match history's
timeline only, never the live feed, whose objective events do not always say which side took them — a side is not
guessed. The Screen Recording prompt is asked from the Recordings page, not at launch (2026-10-01) — #1744. The button
always shows macOS's prompt, never System Settings on its own: macOS skips the prompt after a refusal, so the helper
first clears the app's own answer (`tccutil reset ScreenCapture <bundle id>`); Settings opens only when that fails (2026-12-26) — #2954.

**A recording's timeline has the player's events above the track and the game's on it (2026-12-31).** The product
owner read the row above as "what concerns me" and the curve as "the game", and objectives in the first broke that
reading. So kills, deaths, assists and marks sit above; objectives and the turning points between other players sit on
the win-probability curve (on the bare strip without one). An event has one dot: a turning point the player took part
in stays on their row, and an objective that is one keeps a single dot with its points. The curve does not carry every
kill of the game, only its five largest turning points. Both rows open the same tooltip — #2987.

**Clips are cut by hand from the post-game recap in v1, saved clips are never pruned by the budget, and the recap
opens on its own only from the game page or the dashboard.** The product owner's flow (2026-10-01): at the end of a
recorded game the recap shows the game's timeline — the player's kills, deaths and assists, the objectives — and the
player selects periods on it, as many as they want, names each one and saves it as its own video; then they keep the
full game or delete it. This reverses #1744's "trimming a clip by hand: out of scope for v1": manual clips are the v1
way clips are made, and automatic clips (#1766) and instant replay (#1767) wait. A range proposes its own title from
what it holds ("Triple kill on Ahri", "Kill + Dragon") and keeps the player's once they rename it. A saved clip is a
file the player chose to keep, so the disk budget never deletes it (it still counts in the space used); a full game
the player kept is exempt too, and only undecided full games go, oldest first. `recording://recap` opens the recap
only over `/` or `/game` — the pages the game's own navigation would have taken the player to — never over a page
they opened by hand, the game page's rule. The Recordings page follows DPM's layout (the product owner's reference) in
the site's materials; its settings are the short list of #1744 — no OBS (2026-10-01) — #1755, #1777.

**A mark key keeps the 30 seconds before a press as a clip, cut as soon as the game ends (2026-10-20; the length
became a setting with #1767).** The product
owner's pick: a moment the timeline cannot flag — an outplay, a funny moment — had to be found
again by scrubbing the full game. A chord, ⌥⇧0 / Alt+Shift+0 by default (the overlay's Alt+Shift and digit family, at the
far end of the digits it suggests for its panels — counted up from 1, one per panel —, on no default League bind), set in the recording settings, marks the moment
while a game records.
- **Read like the overlay's chords**, by the same key watch: the keyboard's state, only while League is frontmost and a
  game records — no hook, no hotkey, no Input Monitoring. The game gets the keys too, so the setting warns against the
  player's League binds; a panel's chord, a reserved one or a system one is refused, and the overlay refuses a panel
  the mark key's chord in turn.
- **The video's own clock**, read from the capture at the press, so a mark needs no game-clock anchor; written to
  `recording.json` at once (a crash keeps it), a press within a second of the last being the same one.
- **A saved clip, not a kept game.** Once the video is closed each mark is cut into a clip of the 30 seconds before it,
  titled with the game clock at the press: the player chose it, like a clip cut by hand, so the budget never deletes it
  — keeping the whole game for it would spend a full game's disk on 30 seconds. The recap shows the mark with the
  automatic moments and lets the player move the clip's ends; saving an adjusted range replaces the clip, keeping its
  favourite (never one published on YouTube, whose link is the old cut's).
- **Instant replay is this key (2026-10-21, #1767).** No second shortcut: the mark key keeps the 30 s, the minute or
  the two minutes before a press — a setting beside the key, kept on each mark as it is pressed — and the overlay says
  so over the game ("Last 1 min saved") in a window of its own, shown 2.5 s a fifth of the way down the game's screen,
  over the game only, gone with the overlay's hide shortcut but not with the panels' switch (it answers a key the
  player pressed). The clip is titled with the champion the game's player list names and the game clock ("Ahri at
  12:34", "Marked at 12:34" without the champion), and is still cut once the game ends, from the full recording. The
  rolling buffer that would record *without* keeping the full game (OBS's replay buffer) stays deferred: undecided
  until recording's cost in game is measured. No usage counter yet — the desktop telemetry catalogue is the API's
  (#1952) — #2079, #1767.

**Automatic clips default to multi-kills from the double and Flash plays (2026-10-31, revises the entry below).** The
product owner found a game clipped too much with every kind on: the default is now multi-kills **from a double kill**
and a new kind, **Flash plays** — a kill of the player's within 6 s after a press of the key the game binds to the
summoner spell slot holding Flash (the live feed's spells, the client's input settings), read like the mark key: the
keyboard's state, over the game, only while it records with the kind chosen, no hook. A press within 200 s of the
last counted one is not counted (Flash is down: 300 s, ~230 s with every haste); a press typed in chat can still
count, and only a kill right after it makes a clip. The press is the one input not read from the game's events; the
title says what it is ("Flash double kill on Ahri"). The other kinds stay as opt-ins; a settings file of version 1
listing exactly the six old kinds — that version's default, saved untouched — moves to the new default — #2382.

**Automatic clips cut the plays the player picks once a game is finalised, titled only from what the events show
(2026-10-21).** The product owner's reference is DPM's "Recording & clips": the plays worth keeping cut out on their
own, listed beside the full games. Deferred on 2026-10-05 until the manual clips proved used, then put on Sprint 9 by
the product owner — #1766.
- **Six kinds, all on by default, each a setting**: a multi-kill from a triple (doubles come too often), a multi-kill
  (from a double) followed within 45 s by an objective the player's side took — not a tower ("Triple kill into
  Baron") —, an epic monster the player's side stole, an ace by the player's side with a kill or assist of the player
  in the 30 s before, first blood the player drew, and a teamfight — four champions or more down, each kill within 15 s
  of the last, the player killing, dying or assisting in it ("Teamfight 3/0/1"). None picked turns it off.
- **Sources**: the timeline for the player's kills, the objectives and the teamfights; the live feed's own `Stolen`,
  `Ace` and `FirstBlood` for steals, aces and first blood, which the timeline does not mark, sided with the game's
  player list (`/liveclientdata/playerlist`) — a play whose side the names do not tell is left out, never guessed.
  The player's champion in a title ("Pentakill on Ahri") is the one the player list names.
- **Windows**: 10 s before a play (20 s for a steal and an ace) to 5 s after, placed through the anchor; overlapping
  windows are one clip named after its most telling play (a combo, a steal, a multi-kill, an ace, a teamfight, first
  blood); a kind turned off neither clips nor names. The thumbnail is taken at that play.
- **Saved clips like the others**: cut without re-encoding by the helper once the game is finalised, outliving the
  full game, never deleted by the budget (they still count in it). A clip adjusted in the recap becomes a clip of the
  player's own.
- **Not titled from the screen.** "Flash charm", "Insec", "Wind wall the ult" would need reading the video or the
  game's memory (Riot policy, Vanguard): out of scope. The steals, aces and teamfights are not drawn on the recap's
  timeline yet — #1766.

**A clip is published on YouTube through YouTube's own upload page, never its Data API (2026-10-12).** The product
owner's call: the app opens `youtube.com/upload` in the player's browser, drags the clip's file onto it from the app
and hands over a prepared title, description and tags; the player gives the video's link back and the clip keeps it.
The API was the first plan and is dropped for what it would make the app depend on: the upload quota belongs to one
Google Cloud project shared by every install (historically 1,600 units an upload out of 10,000 a day — about six
uploads a day for all players together), raised only through the YouTube API Services audit; `youtube.upload` is a
sensitive scope, so an unverified app is capped at 100 users behind an "unverified app" warning (in testing mode each
account is added by hand and refresh tokens expire after 7 days); and an unaudited project's uploads are forced
private. The browser flow has none of these limits and lets the player pick the visibility in YouTube's form. The file
drag is the shell's (the `drag` crate, path resolved from the clip id, never taken from the webview). Revisit only
with a real user base and telemetry showing the manual steps are the bottleneck — #1815.

**A clip published on YouTube may leave the disk and play from YouTube's embed, framed through a loopback page
(2026-10-12).** The product owner publishes clips mainly to free space: once a clip has a YouTube link, its video file
can be deleted while the clip stays in the library (metadata and thumbnail kept) and plays from YouTube. Only a linked
clip can drop its file, and its link can no longer be removed, so a clip never points at nothing. YouTube's embedded
player refuses to play without a `Referer` (error 153) and the app's page on macOS is `tauri://localhost`, which sends
none — measured in a WKWebView with the app's CSP: a direct embed fails, the same embed inside a page served on
`http://127.0.0.1` plays. So the shell serves that one page on the loopback (`GET /youtube/<id>` only, no new
dependency) and the CSP gains `frame-src http://127.0.0.1:*`; Windows (`http://tauri.localhost`) takes the same path
for one behaviour. A private video does not play embedded, hence "Watch on YouTube" under the player.

A pasted link is **checked before it is kept**, since the clip may then lose its file and show that video in its
place: YouTube's oEmbed endpoint (public, no key, no quota) must answer for it, and its title must be the clip's
(case and spacing aside), the dialog's title being read-only for that reason. oEmbed answers nothing for a private
video, so publishing as Unlisted or Public is required — the same condition the embed needs. It proves the video is
the one published with the clip's title, not who owns the channel: that needs the player's YouTube sign-in, the API
path #1815 dropped — #2005.

**The next item sits over the game board and answers one purchase: what to complete, and what to buy now.** The mains'
choice from where our build stands (#1749) is the decision; its share of the mains, one reason in the site's own
item-context words, the gold left and the components the gold in hand buys are what turns it into a purchase. Two
runners-up and the boots stay small beside it. It is asked again on any item change of the ten players and never on a
timer, because nothing else moves the answer. Our gold joins the game state in 50-gold steps — income crosses one about
every ten seconds — rather than every reading, so the board does not become a change per poll (2026-10-01) — #1751.
Until a starter is bought — anything held but potions and the trinket — the starter sits above it, and replaces the
next item on the overlay: at the start the shop is open for the starter, not a legendary. It is the composition
build's starter basket for the ten champions on their lanes, asked once per game, not a next-item model term: the
item-context counters see a starter item by item, and a basket (Doran's Ring and two potions) is what is bought
(2026-10-08) — #1989.
↳ The lane's standard basket is asked at the same time and shown until the composition's lands: a cold composition build
can take longer than the player stays at the shop, and a failed one must not leave the panel without a starter. A kit
saved without a starter keeps the mains' (2026-12-29) — #2971.

**The next item treats an off-advice item as covering its need (2026-11-01).** When the player completes a legendary the
mains rarely take at that point, few or no games sit behind that prefix, and the panel kept suggesting the need the
player had just answered another way. The advice is a need, not an item: an item that a build-tree branch starts from
re-anchors the advice on that branch (as `ResolveBuildPath` already did); otherwise the legendary's situational needs
— magic resistance, armour, anti-heal, armour or magic penetration, tenacity, read off CommunityDragon's categories and
the Grievous Wounds flag (`ItemNeeds`, the situational whitelist's own attributes) — count as covered, and no candidate
answering one of them is suggested again. Damage and health are no need: every legendary carries one. Components and
boots cover nothing. A branch made only of covered needs still answers rather than going quiet — #2371.

**The next item also says where the game stands in the build, and when the boots come.** Under the item, the build
is one row: completed items, the next one, the rest of the tree walked forward from it (each branch's best candidate
for this game), and the boots at the step the mains most often complete them at — before the first legendary, after
it, after the second. The model had no notion of that step: the boots hung off the root branch, decided apart from
the legendaries, so a player could not tell whether to buy them now. The step is measured by the same item-context
fold as a fourth slot, `BootsTiming`, whose `ItemId` is the step number rather than an item (the boots' first purchase
against the legendaries' first purchases on the timeline; boots seen only in the final inventory count no step). It
carries no situation and no verdict. Below 20 games the row leaves the boots out and the boots column stays. A game
past that step without boots has them as its next step, and they take the panel's main slot: being late on boots is
what the row exists to say. Not backfilled — re-arming the fold would re-count every other slot — so it fills from the
matches folded after the change and the next patch has it whole (2026-10-19) — #2101.

**In game, the next item reads what the enemies have built (2026-10-21).** The app sends each enemy's inventory with
the request (`enemies[].items`, the live game's slots); the API keeps the completed items through the fold's own
catalogue and places the game on the in-game axes (#1750) with the fold's own evaluator, so a bucket here means what it
meant in the counters. A request without inventories gets no in-game axis: none is not an empty one. The live reading is the board as it stands now, not at the
instant the branch opened: the panel is asked again on every purchase of anyone, so it starts at that instant and then
follows the enemies as they build. When one of those axes is the strongest reason, it reads in the app's own words, as
a game state — "once the enemies have built armor" (`utils/built-reasons.ts`) — because the site words none of them
(product decision, 2026-10-05) — #1750.

**The next item's components come in the order the mains buy them, and the gold walks that order (2026-10-21).**
The recipe sorted cheapest first was not how players buy: a main going for Archangel's Staff buys the Tear, then Lost
Chapter, and a back with 800 gold has a right purchase the panel did not say. The item-context fold now also counts,
per (champion, position, patch, item), the rank at which each recipe slot was first bought before the item completed
(`champion_item_component_orders`), the timeline replayed as an inventory: a purchase goes to the item that consumed
it, a sub-component bought towards an intermediate of the recipe starts that intermediate, a component never bought on
its own ranks after the ones that were, an undo is honoured, and a game that bought the item outright counts nothing.
Intermediates get their own order the same way. The read orders the slots by mean rank (ties to the one bought first
more often, then the recipe), reaching back up to two patches until an item holds 20 games; under that, the recipe's
order, marked unmeasured. On the panel the gold in hand covers the components **in that order** and stops at the first
it cannot pay for — never the cheapest first — "≈" when the 50-gold step straddles the sum; an intermediate is one tile,
opened into its parts when some are held or when the gold stops inside it and its first parts are buyable now. The
overlay panel shows it too and is labelled "Build path" (its settings key stays `nextItem`). Not backfilled, like the
boots step: it fills from the matches folded after the change — #2183.

**Every app version is built twice, once per site, and each site serves only its own build (2026-10-01).** The product
owner's call: the app downloaded from preprod is a test build and must read preprod — API, the pages it opens in the
browser, its update feed — and the one downloaded from truemain.lol must read production. A build is tied to its site
at compile time (`TRUEMAIN_SITE_URL`, `src-tauri/src/site.rs`), so one binary cannot serve both: the release workflow
builds a production flavour and a preprod flavour of each version, side by side in the same `desktop-v*` release. The
file names say which is which — `truemain.dmg` / `truemain.exe` on production, `truemain-<version>.dmg` /
`truemain-<version>.exe` on preprod — and each flavour has its own update manifest (`latest.json`,
`latest-beta.json`), so an update never moves an app from one site to the other. The preprod flavour is *TrueMain
Beta* with its own bundle identifier, so a tester keeps both installed. The preprod origin is a repository secret
(`DESKTOP_BETA_SITE_URL`), never written in the repository, and a developer's local builds read it from a gitignored
`desktop/.env.local`. The webview no longer opens URLs itself: it asks the shell to open a *path* on the build's site
(`open_on_site`), which replaces the shell plugin's origin-scoped `open`. Revises the line of #1772 that the
updater polls production only (2026-10-01) — #1779. Widened by #2441: a known player's channels, on a host list.

**The app keeps itself current without the player re-downloading it (2026-10-01).** The product owner's call: a
companion left open all day must notice a new build while it runs, and installing one must not be a chore. Each
flavour polls its own site's feed at launch and every fifteen minutes (preprod's offers every bump merged to
`develop`, production's only the promoted one), downloads a newer build in the background, then offers "Restart now"
in a toast and in the sidebar. A build found at launch, with no champion select or game running, installs and
restarts at once — the player has nothing open to lose yet; one found later waits for the click or for the next
launch, so the app still never restarts under a running phase (`composables/useAppUpdate.ts`). "Check for Updates…"
sits where each platform keeps it: the application menu on macOS, under "About"; on Windows, whose window has no menu
bar, the menu of a tray icon (Open, Check for Updates…, Quit) — the shell only relays the click, the webview runs the
check and answers every outcome, up to date and offline included (`src-tauri/src/menu.rs`). The feed reads the
release's manifest as JSON whatever its type: GitHub serves assets as `application/octet-stream`, which `$fetch` read
as a Blob that the feed's cache relayed as `{}`, so installed betas were almost never offered an update
(`server/utils/desktop-manifest.ts`) — #1789.

**A tab changes on click; the wait shows under a loading bar across the window (2026-10-01).** The site keeps the
outgoing page on screen until the destination has its data, under a bar on the header's bottom edge (#1689). The app
inherited the await with the shared pages (#1732) but not the bar, and has no header to hang it under: a read through
the shell takes seconds when cold (3.7 s measured on the tier list), so a click left the previous tab on screen with
nothing saying it was taken — the product owner's report. The app's route files now catch the shared page's await in a
`<Suspense>` of their own, which shows the page's header over a skeleton, and a bar along the window's top edge counts
every load the pages make — not only navigations: a filter change or a cold matchup recommendation is a wait too. The
site keeps #1689 as it is; only reads no click asked for (the in-game next item) stay off the bar — #1788.

**The in-game overlay draws over the game and nowhere else, and never takes an input from it (2026-10-02).** The #1673
spike's measurements (`docs/desktop-overlay-spike.md`) set the windows: League's Full Screen captures the display, so
each panel sits one level above `CGShieldingWindowLevel` — and, at that level, is shown only while the game's own
process is frontmost, so it never covers the client or another app (the product owner's rule). It can never become key
and ignores the mouse in game: the game keeps every click and key, and the overlay is read at a glance, not used. Its
shortcut and TAB are read from the keyboard's state, because over a captured display no hotkey reaches the app — which
also settles #1752's macOS question: TAB is detected without an event tap, so without the Input Monitoring permission.
The overlay is five independent panels, each its own window placed on its own (#1671's choice over one HUD), on by
default and set up on its own Overlay page since #1819 (2026-10-03; the game page's slideover before) — each on/off and
where, by dragging it on a copy of the screen, taking it off with its ×, and dragging it back from a column of the
hidden panels, or by dragging it in an on-screen preview, the only time the panels take the mouse — plus size and
opacity for all. Five fixed spots stay each panel's default place, no longer a picker:

- **Build path** (the next-item panel, renamed 2026-10-21, #2183): **one item** — the next one, and the gold still
  to earn for it or that it can be bought now — its components in the order the mains buy them, owned / buy now /
  later, and the build row; no runners-up, no boots column; the game page keeps the full panel, from the same
  `useNextItemPanel`. Whole game or only while dead. (Until #2183 it showed no components: which one to buy first was
  not measured.)
- **Every panel waits for the game to start**: the Live Client API answers on the loading screen already, with the
  ten players and a zero clock; a reading counts as a game only once its feed holds `GameStart` (2026-10-04).
- **Win probability**: on screen the whole game, two percentages and a bar in the sides' colours, no labels.
- **Objectives** (#2078, 2026-10-20; one strip since #2184, 2026-10-20): when the dragon pit (a drake, or the Elder
  once a side holds the soul), the Voidgrubs, the Rift Herald and Baron are next up — icons only, the game's minimap
  ones; no names, no "Up", no counts like "2–1", no soul badge (each read as noise, the product owner's calls). **One
  compact strip, not a row per objective** (#2184: four rows took a lot of height for four numbers; the competitor's
  single strip was the benchmark, our look kept): a glass pill each, side by side, the icon and an `m:ss` countdown —
  rose-gold within a minute — or, once it stands, the icon lit (a rose-gold glow and ring) with a green dot. A pill
  that does not matter yet stays in grey with its countdown, so the strip keeps its landmarks: the Herald while the
  grubs are still to come or stand, Baron while the Herald is (19:45 at the latest) — the camp the top side holds
  before it, rather than a fixed clock. A camp taken for good or gone from the map leaves the strip. Every pill is as
  wide as the widest countdown, and the soul race's line is drawn from 0:00, so nothing in a game changes the strip's
  height (a ticking countdown or a camp leaving moves nothing vertically). Under the pills, **the soul race**: blue
  side's drakes on the left, red side's on the right, ringed in their side's colour, meeting at the pit's next drake
  once one has fallen (two hairlines in the sides' colours before). The pit's icon is its next drake's element from the Rift's terrain
  (`gameData.mapTerrain`, which turns after the second drake, the element of every drake after); the API names neither of the first two before they fall, so those read "Drake" with the plain icon rather than a guess.
  The strip's default spot is **top centre** (a timer strip, under the game's own objective announcements), the
  item value's former one: **the item value moved to centre right**, beside the TAB scoreboard rather than over its
  top. A settings file from before the objectives keeps the item value where it put it, and the objectives then take
  the spot no panel holds (`OverlaySettings::with_new_panels_placed`).
  Only the game clock, the terrain and the kills the event feed announces to every player, against the
  season's spawn rules held in one table in the shell (`live_client::timers::RIFT`, V26: Atakhan removed, Baron back at
  20:00, grubs and Herald once a game); nothing read from memory or the screen, no jungle camp, no summoner spell, no
  enemy cooldown — nothing about an enemy the player could not see. The shell sends spawn *times*, which move only when
  an objective falls; the panel counts down on its own clock. Swiftplay, ARAM and every other mode get no timers rather
  than the Rift's wrong ones, and no panel either: no line saying why over the game (2026-11-28). Whether the countdowns match the game's own timers to the second (the grubs' and the
  Herald's despawn is ten seconds later in combat; the Elder's 6:00 after the soul) is only proven in a real game.
- **Your pace**: CS per minute with its curve (from minute 3, so the minion-less start does not read as a climb), and
  gold per minute, from one sample per whole minute the feed keeps (`live_client::pace`) — a change a minute, not one
  per poll. Gold earned is not in the API: it is read as the inventory's cost plus the gold in hand. **Damage per
  minute was asked for and left out**: the Live Client API exposes no damage total, and a figure that comes from no
  measurement is not one the app shows. Beside each figure since #1912, the median of games at the player's Solo/Duo tier — see
  the entry below.
- **Loading screen** (#1753): from the loading screen on — never in champion select, where ranked hides the other
  team — each player's games on their champion among their last twenty Summoner's Rift games and their win rate on it,
  and their last ten of those games (as champions since #2985, blue under a win and red under a loss), each naming its
  champion, role, KDA and date on hover (#1803: the ranked streak chip it replaces, "W3"/"L4", read as nothing), lane against lane. Read through the player's own
  client (gameflow session for the roster, match history by puuid), three requests at a time, ours and our lane
  opponent's first, never on TrueMain's Riot key. Counts only, no score made of them. On the companion window's
  loading state only: the overlay panel it also had was dropped (2026-10-04, #1869) — it duplicated the app, and
  nothing of the overlay draws over the loading screen. A player TrueMain tracks as a true main of the champion they
  are on carries **the TrueMain mark** after their name, here and on the Game page's player line (2026-10-05, #1910):
  the M-check logo alone, no "True main" text — unclear tag names are the common complaint about other companions'
  loading screens — with "True main of <Champion>" and figures from the answer only (their games on it out of the
  last ranked ones, "One-trick", the Truemain score on that champion) in its tooltip. One `GET /truemains/lookup`
  per game (up to ten `Name#TAG:championId` pairs and the game's platform, read from the first history the client
  returns), asked again only when the roster names a new player; same population as the leaderboard (ranked, exposed
  platform, `IsMain AND IsActive`, the ranked-games floor), matched by Riot ID on that platform the resolver's way.
  An anonymous player is never sent. A failed lookup shows nothing. Our own line gets the mark like anyone else's —
  a fact about the player, not a "this is you" highlight (#1803). No leaderboard position in the tooltip: ranking a
  champion's whole population per game is not worth it yet. Hover only: nothing on the loading screen has to be clicked. A player whose identity the client keeps from us (the session leaves out
  their puuid) stays anonymous: their champion and lane show with "Anonymous", never a name even if the client sent
  one, and their history is not requested. Our own line is found by puuid and always read. Neither the session's
  `nameVisibilityType` nor a missing name is a signal: in ranked it keeps the champion select's `HIDDEN` on every
  player while sending their names and puuids, which made the whole board anonymous (#1812's first cut); a player
  listed without `gameName`/`tagLine` has their name read by puuid (`/lol-summoner/v2/summoners/puuid/{puuid}`, #1869).
- **Item value**: only while TAB is held — each team's item gold, a chevron toward the side ahead with the gap, then
  each lane's. Item gold is the full Data Dragon price of each held item, consumables and trinkets left out (#1752's
  rule). The lanes were kept off Riot's scoreboard rows at first, "which move with resolution and HUD scale"; #2186
  reversed that (below): with the lane-gold plates on, the panel keeps only the team totals.

No interactive mode in game: nothing on the panels needs a click. macOS only until a Windows pass is measured
(2026-10-02) — #1673, #1795, #1752.

**Each lane's gold gap sits on the game's own scoreboard rows, placed from the HUD settings (2026-10-21).** Reverses
#1752's "in its own panel rather than pinned to Riot's rows": the product owner found the second table beside the
game's one too many, and a competitor shows the rows are reachable — the TAB scoreboard is drawn at a fixed place for a
window size and a HUD scale, its rows in a known player order. A sixth panel, **lane gold** (#2186): a see-through,
click-through window as tall as the scoreboard's five rows, down its middle, one small plate per row with the gap
between that row's two players and a chevron toward the side ahead (ours blue, theirs red).
- **Placed, never dragged.** The shell computes the window from the game's window frame (the monitor when it fills
  it) and the client's `HUD.GlobalScale` (`/lol-game-settings/v1/game-settings`, read at game start; Riot's defaults
  without a client). The player only has a vertical **nudge** (±60 px of a 1080p screen) for a setup the measure
  misses. The geometry (`shell_state::scoreboard`, mirrored in `utils/scoreboard-geometry.ts`, same test values) is
  sized by the window's height against 1080p, by its width below 16:9: centred across, five rows growing upwards from
  a fixed bottom edge as the HUD scale grows. Its constants come from one real 1920 × 1080 TAB screenshot whose HUD
  scale (~0.3) is read off its ability bar, and the ability bar's growth between League's HUD 0 and 100 (×1.52): to
  be confirmed in real games at several HUD scales, which is why the nudge exists.
- **Rows ↔ players**: blue side (ORDER) on the left, red (CHAOS) on the right whichever side we are on, each team in
  lane order (TOP, JUNGLE, MIDDLE, BOTTOM, UTILITY from the Live Client's `position`), the API's order in a queue
  without lanes. "Mirror scoreboard layout" only turns the left team's rows to read inwards (Riot's description, the
  2015 PBE screenshots): the teams keep their sides, so the plates do not move or flip with it. Rows a player swapped
  by hand on the scoreboard are not followed.
- **The window is transparent**, unlike every other panel's card: macOS needs Tauri's `macOSPrivateApi` for a
  transparent webview — the app ships outside the Mac App Store, the only place that refuses it.
- **TAB held is shared** by the two scoreboard panels; the item value keeps its team totals and drops its lane rows
  while the plates are on. A settings file from before (v3) gets the plates only if its item value was on (v4).

**On Windows the overlay is the same panels in topmost, non-activating layered windows, over Borderless only
(2026-10-02).** The panels, their rule and their placement are the macOS ones: one driver (`overlay/panels.rs`) sizes,
places, shows and drags them on both platforms, and each platform supplies only its window layer. On Windows that is a
Tauri window given what Tauri does not combine on its own — `WS_EX_NOACTIVATE` and `SW_SHOWNOACTIVATE` so the game
keeps the foreground and the keyboard, `WS_EX_LAYERED | WS_EX_TRANSPARENT` so clicks go through (the layered alpha is
the opacity setting), `WS_EX_TOOLWINDOW` and topmost — shown only while the game owns the foreground window, known
by its window class (`RiotWindowClass`) or its process name (`League of Legends.exe`): the class needs no handle on
the game's process, which an anti-cheat may refuse (#1806). Windows draws nothing over a game in exclusive Full Screen, so the settings ask for Borderless or Windowed, as
other League companions do, rather than hooking the game's renderer, which an anti-cheat would see. The shortcut is
Alt+Shift+O, read with TAB from the keyboard's state as on macOS (no hook, no registered hotkey). Built without a
Windows tester: CI drives it on a Windows desktop over a stand-in game (#1806), but a real game has not been played
under it yet — #1798.

**Each overlay panel shows always, while a chord is held, or toggled by one; keys are read, never taken (2026-10-05).**
The product owner's call (UI/UX point 13), after Mobalytics' per-panel hotkeys and players' complaints about overlays
that are always there. Each panel has its own trigger, set on the Overlay page: **Always**, **While held** (a chord) or
**Toggle** (each press flips it; shown or hidden at game start is a setting, and every game starts from it — a toggle
lasts one game, like the ⌥⇧O hide, which still wins over everything). The next item's moment combines with it: a
toggled-on next item in "while dead" still waits for a death. Defaults are today's behaviour exactly — the item value
held with TAB, the others always — so a settings file from before (v2) migrates with no visible change (v3).
- **A chord is a physical key** plus the modifiers and TAB, recorded from `KeyboardEvent.code` and read by position
  (`kVK_*` on macOS; the scan code turned into the game's layout's virtual key on Windows), so it holds on AZERTY.
- **Read, never hooked.** The keys come from the keyboard's state every 30 ms, only those the chords name and only while
  the game is frontmost — no event tap, no hook, no `RegisterHotKey`, so no Input Monitoring prompt and nothing an
  anti-cheat looks for. The consequence is accepted: the game gets every key of a chord too (Tab+Q casts Q). The app
  cannot swallow it and does not try; it **warns** instead, naming what the key does in game, from the player's own
  League keybindings (`/lol-game-settings/v1/input-settings`) or Riot's defaults without a client — a warning, never
  a refusal.
- **Refused**, with the reason shown: modifiers alone, TAB alone (except held, by the scoreboard's two panels — the
  item value and the lane gold, the only chord two panels may share), Esc and Enter
  (menu, chat), the hide shortcut, the system's chords (⌘/Win, Alt+Tab, Alt+F4) and a chord another panel has. The
  rule is `shell-state`'s and is applied again to every file and save: a refused trigger falls back to the panel's default.
- **Suggested** when a panel is first put on a chord: Alt+Shift and a digit per panel, away from Riot's default binds
  (items are on the bare digits). No Tab+Q/W/E/R default. #1915.

**The overlay shows a win probability, from each lane's lead and the map (2026-10-02, refitted 2026-10-04).** The
product owner's call, reversing for the in-game overlay the "no win probability" line of #1671 and #1747. The first
version (#1795) was a hand-set formula over the item-gold lead relative to the teams' average item gold, and it read
backwards in play. Item gold lags behind the side ahead, since the side behind shops on every death. Early, one
completed component moved the bar by tens of points. And the support's gold counted like a carry's. It is now a
logistic regression fitted on our ranked games (`match_participant_timeline_snapshots`, about a million games per
minute mark), in `web/layers/common/app/utils/win-probability.ts` since #1911 (`utils/item-value.ts` adapts the live
game onto it). The inputs are each lane's creep-score, level and kill lead over the opposite
lane at 5, 10, 15, 20 and 30 minutes, with the weights interpolated between the marks. These are the only leads the
game's API shows for all ten players, since it gives nobody's gold but ours. On held-out games they predict the result
as well as the true per-lane gold does (AUC 0.764 at 10 minutes, 0.829 at 15), calibrated within a couple of points.
Gold per thousand measured at about a third for the support of what it is for the other lanes. The support's kills
weigh about half a carry's and its creep score nothing, so the support's lead weighs little. Creep scores reach the
frontend in steps of 10 (`CS_STEP`), so a poll is not a change. The map adds hand-set weights, since the stored
timelines keep no objectives: turrets destroyed (0.12 each), enemy inhibitors down right now (0.5 each, standing again
five minutes after they fall), elemental drakes (0.15 each, +0.6 for the soul at four), and the Baron's buff (0.9) and
the Elder's (1.1) while they last. The buffs last three minutes and two and a half, counted from the kill, since the
feed does not say when a holder dies. The map is read off the game's event feed (`live_client::objectives`), which
every player sees announced. The draft keeps no win probability (2026-10-02) — #1795, #1864.

**After the game, the same model draws the whole game's curve and its turning points — computed on the client
from the client's timeline (2026-10-05).** The recording recap and the dashboard's opened match read the game's
timeline from the client (`GET /lol-match-history/v1/game-timelines/{gameId}`), reduced by the shell to what the model
reads (`lcu::win_probability`), and build the curve in the webview with the shared builder
(`web/layers/common/app/utils/win-probability-timeline.ts`): it works for every game in the client's history, not only
those TrueMain ingested, and costs nothing on our Riot key. A game TrueMain holds is drawn from the client's timeline too: TrueMain stores no curve
(#2009).
The recap keeps the reduced timeline in the recording's metadata at finalisation, so it still draws once the game has
left the client's history; a live-feed-only recording has no curve. One model, one runtime: the C# port the ingestor
ran until #2009 is gone, and the fixture `web/shared/fixtures/win-probability-timeline.json` pins the TS builder's
figures. A turning point is a kill, a turret, an inhibitor, a drake, the
Elder or the Baron, weighed at its own time with only that event changing (creep score and level interpolated between
frames, so the delta is exact under the model); the five largest are listed. The Rift Herald, Voidgrubs and Atakhan
are shown with no figure, never "0 pts". The "slow drift" share (farm and levels building up) was left out. Post-game
only: this changes nothing about the in-game panel, whose compliance question stays open on its own — #1911.

**The player's own account is never highlighted (2026-10-02).** No tint, ring or bolder name on our row — not on the
loading screen, the game page's scoreboard, a dashboard match row's team strip, nor the opened match's scoreboard and
runes. The product owner's call: the player knows which one they are, and the mark only competes with what the row
says. Ours still orders the sides (our team first, our lane opponent's history read first) and the draft board's
selected card stays ringed, since that ring marks the selection, not the account — #1803. One exception, the product
owner's call: the match detail's gold / XP / CS curves draw our line on top in the primary colour, the only way to find
it among ten; the list beside them keys it with a primary bar only — no ring, no bolder name (2026-10-19) — #2102.

**The match detail's Timeline view opens on the ten players' gold / XP / CS curves, above the win probability, built
from the client's timeline (2026-10-19).** The same reduced timeline as the curve (`lcu::win_probability`) carries each
player's gold and experience a minute; the site never has them (it keeps timelines at a few marks, #772), so the
panel is the app's only, and it renders only when the timeline carries gold — never an empty panel. Under the curves,
the team lead as a band drawn with the win probability's own band; the kills and objectives on the time axis from the
timeline's events, as the recap's timeline draws them (2026-10-20): a dot an event, blue above the line for our side, red
below for the enemy's, merged when closer than a dot's width at the rendered size, a tooltip listing a dot's kills
(killer → victims' portraits) and objectives (minimap icons) — the glyph row overlapped at busy moments; a list per side
whose rows pin a line. Modelled on a competing companion's Gold tab (benchmark 2026-10-18) — #2102, #2171.

**The app measures its own use: counters under an anonymous install id, folded per install and day; downloads are
counted by the site's redirect (2026-10-02).** The site's Umami cannot see the app — a static bundle in a webview with a
closed CSP — and GitHub's asset counters cannot say who kept the app or what they open. So the shell keeps a handful of
counters (launches, minutes open, page views, a few features) and sends them every few minutes to a public
`POST /desktop/telemetry`, which folds each batch into one Mongo document per install and UTC day
(`desktop_usage_days`): aggregates, not an event log, since every question the admin page asks is a sum or a distinct
count over install-days. The id is random and drawn on the first launch; nothing read from the League client (Riot ID,
PUUID, rank, games) and no address is stored. The usage expires after 13 months (the CNIL's ceiling for an
audience-measurement identifier); the download counters, which identify nobody, are kept. It is on by default and
turned off by "Share Anonymous Usage Data" in the native menu — not a toggle in the webview, so it costs no styled UI and
sits where macOS and Windows users look for app settings — and `/download` says what is sent. Downloads are counted on
the site's own `/api/desktop/download/{platform}` redirect, posted to `/internal` with the log-ingest key so a download
cannot be forged through the public proxy; crawlers and link previews are skipped. The public endpoint has no secret
to check — an installed app cannot keep one — so a forged batch is bounded by the per-address rate limit and the
per-batch caps, a risk taken knowingly for a beta's numbers — #1805.

**Runes are imported on a click only, from a discreet icon in the runes' corner (2026-10-03).** One of the places
the app writes to the client (with the item set, #1908, and champion select, #1909), so it never fires on a pick, a lock or a phase
change: Riot's player-facing policy forbids an
application acting on the player's behalf, and an import on click is a tool where an import on lock is an automation.
The app owns one page, recognised by its `TrueMain: ` name prefix, and replaces it in place on every import rather than
adding a page per game. With every slot taken and no page of ours, it tells the player to free one and touches nothing
— deleting a page the player made to make room is never acceptable. The button is a small ghost icon whose label lives
in its tooltip (the product owner asked for it discreet but always there), on every build the build view shows, not
only the draft's: a lane build or a true main's page is as much a choice to take as the draft's. Summoner spells are
not imported — the issue asked for them only if as safe, and the client's spell slots are part of champion select's
own state, not a page the app can own and reuse — #1678.

**The app's window is resizable down to 960 × 640, keeps its place across launches, and folds its sidebar into a
rail below 1100 px (2026-10-05).** First step of #1914 (compact mode beside the client, second-monitor mode). The
1180 × 760 default and its layout are unchanged, so the `/download` capture still matches. The minimum is where the
draft's two rows of five pick cards still fit next to the rail: pages keep about the width they have at the default
size (≈ 900 px of content) down to it, and the compact layouts of #1914 will lower it. The size and place are the
shell's own small file (`window-state.json`, `shell_state::window`), not `tauri-plugin-window-state`, which restores
the size in pixels — a window saved on a 4K monitor at 200 % would reopen twice as large on a 1080p one — and keeps
a place as soon as one corner touches a monitor; here the size is kept in points, capped to the monitor, and a place
is kept only while enough of the title bar to grab it is on a monitor, else the window opens centred on the primary
one — #1914.

**The overlay goes on the monitor the game runs on, not the primary one (2026-10-05).** While the game is frontmost
the shell reads its window's frame — on Windows the foreground window's DWM frame, without opening the game's
process; on macOS the game's largest window in the window list, whose owner and bounds need no Screen Recording
permission — and the panels go on the monitor holding most of it (`shell_state::screens`). The last one seen is kept
for the settings' preview while it is still plugged in; before any game, the primary monitor — #1914.

**Nothing pops up by itself during champion select or a game (2026-10-05).** A pop-up there costs attention the
player does not have, the most-cited complaint about companion apps. The update offer is the one toast the app raised
on its own: a build found during a phase is offered in the sidebar only, its toast waits for the phase to end, and an
offer already on screen steps aside and comes back after it. "Check for Updates…" still answers at once, and toasts
that answer a click (rune import, recordings) stay. Badges and chips read as plain words: the game page's streak chip
said "Won 4 in a row" rather than "4W streak" (dropped by #2985); the sidebar's "Rec" stays, the recording sign everyone reads, since
"Recording" truncates the entry's own name — #1914.

**Items are imported the same way, as one `TrueMain: ` item set replaced in place (2026-10-05).** The rune page is no
longer the only write: a second icon, in the corner of the build tree, writes the build on screen as one item set
titled `TrueMain: <champion>` (Starter, Boots, Core, Situational — each only when it has items, duplicate starters
folded into a count), offered on that champion and Summoner's Rift. The app owns **one** set: importing another
champion's build moves it there rather than adding a set per champion or per game; recognised by the same name prefix,
and further sets carrying it are collapsed into one. Same click-only rule as the runes. The client only accepts the
account's whole list (`PUT /lol-item-sets/v1/item-sets/{summonerId}/sets`), so the import is a read-modify-write and
carries its own guards: every set that is not ours goes back as the raw JSON it was read as, in its position (no typed
struct that would drop a field); the list is re-read right before the write and a failed or undecodable read writes
nothing; the list is read again after, and a player set missing from it is reported to the player. The Situational
block is everything else the build tree on screen holds beyond the core path, most played first — never padded. The
skill order is not written into a block title — #1908.
↳ **The Situational block used to be the lane's `Situational` verdicts (item context, #1450), and no longer is
(2026-12-29).** They are the lane's, whichever build is shown, so the shop offered items the app did not show and left
out the ones the build ends on. The set is the build on screen, nothing else — #2971.

**The dashboard has no goals (2026-10-20).** Measurable goals (#1913: local targets on the dashboard's metrics over
the next N games, suggested at the player's own average) shipped on 2026-10-05 and were removed on the product owner's
call while reviewing the dashboard against a competitor's — they did not want them. The card, its editor, `useGoals`,
`utils/goals.ts` and `utils/goal-store.ts` went with it; goals already kept in a player's `localStorage` are left
there, unread — #1913, #2074.

**The dashboard's Today card counts the day from local midnight and sums only the LP it measured (2026-10-16).** A
compact summary of the session — games, W–L, time played, net LP — under the ranked card, prompted by a benchmark of a
competing companion's home. "Today" is the player's local calendar day and a game counts on the day it started, so a
game begun at 23:50 belongs to the evening it was played in. The LP is the sum of the per-game gains the local history
measured (`lpDeltaOf`, the rows' own figure); a day with Solo/Duo games it could not measure shows the partial sum with
the warning dot rather than passing it off as the day's whole, and no figure when nothing was measured — never an
estimate from the standing's difference across the day, which a promotion breaks. It follows the queue filter like
every card but the ranked one, and renders nothing on a day without a game rather than an empty card. The activity
grid's day view already counts the day's games; the card adds the LP and the time, and sits where the rank is read —
#2073.

**The dashboard's latest clips are a small fixed grid of four that opens the Recordings page's own player
(2026-10-18, moved 2026-10-20).** The same benchmark showed highlights one click from the competitor's home, while a
clip saved yesterday was two clicks and a filter away on `/recordings`. The product owner wanted it small — at most a
quarter of the page: four thumbnails, the most recently saved first. It first sat in the right column under the Today
card, two by two; #2074 moved it under the match history, four in a row, because the right column ran far longer than
the history and the page read lopsided. With fewer than four clips the free cells stay as empty slots of a clip's
height, so the card never changes shape as clips come and go. A clip opens the clip player the Recordings page opens
(no second player), "See all" lands on the page's Clips filter; the card reads the same library command and is absent
when the shell records nothing or no clip exists. A recorded game's row opens its recap from a play button, the icon
alone, in a slot of the same width on every row, so a recorded row's teams and build do not sit left of the others'
— #2077, #2074.

**The app's footprint is measured, never estimated (2026-10-05).** Resource use is among the most common complaints
about League companions, so the product owner asked for a lighter app during a game and for its real memory on
`/download`. A figure comes from `desktop/tools/measure-footprint.{sh,ps1}`: the whole process tree (on macOS
WebKit's XPC services, attributed through their responsible process; on Windows every `msedgewebview2.exe` under the
app), Activity Monitor's physical footprint and Task Manager's private working set, median and p95 over a fixed
window per scenario, recorded with date, version and machine in `docs/desktop-footprint.md`. Until a run is recorded
`/download` shows no figure, and a competitor's figure appears only with a published, cited source — user complaints
are context, not numbers. The first waste removed did not wait for the numbers, since it can only shrink them: an
overlay panel's webview exists only while the panel is switched on and a game runs (or in the preview), instead of
four webviews from launch; identical reads from two webviews are sent once by the shell; the update timer skips its
ticks in game. Hiding or throttling the main window during a game, and merging the panels into one webview (which
would reverse the one-window-per-panel choice), wait on measurements and the product owner — #1916.

**The pace panel sets the player against games at their Solo/Duo tier, not against true mains (2026-10-05).** The
product owner's call: "players of my rank" is the comparison a player asks for, and the one OP.GG's, Blitz's and
Porofessor's overlays make. Each figure gains the tier's median at the current minute and an arrow in the data colours
for the quartile the player sits in; the sparkline a faint line of the median. It is a reference, never advice — Riot
forbids an app drawing conclusions for the player in game, and Overwolf's list bans timers and power spikes, not one's
own pace against a reference. The API answers every tier of a lane and the app picks the tier from the standing it
already notes on this machine, so nothing read from the client is sent (#1805). **No Solo/Duo standing → no
comparison**: an unranked or Flex-only player sees their pace alone rather than a default tier presented as theirs.
"Games of Diamond players", not "players ranked Diamond": a lobby is counted at its tracked account's tier, matchmaking
keeping the ten near one MMR. The panel's gold reads a little under gold earned (consumables and sell-back losses are
invisible to the Live Client API), so the gold arrow leans low, never high; the panel's description says so, since a
click-through panel has no tooltip. Iron → Platinum, which TrueMain does not ingest, come from the capped `PaceSampling`
process (see `pipeline-riot-budget.md`) — #1912.

**The dashboard's form tiles carry the median of the player's Solo/Duo tier on their main role, beside the own-average
move (2026-10-20).** From the competitor benchmark (#2076): the tiles said "better than your average" and nothing about
"good at my rank". The reference is the player's **own** tier, not the tier above — the overlay's pace rule (#1912), and
"players of the next tier" would read as a target, which is advice. The main role is the lane most of the games on screen
were played on (the tiles average every lane, the reference names one, in its tooltip); the tier comes from the
client's Solo/Duo standing and is picked on the machine from every tier the API answers, so nothing is sent (#1805).
No standing, no main role, a tier under the sample floor or the benchmark unreachable → the tile shows the player's own
form alone. The figure sits on the tile's label row with the tier's emblem, in the muted text colour — a reference, so
no good/bad colour; the tooltip names the tier, the lane and the games it was read from. Site profiles show no
reference: the tier there would be TrueMain's reading of someone else's rank, and the issue scoped the dashboard — #2076.

**The app hovers, locks and bans in champion select — on the player's click only (2026-10-05).** The product owner
asked for picking and banning without switching to the client. Riot allows decision support, not decision-making, and
forbids an application acting on the player's behalf, so every write is a click: no code path writes on a timer, a
phase change or a suggestion's rank ("lock the best pick"), and the queue pop is never auto-accepted (reportedly not
allowed; out of scope for good). A lock is one `PATCH …/actions/{id}` with the champion and `completed: true`, as the
client's own button sends, once the shell has checked that the client already shows that champion hovered (2026-12-26,
#2945: the bare `POST …/complete` first chosen is answered with a success and locks champion 0, so nothing); "Lock in
<Champion>" is one button in the strip by the clock, away from the cards, so a misclick on a card can never lock, and
it has no keyboard shortcut. A ban always asks first (irreversible, it costs the team one); hovering, banning or
locking a champion an ally is hovering asks too, naming the ally's lane. The frontend never names an action id: the
shell re-reads the session, resolves the player's open action of that kind, and re-reads the client's pickable list
before writing a pick, refusing with a reason the player sees. A ban is checked against the session only (2026-12-27,
#2963): the client's bannable list does not say what can be banned — it has held banned champions and a lone `-1` —
so its answer to the ban decides. In ranked planning, a hover declares the pick
intent on our future pick action (unverified on a live client at the time of writing). What the client does with a
hovered champion when the timer runs out is the client's rule; the app says so and never acts at expiry. Summoner
spells, skins, swaps and trades are not written. Nothing about the enemy that champion select hides is read for
this — #1909.

**During our pick, a click on a suggested champion hovers it; a ban keeps its own button (2026-10-31).** The
product owner found a separate "Hover" button a needless step: in the client a click on a champion hovers it, so a
click on the card does here, while the build it used to open moves to an icon in the card's corner (and out of turn
the click still opens the build). It is still the player's click and a hover is reversible, so #1909's rule holds;
a ban, which is not, keeps a bar under the card that arms ("Confirm") and writes on a second click, the confirmation
popover gone; an ally's pick intent arms the card the same way. The cards no longer grow on hover — #2381.

**The pick is locked from the hovered champion's card, and a hover is silent (2026-11-08).** The product owner wanted
the lock where the choice is made: a click on a card selects (hovers) the champion, and that card — ringed — carries
a small "Lock in" bar under it; the strip's "Lock in <Champion>" button is gone. A hover the podium does not show is
listed beside it with the same control, so a pick can always be locked. It is still its own button, never the card's
click, so #1909's "a misclick on a card can never lock" holds, and an ally's pick intent still asks first. A hover
raises no toast, success or refusal: it is a selection the card already shows, made and remade; a refused lock or
ban still says why — #2465.

**Select, then commit, the same in both phases, as in the client (2026-12-13).** The product owner wanted the draft
to behave like the League client: a click on a champion selects it, one button commits. So during our pick *or* our
ban a click on a card or a search row hovers the champion on that open action (`champSelectHover('ban', id)` for a
ban), its card ringed, and a single button under the champions — "Lock in" or "Ban" — completes what the client shows
hovered (the shell's `plan_lock`, which refuses a hover that changed); the hovered ban is read from our open action's
champion, which `DraftState` already carried. No card or row carries a Hover / Ban / Lock control any more: the ban
bar that armed then banned, the per-row Ban button and the "Lock in" bar under the hovered card are gone, replaced by
`DraftCommitButton`. A ban is still never one click: the commit button is the explicit second action, so it asks no
further question; locking an ally's pick intent still asks, and selecting one still arms the card first. A champion
that cannot be selected says why on its card or row (#2802). A click writes only the list's own kind — the bans shown
in the planning phase, while a click would declare our pick, preview the build — and out of turn a click still
previews it. Revises #2381's ban bar and #2465's lock under the card; #1909's rules hold — #2804.
The same pass made the podium sober at the product owner's request: the commit button is neutral and of normal size
(the selection's ring carries the accent), a card brightens under the pointer and only the selection is ringed (the
pointer no longer moves a ring that lingered between cards), a card without a measured reason carries no figure
instead of a win rate beside the others' deltas, no hover tooltip and no win/pick-rate grid on the cards, an ally's
hovered pick is greyed without a "Hovering" label, and the site's and the app's matchup board draw the champion-select
card (no `board` variant; its side hairline withdrawn since, #2944). Against a podium that read flat: the figures are white (muted when they
hurt) so the rose is the selection's alone, the selected card lifts with a soft glow and is scrolled into view when
it sits past the scroll, the build icon shows only on a card under the pointer or focus — #2804.

**A champion the draft did not rank is drawn like the ranked ones (2026-12-27).** A searched champion, or a selection
the endpoint did not rank, was a small row under a "Not ranked for this draft" heading; the product owner wants it on
the same card, after the ranked ones. The card's reason line says "Not ranked" and it carries no figure, so it never
passes for a suggestion — #2968.

**A player keeps their own builds as kits: an item tree, a rune page and two spells per champion and position, used
in champion select and the overlay (2026-10-21).** Benchmarked on a competitor's "My builds" (a flat item route per
role); ours is a loadout — the item path *and* the rune page *and* the spells — and the path is a tree like our
champion build tree, so one kit covers the branch a main actually plays ("into tanks / into mages"). A path holds at
most six items with the boots, no item twice on a path, a keystone of the primary tree, two different spells; the
first child of a node is the default. Kits live on the player's machine only, in the shell's own versioned file
(`shell_state::kits`), read leniently so one broken kit never costs the others; sharing is a follow-up. A new kit
starts from TrueMain's build on the lane so the player swaps rather than fills. One kit per champion and position
is active: in champion select it takes the build pane (the header names it and switches back to TrueMain's build),
and the existing click-only imports write it — the same one `TrueMain: ` item set (Starter, Boots, then one block
per path) and the same TrueMain rune page, so the ownership rules of #1678 and #1908 hold unchanged. **This revises
#1678 and #1909's "summoner spells are not written"** for a kit only: the spells are the player's own choice, set on
a click through `PATCH /lol-champ-select/v1/session/my-selection` after the session is read, never on a pick, a lock
or a timer; a build's spells are still not imported. In game the next item follows the kit's branch the held items
took (the earliest completed when two were, the first child where it splits), then its boots, with no share, reason
or runner-up — those are the mains' figures — and falls back to the mains' answer, said as such, once the kit has
nothing left — #2185. The boots are a list to pick between, the first the default, still one slot of a full build;
any of them held counts as the boots done; the tree takes legendaries only, components being a build's steps, not
its choices — #2201. The picker groups legendaries by the in-game shop's classes, read from the game data (the
`mItemAttributes` bits — no other source carries them) by the API once per patch and served small, never by the app:
the dump is ~16 MB — #2203. A kit is offered on one or several positions (`positions`, a kit saved on one position reads
as that one), listed on each of their champion pages; the My kits page lists them all and makes new ones for any champion.
**This revises #2185's one active kit per champion and position, which took champion select's build pane:** there is
no switch any more — every kit on the pick's lane is offered in champion select as rows of the build pane's list,
beside the draft's build (still the default, answering the matchup) and the favourite truemains' builds; the kit
picked there is the one the next item follows in game — #2205.

**Game recording is frozen, and kept or dropped on a bar set in advance (2026-11-01, #2364).** The recorder — two native
capture helpers, the clip editor, auto clips, the mark key, YouTube publishing — competes with Outplayed, Medal and
DPM's recorder and uses none of TrueMain's data, while every OS or encoder change pulls the only developer into video
plumbing. No new recording feature ships until the decision. The bar, fixed before reading the figure: **keep it if
at least a quarter of the installs that play a game with the app open record at least one game over 30 days.** The
production app (0.5.0) predates the `gameRecorded` / `clipSaved` / `clipPublished` counters — it only counts the
recordings pages — so the figure is read 30 days after the next production desktop release, which carries them.

**A known player opens in the app, and the shell opens their channels on a host list (2026-11-04, #2441).** The page
is the site's, shared through the layer, and its read is allow-listed for a slug as the API writes them. Its channel
buttons are the one thing it could not take as it was: the webview opens no new tab and has no opener permission, so
a click goes to the shell's `open_channel`. **This widens #1779's rule** that the webview only names a path on the
build's site: here it names a whole URL, because a channel lives on another host and a path could not say which. The
guard is the host list in `channels.rs` — `https` on the default port, no credentials, Twitch, YouTube and X, the
three platforms the page shows. The other link kinds the intake stores stay out: those URLs come from public sources
through the API, and nothing else may reach the system opener from a page's anchor. Not a general "open a URL"
command: a new external link in a shared page needs its host listed there, or it does nothing in the app — #2441.

**The TypeScript side of the shell's contract is generated from Rust, never written by hand.** Every type the
webview read had been re-declared in `app/types/*.ts`, the commands and events re-typed as strings and the refusal
codes matched as strings, linked only by "Mirrors" comments, so a field added in Rust took up to three edits and a
renamed command failed at runtime. `specta` + `tauri-specta` now emit the commands, events, payload types,
refusal codes and the shell's defaults into one checked-in file, guarded by a Rust test that fails when it is
stale. Options considered: `ts-rs` (types only, the command and event names would stay hand-kept). A float is
typed `number` (the shell never sends NaN), a TrueMain API body `unknown` (its shape is the API's contract)
(2026-11-09) — #2494.

**The shell's TrueMain reads are one route table, not code.** The allow-list was code mirroring the API's routes and
the shared pages' reads, linked by nothing: 13 of `lib.rs`'s commits only edited it, a shared page could break the app
with no desktop file touched — the dashboard's apex cutoffs were refused this way, silently — and four bespoke
commands made a second door with its own deadlines. `src-tauri/api-routes.json` now lists each route (method, path as
the OpenAPI document names it, deadline); the shell serves exactly those through `api_get`/`api_post`, a test checks
each route against the OpenAPI document and another every read the app and `web/layers/common` make against the
table. Superseding is the caller's (`replaces`), not the route's: two features post to the same route (2026-11-10) —
#2551.

**`npm run dev` runs the app against a fake shell, not against per-feature fallbacks.** Every composable had carried
a second, browser path behind `insideTauri()` (~48 branches): `$fetch` through the dev proxy, fixtures, `localStorage`,
dev-only toasts — each feature written twice, the stand-ins drifting from the shell. `app/app/dev-shell/` now
implements the generated commands once, typed by them, and `utils/shell.ts` installs it on the dev server only; the
composables keep the shell's path. `insideTauri()` remains for the platform APIs the shell does not wrap (window,
app version, updater) (2026-11-10) — #2553.

**The dashboard is a board: one gutter, columns that end together, and each fact beside what it describes.** The
product owner found the reference client's dashboard balanced and ours loose: three spacings, a right column running
past the left. The page now has one 12 px gutter and two rows whose columns end together: the banner and the clips
beside the ranked card, then the history beside champions, activity and roles. Things of one kind share a size and
their columns: the four clips sit exactly under the four form tiles. The day's totals left their card for today's
heading in the history, above the games they sum up. A strip holding Today and the five lanes under the banner was
tried and refused: it set two unrelated things side by side and dimmed lanes nobody plays, the reference's shape
without its logic. The site's profile keeps its own layout: the board only applies where the host fills
`PagePlayerProfile`'s `lead` slot (2026-12-27, revises #2073 and #2074's placements) — #2966.

**The app's text and images are not selectable (2026-12-29).** The product owner's call: dragging the pointer over the
app highlighted text and lifted images, which reads as a web page. Nothing is selectable or draggable but form fields
and the elements made draggable on purpose (`main.css`). The site keeps its selection — #2971.

**Recordings are read by game, and automatic clips are proposed, not saved (2026-12-30).** The product owner could not
tell what went on loading after a game whose video already played, and the clips cut automatically buried the ones cut on
purpose. The page is now a match list: a row per game with its full video or a clip left, unfolding one large player
with the full game selected and the player's clips under it, nothing else. Editing is a dialog of nearly the whole
window, over the page, instead of a page of its own. The automatic clips moved into its Moments tab, ready to add:
nothing is written to disk until the player adds one, which revises #1766. "Keep" is gone — clips are what outlives the
budget, so a full game has one fate; the games kept before stay exempt, with a way to release them. Automatic clips
already on disk stay, among the player's. DPM's card grid survives as "All clips". An exception to the freeze of
#2364, whose bar still decides whether recording stays (revises #1755, #1766 and #1777) — #2977. The large player
first had a bare seek bar; it carries the game's timeline since the product owner missed it: watching a game is
looking for its moments, not only cutting it (2026-12-30).

**While TrueMain is being updated the app says so and its reads wait, instead of failing (2026-12-30).** The shell kept
only the status of the edge's maintenance `503`, so a deploy read as "Failed to load… The server ran into a problem" and
the page stayed broken once the site was back. The shell now tells that answer by its body; a line under the search says
TrueMain is being updated, and every read waits for one shared probe (every 5 s) before it is sent again, so pages keep
their skeletons and fill in by themselves. The site's answer to the same case, reloading onto the maintenance page, was
not copied: champion select, recordings, kits and the client's own profile work without TrueMain. So nothing local may
wait on it: a read with another source fails at once (`failWhileUpdating`, a game's detail falls back to the client's).
Any other `5xx` stays an error — #2981.
