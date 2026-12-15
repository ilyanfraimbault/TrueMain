# Champion page — builds, SSR prose

Part of the [decision log](../decisions.md). Format: **Decision** — why — `source`.

**Champion timeline-leads ("Lead vs role opponent") was removed; matchups stayed.**
Not worth its maintenance cost; effort went to power spikes instead (since removed too, #1599). `JobMode.MatchupLeadAggregationOnly` and
the `MatchupLeadAggregation` options section were deliberately **not renamed** — they are config-facing
(`INGESTOR_JOB_MODE`) and renaming risks a prod startup failure for no functional gain — #889.

**Power spikes were removed, end to end.**
The panel (per-core-build bars of how much the champion's lead curve accelerated around each completed item and
level milestone, #694, #890, #957) was judged not useful by the product owner: readers did not act on it, and it
cost a fold, three tables, a per-minute timeline grid and a whole branch of retention. Everything went — the
endpoint, the `ChampionPowerspikeAggregation` fold (`JobMode` 12 is retired, not reused), the
`champion_powerspike_*` / `powerspike_sigma_stats` tables and `matches.PowerspikeAggregated`. Timeline snapshots
are back to the canonical marks only. Its earlier decisions (event-anchored bars, build-order intersection,
matchup-scoped rows) are withdrawn with it; bring the feature back only with a new question it answers — #1599.

**"Completed item" is the build path's eligibility rule, shared, not a local restatement of it** (#1021). The
(since removed) power spikes fold tested `IsFinalItem && !IsBootsItem`, but `IsFinalItem` only means "nothing
builds out of this" — equally true of potions, control wards, trinkets, Doran's and support-quest items, all of
which were folded as build items. `FinalBuildResolver.IsEligibleFinalBuildItem` is public and is the single
definition anything reading purchases as a *build* must apply. Ids are mapped through
`GetDisplayedBuildItemId` for the same reason the build path does it, or a transform item would be named one way
by a fold and another by the dim tables and never match.

**The "why this item" card is the situation, and nothing else.**
It shipped with the contrast rate, the sample size and a scope footnote on every line — *"62% against a
magic-damage team · 18% otherwise · 1,106 games / across all ranks"* — and read as a paragraph where a glance was
wanted. #1465 cut all three. The contrast is what makes 62% mean something, so dropping it is a real trade: what
carries the meaning instead is the `Situational` class above the lines, which by construction only appears when an
axis moved the pick by at least ten points *and* cleared significance. The scope footnote went with it, including
the `all matchups` clause shown when `?vs=` was pinned — worth knowing, and worth restoring if a reader is ever
seen to misread a pinned matchup, but not worth a permanent line on every card — #1451, #1465.
#2256 then cut the rate itself: without its contrast, *"41% against a frontline"* read as a probability nobody could
place — 41% of what? — and the `Situational` class above already says the pick moves. A line is now just the
situation, capitalised (*"Against a frontline"*). The ally axes say *your* team, because *"when the team has little
magic damage"* was read as the enemy team — #2256.

**The key term is coloured with the item tooltip's vocabulary, not a new one.**
The card sits directly under an item description where magic damage is already cyan and physical damage already
orange; a second colour system on one surface would read as a bug. So the tones map onto the same
`--color-stat-*` tokens `tooltip-parser/tag-classes.ts` uses, and inherit its rule — Riot colours damage by the
**resistance that blocks it**, which is why magic damage is the magic-resist cyan and not the ability-power
violet. Terms with no stat behind them (melee, ranged, a strong laner) stay uncoloured: the colour marks an
answerable threat, it does not decorate the sentence — #1465.

**A `Preference` renders nothing.**
"No draft situation moves this pick" is a true and even useful sentence, and it was on three quarters of all
items, which turned the section into noise on most hovers. Silence is the honest rendering of "nothing to say
here"; the class still exists in the API for anything that wants it — #1465.

**An axis the front end has no wording for is dropped, never printed raw.**
The API sends axis identifiers and the client owns the prose, so a deployed front end older than the backend can
receive an axis it does not know. It renders one line fewer rather than showing `EnemyArmorPenetration` to a
player. A vitest suite mirrors the backend's axis list and fails when the fold gains an axis with no copy, so the
gap is caught at build time rather than in production — #1451.

**A situational card may be borrowed from another branch of the same build.**
The verdicts are folded over the all-ranks mains cohort (#1450 gave them no elo dimension on
purpose) while the tree a reader hovers is drawn for the page's slice — one rank band, one first
item, one keystone, pruned. The two populations do not build in the same order, so an edge-keyed
card can be attached to a step the picture never draws: on Irelia the finding is measured on
*BOTRK → Wit's End* while the Master+ tree goes *BOTRK → Hullbreaker → Wit's End*, and the card
silently vanished. `resolveItemContext` therefore falls back to the item's single situational
reading elsewhere in the slice, and only then — two readings mean the item genuinely answers
different questions depending on where it is bought, and the exact edge is the only honest key.
The borrowed reading must also rest on **more branch games** than the hovered step, because a
`Preference` over 55 games is a branch too thin for the floors to have tested anything while one
over thousands is a real answer. Nothing is computed client-side: a borrowed card was measured on
the same item, champion, position and patch, one step away — #1518, #1496.

**The build tree carries no situational mark.**
#1451 ringed situational nodes in rose gold to say "there is a reason here, hover me". Removed in #1465: the tree
is already dense with edges, icons and a highlighted main path, and a ring on a third of the nodes competed with
the path highlight that tells a reader what the build actually is. The card is one hover away and says it
better — #1451, #1465.

**Champion URLs are bare slugs, and the slug map is app state rather than per-page async data.**
Two calls, one visible and one not. The visible one: `/champions/ahri`, not `/champions/103-ahri`. The
id-prefixed form was genuinely tempting — the champion id parses straight out of the segment, so the page
needs no map at all and the whole resolution problem disappears. It was rejected on the one ground that
outlives the implementation cost: a URL is permanent once indexed and linked, and the prefixed form is
uglier forever to save work once.
The invisible one is what that choice then forces. A bare slug has to be resolved to an id *before* the
page can fetch anything, and every link on every page has to turn an id back into a slug. Doing either
asynchronously would mean the server renders `/champions/103` links and the client rewrites them to
`/champions/ahri` — a hydration mismatch on almost every page of the site, and a champion page whose
fetches all wait on a lookup. So the `championId → slug` map is loaded into `useState` by an **awaited
universal plugin**, before the first render, and every read of it is synchronous. The cost is one
Nitro-cached call per SSR render plus ~2.5 kB of payload on every page — which is why the endpoint carries
ids and slugs only and is not the existing champion list (~20× larger, and patch-keyed for no reason here).
The slug is DDragon's champion **key** lower-cased, never the display name: the key is stable across Riot's
renames, and deriving from the name would need punctuation rules for `Nunu & Willump` and `Bel'Veth` that
the sitemap, the links and the router would each have to implement identically.
The guard is a **route middleware**, not a check in `setup`: setup does not re-run when only a route param
changes, so a guard written there fires on a full page load and then silently stops firing on every
client-side navigation after it. It 404s an unknown segment rather than rendering the empty-build state —
that state tells a crawler the URL is real and merely thin — and 301s the legacy numeric and mis-cased
forms, which keeps every pre-#1124 link and external backlink alive while consolidating the ranking signal
on one URL. Every builder falls back to the numeric id when the map is empty (DDragon outage, a champion
released between DDragon updates): that link still reaches the page and redirects, where
`/champions/undefined` would not.
One asymmetry is worth stating, because the obvious reading of "best-effort map" is wrong on half of it.
An empty map is cheap for *link building* — every builder falls back to the numeric id. It is not cheap for
*route resolution*: a slug has nothing to fall back to, so during a DDragon outage with a cold Nitro cache
`/champions/ahri` is indistinguishable from a typo. Answering 404 there would ask search engines to drop a
canonical, indexed URL over something transient and self-healing, so `championRouteAction` returns a
**503** while the map is empty and only 404s once the roster is actually known — #1124.

**The champion page server-renders its build as prose — the one SSR round-trip the page pays.**
#926 declined an SSR-enabled fetch on this page because it would put a backend round-trip on every human
page view to serve the unfurl path. #1123 takes the same cost for a different benefit and reaches the
opposite answer, so the difference is worth stating rather than reading as a reversal. Measured on
preprod, `/champions/{id}` shipped **~1.5 kB of visible HTML and zero build content** before JS — no rune
name, no item name, not the word "Runes" — under a `<title>` promising "Ahri Build". A title that promises
a build over a page that delivers a shell is thin content, and it is why the champion pages could not rank
for their own subject. That is a permanent, sitewide ceiling; a share card is one unfurl.
Three things make the cost small enough to accept. The fan-out sits behind a `defineCachedFunction`
keyed on (champion, lane, patch, rank), so it is **one backend call per slice per window, not one per
view** (5 min since #1273, an hour before it — see the entry below).
The endpoint resolves the ids to *names* server-side and returns ~1 kB, so the client never receives the
~373 KiB item map that made "just SSR the existing fetches" impossible in the first place. And it is keyed
on the **URL** filters rather than the reconciled `selectedPatch`/`selectedPosition`, which would flip the
key once the client-only aggregate lands and cost a second round-trip on every load.
Not a #149 regression, and the distinction is the load-bearing one: #149 was a *client-only* fetch racing
SSR and winning, so the server rendered content the client's first render didn't have. This fetch is
SSR-enabled and travels in the Nuxt payload, so hydration reads the same object the server rendered from —
the two agree by construction. Every interactive panel stays `server: false` exactly as before.
Accepted consequences: the summary trails the panels above it by up to one cache window — priced as an
hour here, cut to 5 min in #1273 when that hour turned out to be readable as a contradiction — and it
describes `builds[0]` — the tab the page opens on — never "the best build",
which would describe something the reader isn't looking at. It is **visible**, never `sr-only`: text
written for a crawler and hidden from the reader is cloaking — #1123.

**The build paragraph's cache window is 5 minutes, because it sits next to live numbers.**
#1123 priced the summary's staleness against the share card's: both were 1 h, and an unfurl an hour behind
the page it points at is nobody's contradiction. The paragraph's neighbours are not an unfurl. Every panel
on `/champions/{slug}` fetches client-side and live, so the two ages sit **side by side in one viewport**:
the patch picker (bound to the live `champion.patch`) read 16.17 over prose reading "on patch 16.16", and a
header reading "24 games · 66.7% WR" sat beside "Across 7 ranked games ... win 28.6%" — the same field of
the same endpoint, an hour apart. Early in a patch a sample can triple inside that window, which also
flickered the low-sample caveat on and off.
Keying on the *resolved* slice would fix the patch roll specifically — an unfiltered request keys on an
empty patch while its answer depends on the patch the backend picks, so the entry cannot notice the backend
moving on — but learning the resolved patch means making the very call the cache exists to avoid. So the
window shrinks instead: 5 min still collapses the page-view burst the cache was added for (#926 objected to
a backend hit *per view*, not per five minutes), and no visitor or crawler reads a dead patch number for
long — this paragraph is the only build content in the server-rendered HTML, so its staleness is indexed.
The share card keeps its hour: nothing renders beside it — #1273.

**`hydrate-on-visible` does not make a panel free — it defers hydration, not server rendering.**
The champion page's Truemains card is `<LazyChampionTruemains hydrate-on-visible>`, below the fold, and it
still fired `GET /api/truemains?championId=…` on **every** SSR of every champion page, because
`useTruemainsLeaderboard` defaults to `server: true` and the lazy wrapper has no say in that. So the budget
#1123 argued for — one SSR round-trip, cached an hour, spent on the build summary — was quietly double what
the entry above claims, and this second call had no Nitro cache at all. #1231 opts that one call site out
(`server: false`); the leaderboard skeleton becomes the server-rendered state, which is what a below-the-fold
panel should show anyway. The default stays `true`, because on `/truemains` and the homepage teaser the
leaderboard *is* the content. The general rule this leaves: a `Lazy*` + `hydrate-on-visible` wrapper is a
hydration-cost decision, and any fetch inside it is a separate, explicit SSR decision — #1231.

**The build paragraph is typeset, and rune trees get Riot's colours to do it.**
#1123 shipped the summary as flat grey prose under the build tabs, where it read as a wall of text naming
twenty entities a player normally reads as *pictures* — and, sitting below the panels, as a footnote to the
thing it describes. #1143 changed both. It moved into the right sidebar above Truemains, where it captions
the icon grid instead of trailing it, and each named entity now renders with its own 16 px icon inline and a
colour. That required one new token family, `--color-rune-*`: the five keystone trees in their in-client
colours. It is the second exception to "`--color-stat-*` is Riot vocabulary confined to tooltips", and it
earns the same justification `TIER_COLORS` does — a player reads "Domination" off the red before the word,
and a paragraph naming five runes from two trees is unreadable without it. The discipline is unchanged:
text emphasis only, never a fill, never on a measurement. Sorcery is a blue rather than the client's
blue-violet, the one deliberate departure, because violet is not a hue this app uses. Items take the
existing `--color-stat-gold`; summoner spells, abilities and the pinned opponent stay `text-highlighted` —
inventing three more hues to fill the table is the rainbow the palette exists to avoid.
Mechanically the sentences are built as **tokens**, not as strings a component re-parses: a regex over
finished prose would have to find "Doran's Ring" inside a sentence that also names "Doran's Blade", and the
builder already knows what each fragment is. `championBuildSentences` is those tokens concatenated, so the
paragraph a crawler reads and the one a reader sees are the same paragraph by construction rather than by
review. Em dashes are gone with the aside they set off — the build's share is its own sentence now, which
also means the share survives a build carrying no item data. Accepted consequences: the payload grew from
~1 kB to ~3 kB, 560 B to 844 B gzipped (one icon URL per named entity, and the shared CDN prefixes
compress away — still nothing next to the ~373 KiB item map it replaces),
and the block now sits after the main column in DOM order — deliberate, so a crawler and a keyboard both
meet the page's own build panels first — #1143.

**The paragraph's hover cards are resolved client-side, not carried in its payload.**
#1147 gave every mark in the build paragraph the tooltip its counterpart in the icon grid has. The obvious
implementation — put the tooltip body in the summary payload next to the name — is the one thing this block
must never do: the payload exists *because* naming an item server-side must not drag the ~373 KiB item map
into the HTML, and a hover card needs the whole record (stats, passive, gold), which is most of that map.
So the marks server-render their words and grow their cards at hydration, out of the maps the champion page
was already fetching for the panels. Cost to the page: nothing it wasn't already paying; cost to the
payload: nothing at all. The card is simply absent for the first paint, which is correct — a tooltip is not
content, it is a response to a pointer that does not exist yet.
Two things this pins. The tokens carry a `source` (`item` / `perk` / `perkStyle` / `summoner` / `ability` /
`champion`) rather than inferring the lookup from the tone: a Domination *rune* and the Domination *tree*
share a tone, and resolving one against the other's map yields no card at all — a failure invisible until
someone hovers the one word that has no tooltip. And the tooltip is rendered **disabled** until its map
lands rather than `v-if`-ed around the trigger, because Reka snapshots the trigger element in `onMounted`;
swapping it when the item map arrives is exactly the #1145 bug, which left tooltips able to open and unable
to close — #1147.

**Roaming is gone: no badge, no endpoint, no kill-position table.** #536 shipped a below-the-fold panel, later cut
down to a single `Roamer` badge beside the win rate. The badge was the last thing standing, and it
was wrong often enough to be worse than nothing: the geometry behind it counted *any* kill participation off
the player's own lane, so an ADC who followed a fight into the enemy jungle at 12 minutes read as a roamer next
to a mid laner who actually roams. Calibrating a threshold per lane would have been a second product debate
over a metric nobody came to the page for. So the whole axis is removed — the `Roamer` badge, the
`/champions/{id}/roam` endpoint and its query service, the `Roam` component of the performance score, and the
`match_participant_kill_positions` table with its timeline ingestion. The score's role weights keep summing to
100 by folding roam's weight into `killParticipation`, which measures the same "was this player there for the
team's kills" without the map geometry. Reviving it means re-ingesting positions, not un-commenting a
component.

**A variation card only exists when there is a variation; a settled build says so by being short.** The panel
listed four alternatives cards unconditionally, above a 5% floor. On a champion whose build is not up for
debate that produced a "Summoner spells" card holding one row at 100% pick rate and a "Skill order" card
holding one row at 99.3% — two headings promising alternatives over a restatement of the core block six inches
above them, which is what a reader reported as the page showing too much. #1466 raised the floor to 10% and
made `variationOptions` (`web/shared/utils/build.ts`) return **nothing** when a single option survives, so the
card unmounts; when every category is settled the whole section goes with it. Nothing is lost by the
disappearance: the core block always shows the dominant option of every category, which is exactly why the
card was redundant. The build *tree* stays exempt from the floor — it is the long tail, drawn.

**The panel answers before it nuances, and the build tree is a picture, not a card.** #1466 reordered the
build panel to core → build tree → variations → runes, so nothing sits between the two blocks
that together are the whole answer, and stripped the tree of its `SectionCard`. The tree's icons and edges say
"build tree" without a heading; framed, it made the panel read as a stack of boxes of equal weight, which is
the opposite of what the order is for. The build *path* inside the core block stays alongside it — the path is
the ordered claim, the tree is the map of what branches off it, and they answer different questions.

**The build paragraph is collapsed, moved to the foot of the sidebar, and no longer restates the icon grid.**
#1143 put the prose beside the icon grid as its caption; the feedback was that it reads as the same build said
twice, because for a reader with the grid in view it is. #1466 keeps it — removing it would return the page to
the thin content #1123 fixed, since it is still the only build content in the server HTML — but as a native
`<details>`, closed, last in the right column. Native and not `UAccordion`: Reka unmounts closed content, which
would take the paragraph out of the SSR HTML; `<details>` keeps it in the DOM, and collapsed content is
indexed, unlike `sr-only`, which is cloaking. `championBuildSentenceTokens` also dropped the runes, skill-order
and summoner-spell sentences — each named, in words, a row of icons a few hundred pixels away. That is a real
cost against #1123 (less indexable text) and it retires the rune-tone machinery #1143 built for those
sentences; what is kept is what the grid does not say in words — the scope of the sample, the build's share of
it, and the item progression as an ordered claim.

**A verdict chip inside its own dead zone says nothing, so it says nothing.** The scaling header rendered
`−2.7% Even`: a signed percentage to one decimal on a measurement the word beside it had just declared
insignificant, which invites the reader to take seriously the number the threshold exists to dismiss. #1466
renders no chip at all inside `SCALING_THRESHOLD`, and outside it renders the label alone — "Scales late" is
the answer, and the curve underneath already carries the magnitude.

**The population the numbers come from is stated, not hovered.** The truemains toggle (#1346) explained itself
only in a tooltip, so readers filtered the whole page without ever learning what they had filtered. #1466 says
it in the header stat line ("824 games played by mains" / "across all tracked players"), which makes the
control legible without a hover and without adding a paragraph. Phrased as a description of the games rather
than the name of the control — next to a raw count, "truemains only" would read as a filter chip.

**The patch diff is gone, front and API.** #534 gave the page a section comparing two patches — a signed
win-rate swing plus three "changed / unchanged" badges for the first item, the keystone and the skill order.
It answered a question nobody was asking on a build page: a reader is there to learn what to build *now*, and
the three badges are booleans about a build they are not looking at. #1466 removed the component, the
composable, the `/champions/{id}/patch-diff` endpoint, its query service and read model, and its integration
suite — the endpoint had exactly one consumer. Patch-over-patch movement is still on the page, as the trend
chart, which shows the shape of the change rather than asserting a binary about it.

**No orphan card in the variations row, and the runes fill the height they are given.** Two layout calls from
the same review pass. The variation cards were a two-column grid, so an odd count stranded the last card at
half width on a row of its own — read as a layout accident rather than as a card. They are a `flex-wrap` row
now: each card sits at `basis-64` but may `grow`, so every surviving category shares one row (three of them
laid out 2 + 1 while the basis was half-width, #1469) and a card that does wrap fills its row rather than
sitting stranded. Separately,
the core block's rune column was drawn at a 35 px keystone inside a track sized for it, leaving ~24 px of the
column empty under the shards while the block beside it ran to 148 px. The rune sizes (36 px base, 39 px
keystone) now live as defaults on `BuildPanel/Core.vue` instead of being restated at each of its three call
sites, and the column widened from 240 px to 268 px to hold them — measured, the block and the block beside it
both come out at 148 px. Sized to just under the row rather than over: past that the runes drive the row
height and the *left* side carries the dead space, which is the same complaint mirrored.

**A variation's badge is one number, and the precision is in the tooltip.** Each row ended in two chips —
`76.0% pick` and `53.4% win` — which spent most of a card's width restating their own labels, and were the
reason three categories could not share a row. #1469 cut it to the pick rate alone, no suffix, rounded to a
whole percent; the win rate joins the game count in the hover tooltip, which keeps its decimal. The rounding
is only defensible because the precision stays one gesture away, and the small chip is what makes that gesture
worth making. The champion header's win rate rounds the same way, for the same reason: a decimal next to a raw
game count is precision nobody acts on. `formatPercentage`'s site-wide default is deliberately untouched —
callers that want whole numbers pass `0`, because sweeping every percentage on the site (tier list, matchups,
synergies, trend charts) is a wider call than this one.

**A variation chip's percentage is a share of its card, so it gets its own colour scale — white at rest.**
The chip read its value through `pickRateTone`, the tier-list scale, whose top band is a 4% pick rate. A
variation's percentage has a different denominator entirely: `variationOptions` floors it at 10% and splits at
most three options, so *every* chip a card can render cleared that band and came out rose gold — a colour
that is always on encodes nothing, and the panel read as decorated rather than measured. `variationShareTone`
(`web/app/utils/rate-tone.ts`) bands it at 55 / 35 / 18%: a majority takes the accent, the option leading the
field takes the dimmed step, an ordinary share is plain text and the tail fades to muted. White is the resting
state on purpose — this number is "what people do", not a verdict, so it should be the neutral one, unlike a
win rate. Same reasoning as the pick/ban split (`product-directory-and-tiers.md`): a scale belongs to a
denominator, not to a metric's name.

**The server HTML names the lane's best and worst matchups, and never a panel's empty state (2026-10-09).**
Fetched as a crawler, a champion page carried a sound head and the build paragraph, but also "No matchups
with enough games on this lane yet" and "Not enough recorded games … to measure synergies" — while the API
held dozens of measured matchups. Two causes. The panels fetch client-only, and their loading test read
only `pending`: on the server the status is `idle`, so they fell through to the empty state. They now use
`isLoadingStatus`, so the server renders their skeleton — which also matches the deferred hydration render,
where the fetch has just started. And nothing measured about matchups reached the HTML at all, on exactly
the content a "<champion> counter" search is after. The build paragraph's route now reads the matchups too
and the paragraph closes with two sentences naming the three best and three worst, with their records.
Not by server-rendering the panel: that reopens #149. The read happens *after* the champion fetch, on the
lane and patch it resolved — the panel's own scope, and a matchup read without a patch spans every patch the
aggregate still holds — so a cold slice pays one sequential call, once per cache window. The opponents are
the panel's first rows: one `rankMatchups`, ranked at the panel's size and then sliced, because re-ranking at
three would shrink the exclusion set and let a "best" row of the panel reappear as a worst matchup. A failed
matchup read follows #1557 — nothing is cached and the view gets the empty summary — rather than caching a
paragraph without its matchups for five minutes. Skipped when an opponent is pinned: the prose then
describes that one matchup's build. Each named opponent links to its own champion page, the only
champion→champion links in the server HTML since #1275 — #1954, #1538.

**The champion page defaults to the newest patch its lane can fill, not the newest with any games (2026-10-22).**
A day into 16.21, Caitlyn BOTTOM opened on 16.21 with 125 games while 16.20 held ~8.8k. The build tree prunes
nodes under a tenth of their parent, so it stopped at four items instead of six — the tree logic was right,
the slice was a stub, and it read as a bug. #1109's servable-patch bar did not help: it is site-wide, clears
once forty champions are past ten games, and then moves every champion page with them. Across the 266
directory lines measured that day, 16.21's median was 79 games against 3 119 on 16.20.

- **A per-lane games bar, `ChampionsList:MinDefaultPatchGames` (500)**, applied by `ChampionScopeLoader` to
  the patch-less public read — the idea player-scoped reads already had (`MinPlayerBuildGames`). 255 of the
  266 settled 16.20 lines cleared it, so it holds back a patch still filling, not a champion that is little
  played; the top build's tree only reached its settled depth from a few hundred games up.
- **Or half the champion's busiest patch.** A champion that never reaches 500 would otherwise sit on the old
  patch until the new one overtook it — the whole patch. At half, its tree is about as deep as the old
  one's. The busiest patch always clears its own half, so the rule never comes back empty.
- **Games, not lines.** #1109 counts lines because the directory renders lines; one champion page renders one
  lane's games, and the tree's depth follows them.
- **Every panel follows the champion read.** The front pins `selectedPatch` from its response; the SSR build
  paragraph calls the same endpoint without a patch, so it resolves the same default. Explicit `?patch=` wins,
  and the picker still offers the thin patch. A pinned opponent is the one exception: matchup builds are read
  live from match participants and keep resolving to the newest patch that matchup was played on.
- **The page may sit a patch behind the directory** for the first day or two of a patch. Accepted: both report
  the patch they serve, and a full directory beside a full build tree beats a matching label on a stub — #2249.

**The right rail sticks under the header while it fits in the viewport (2026-12-14).**
Decided by the product owner in #2813 (call 2), on the design lint's `first-viewport-column-overflow`: side by
side (xl), the build column runs three to four viewports while Truemains and Compare with the mains ended inside
the first, leaving the fold deep in one column with empty space beside it.
- **Sticky, not reshuffled.** The rail (`Champion/SideRail.vue`) takes `position: sticky` under the floating
  header, at the same offset as the site's `scroll-padding-top` (`--ui-header-height` + 1.5rem), so Truemains and
  Compare follow the build column down.
- **Only while it fits.** A sticky column taller than the viewport pins its top and hides its end until the page's
  end pushes it up; neither a capped height with its own scrollbar nor that was wanted. `useStickyWhenFits`
  measures the rail against the window (again on its resizes: the build summary opening, a panel loading, a
  window resize) and drops `sticky` when it does not fit, so a tall rail scrolls with the page as before.
- **Below xl nothing changes:** the rail stacks under the build column and never sticks — #2813.
