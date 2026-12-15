# Aggregates, retention and the schema

Part of the [decision log](../decisions.md). Format: **Decision** — why — `source`.

**Champion aggregates are replace-by-scope on *live* patches only. Old patches are frozen and must never be wiped.**
Retention deletes `match_participants` past `RetainedPatchCount` (default 2). The cleanup set originally
spanned all patches, so every aggregation run deleted old-patch scopes and could only rebuild those still
inside the retention window — permanently destroying history, since no source rows remain. The aggregate *is*
the history for that patch; the accepted trade-off is that a frozen patch can never be recomputed — #466,
reaffirmed by #606 and #694.

**"Live" is the retained-patch window, not "has at least one match left".** Old games keep being ingested
long after their patch retired, and retention only sweeps them on its next pass, so the weaker definition let
a retired patch flicker back to life and had its whole history rebuilt over those few stragglers — #466 held
only for patches nobody backfilled. The window is now each platform's `RetainedPatchCount` most recent
patches, ranked by the recency of their newest *game*, shared with `MatchDataRetentionProcess` through
`RetainedPatchWindow` so the two cannot drift. One snapshot per run feeds both the cleanup set and the source
rows, which is also what makes the scope insert collision-free: a pair entering the window mid-run waits for
the next run instead of being rebuilt without its cleanup — #1549.

**Aggregate retention is opt-in per environment: `AggregateRetainedPatchCount` defaults to 0 (frozen forever); preprod sets 2.**
The freeze is right for production history but preprod must stay tiny — #711. *Superseded for production by the
two-level retention below (2026-10-06, #1467), shipped by #1958 (2026-10-22).*

**Build aggregates live for two patches; the long tail keeps a light per-patch record (2026-10-06).** Nobody reads
a build from four patches ago — items have been reworked and the build misleads rather than merely ages — while those
frozen aggregates keep costing storage and aggregation time on a stack that has hit disk-full (#680) and
aggregation-timeout (#600, #632) incidents. So two levels: the full aggregates (everything the champion page renders)
for the current and the previous patch only, and per patch a light record — win, pick and ban rate per champion ×
position × elo bracket, a few thousand rows — which feeds "Trend by patch" and honours its rank filter. The light row
of a patch is written before any of its full aggregates is dropped (never purge first and backfill later: the
history would be gone), and patch N-2 is purged only once patch N has enough matches to be live. This reverses the
production half of #466/#711 ("old patches are frozen and must never be wiped") on purpose — #1467.

**The light per-patch record is `champion_patch_stats` plus the ban pair, folded with every scope replacement (2026-10-21).**
Step 1 of the two-level retention above. `champion_patch_stats` holds games and wins per queue × patch × champion ×
position × elo bracket × population — `champion_aggregate_scopes` summed over the account and the platform, a few
thousand rows a patch. The pick-rate denominator is the same sum over every champion of the lane, so nothing else is
stored for it; `ALL` is the sum of the brackets, as on the scopes. Three calls:
- **Bans stay where they are and join the light level.** `champion_ban_stats` + `ban_scope_totals` are already at the
  light grain (patch × champion × band, no position) with their stored `ALL` band (#920); copying them onto
  per-position rows would repeat each count up to five times. So aggregate retention no longer deletes them — on
  preprod either, which only keeps a few thousand rows a patch more.
- **Folded, not recomputed.** The pattern aggregation is the only writer of the scopes, so the persister subtracts a
  batch's slices from the record before deleting them and adds the rebuilt ones back, in the same transaction, then
  drops the rows a replacement emptied. The record therefore agrees with the scopes on every patch that still has
  them, at the cost of a grouped read over the batch's own slices — not a rescan of the patch. A derivation from
  the scopes after each run was rejected: it reads a whole patch per run, and a run cut short between its steps and
  the derivation would leave a patch stale with nothing to notice it.
- **Backfilled in-process, once.** The first run after it ships finds the table empty and fills it from every scope
  present, in one statement (15 min command timeout) before any fold — the backfill of every patch whose full
  aggregates still exist. A migration could not do it: migrations apply while the previous ingestor still runs, and
  the scopes it replaced in between would be missing from the record.

The subtraction is floored at zero so a record that drifted from hand-edited scopes is rewritten by the next
replacement instead of failing every run on the row's wins-within-games check — #1956, #1467.

**"Trend by patch" and the lifetime games total read the light record; the other cross-patch readers cannot (2026-10-21).**
Step 2 of the two-level retention. `ChampionTrendQueryService` reads `champion_patch_stats` (numerators and the
lane total, mains only as before) and the ban pair, and the homepage's `gamesAnalyzed` sums the record instead
of the scopes — the same figures while the scopes exist, since the record is their per-patch sum, and the only
ones left once #1958 purges them. The trend endpoint gains the optional `eloBracket` filter the record keeps its
bracket grain for (tiers and `TIER_PLUS`, bans summed over the filter's bands as in the directory); the web does
not forward the page's rank filter yet, so the chart and the banner's moves still read every rank. The audit of
every full-aggregate reader found the rest single-patch except account-level reads the record cannot answer —
the truemains leaderboard's games / W-L / KDA cells, its Games/KDA sorts and its per-account top build (every
patch summed), the persona "last game" fallback (`MAX(LastGameStartTimeUtc)`) — and the ops views of the
aggregates themselves (account explorer, aggregation stats, patch coverage). Those change meaning under the purge
and are #1958's to settle before it ships — #1957, #1467.

**Build retention purges a patch's patterns and panels, never its scopes (2026-10-22).** Step 3 of the two-level
retention, and a narrowing of it: in prod the patterns are 95% of the full aggregates' weight (3.8 GB against 177 MB of
scopes), while the scopes are what the truemains leaderboard (games, W/L, KDA, their sorts) and the persona "last game"
sum over every patch at account level, which the light record cannot answer. So `MatchDataRetention:
BuildAggregateRetainedPatchCount` (prod and preprod 2) purges, for a patch outside every platform's live window
(`RetainedPatchWindow`, the pattern aggregation's own rule; it is read from `matches`, so it is never wider than the raw match window either — on preprod, `RetainedPatchCount` 1, that is one patch, measured 2026-10-22 when 16.20 lost 2.3M patterns the run after its last matches were retired), its patterns
(chunked per 5,000 scopes) and every per-patch panel table the full purge drops (one shared list), and keeps its scopes,
its light record and its bans. A patch without a light record is skipped, never purged. Each purge writes
`champion_build_purged_patches`, and every build reader (`WithBuilds`: the scope loader, the builds query, the
directory's patch list and its explicit `?patch=`) skips those patches, so a purged patch is never resolved or served with totals and no build.
The per-account top build of the leaderboard naturally reads the live patches only. The global `champion_dim_*` rows
are left alone: the aggregation inserts them concurrently. Product call, 2026-10-22, #1958.

**Timeline snapshots keep the canonical marks {5, 10, 15, 20, 30} only; retention prunes the legacy per-minute grid.**
The dense per-minute grid grew to ~13 GB / 55.6M rows for exactly one consumer (power spikes); every other
reader uses only those five marks. It was first pruned once a match was powerspike-aggregated (#772, #694);
with power spikes removed, ingestion writes the five marks only and retention prunes every timeline-ingested
match still carrying the old grid, flagged `TimelineSnapshotsPruned` so it is scanned once — #1599.

**Aggregation is incremental per match, flagged on `matches`, never a full recompute.**
Full-recompute self-joins reached ~21.6 min per cycle on prod, making it 5.7× slower than preprod and
ingesting fewer games per day. The flag also dies with the match, so old-patch stats freeze naturally.
⚠️ A migration adding such a flag **must backfill existing rows to `true`** *when the aggregate it gates was
already populated by a full recompute* — otherwise the first incremental run double-counts — #811.
The mirror case: `matches.SynergyAggregated` (#922) ships `false` everywhere on purpose, because its tables are
created empty by the same migration and the whole retained history still has to be folded once. Read the flag's
question as "has this match already been counted *into this table*", not as a blanket rule.
Third case, `matches.BansAggregated` (#920): backfilled to `true` like #811 but for a different reason — the
source rows don't exist. Riot payloads aren't kept, so a match ingested before #920 has no `match_bans` rows at
all; folding it would add to the ban *denominator* while contributing no bans and deflate every rate.

**Folds that read the same input share one pass, not one step each (2026-12-14).**
Each fold used to be its own step: its own flag, pending index, options, registration and drain loop. Two folds
over the same input then load and walk it twice per batch. Where the input is the same, one process loads it once,
folds every aggregate from it, and writes them with their flags in one transaction, so a match is never counted
into one table and not the other. Folds whose input or gate differs stay apart: the matchup fold waits for the
timeline, the scaling fold keys on the stored `Patch`, the ban, profile and item-context folds read other rows.
Merging two existing flags is expand/contract: the merged pass first reads both and folds a match only on the
sides still pending, and the spare flag is dropped once no match differs on them. The synergy and opposing-pair
folds were the first, `ChampionPairAggregationProcess` — #2834, #2840.

**The operator champion game counts are a whole-table recompute of the raw rows, not a fold (2026-10-19, one statement since 2026-10-21).**
`champion_game_counts` (#2132) is the count of what `match_participants` holds now, so it must lose a patch
retention deletes and move a game the lane fix re-positions; a fold-once counter would keep both, and would need a
decrement in retention and in every participant rewriter. `ChampionGameCountRefreshProcess` therefore replaces
the whole table from one grouped `INSERT … SELECT` in a single transaction, so slices no stored match belongs to
vanish with it. It first ran one statement per `(queue, patch, platform)` slice, but the slice columns live on
`matches` only: every large slice hash-joined against a full scan of the participant index, so a run read
`match_participants` once per large slice and single slices hit the 300 s command timeout under load (#2217). One
pass over the retained window with no self-join, under a 15 min command timeout, throttled to 30 minutes and run
after retention, which is why it does not repeat #811's cost — #2132, #2217, #811.

**A retention run that deleted a mass of participants ends with a `VACUUM (ANALYZE)` of the raw match tables (2026-11-04).**
A platform's patch dropping out of the window clears the visibility map across `match_participants`, and the game
count refresh that follows retention in the lane reads that table through an index-only scan, which then falls back
to the heap for each entry while competing with autovacuum: the refresh failed at its timeout on rollover runs only.
Retention vacuums before handing over, from `MatchDataRetention:VacuumAfterDeletedParticipants` participants deleted
in one run, throttled like autovacuum and under its own 60 min command timeout; the lane waits for it. A longer
refresh timeout was rejected: the statement would hold its snapshot, and so the vacuum horizon, for longer, with no
guarantee of finishing — #2444, #2217.

**The pattern aggregation is incremental by slice, not fold-once: a rewritten participant sends its match back (2026-10-19).**
`champion_aggregate_scopes` was the last full recompute — every live scope rebuilt every run, about an hour on prod
and two on preprod late in a patch, growing with the patch. It is not additive (a scope is replaced, never added
to), so it does not take the other folds' fold-once flag. The unit is the slice, (account, champion, patch,
platform): every scope lives in exactly one, and a slice rebuilt from its own games is complete. A run rebuilds the
slices of the pending matches (`matches.PatternAggregated = false`, timeline in) and flags them, a step of
`PatternAggregation:MatchesPerStep` matches at a time, so a run a deploy cuts short keeps what it did. Because the
rebuild is a replace, a change to what a slice reads is handled by sending the match back instead of by the
"live with the first read" rule the additive folds follow: the elo stamping, the lane fix and the role-bound
backfill clear the flag of the matches they touch (`PatternAggregationInvalidation`), MainAnalysis clears it for
every champion whose main-ness it flips. All of them run on the aggregate lane before the pattern step, so no
pattern run can set back a flag they cleared. The bracket is `match_participants.elo_bracket`, read as `UNRANKED`
while empty — no longer re-derived from the snapshots each run, so a scope and the live panels bucket a game the
same way. The migration ships the flag `false` everywhere: the first run is one last full rebuild.
`PatternAggregation:RebuildAll` sends the window back for one run when the slice shape changes, or when
`AggregateNonMainPopulation` is flipped — #1367, #1365.

**Ban rate is its own aggregate pair with a stored denominator, and `ALL` is a stored band — not a summed one.**
Bans come from every ingested match; `champion_aggregate_scopes` is per tracked account, so a ban count folded
in there would be a different population under the same roof. Hence `champion_ban_stats` (numerator) +
`ban_scope_totals` (denominator), folded together so a rate is always one cohort. The denominator is *stored*
because matches are retired after ~2 patches while aggregates are kept forever — once the matches are gone,
nothing else records how many there were. A match has no single elo band (`elo_bracket` is resolved per tracked
player), so it is counted once per band it touched **and** once in a stored `ALL` row: the bands overlap, so
summing them is not the match count. That is the one place `EloBracket.All` is persisted rather than being the
read-time union it is everywhere else — #920.

**Champion profiles are measured from the champion's own games, never labelled by hand.**
`champion_profile_stats` (#1449) answers "what does this champion do" — how its damage splits by type, how much
it heals, shields and CCs, how much of its team's damage it absorbs, how its lane goes at 10/15, which item
archetypes it completes, whether it is ranged — as additive sums per `(champion, position, patch)` folded by
`ChampionProfileAggregationProcess` from the #1448 context columns, the timeline snapshots and the final
inventory. A hand-kept list ("Malphite is a tank", "Lux is AP") was rejected: it encodes one opinion, goes stale
at every rework, and would have to be maintained for ~170 champions across five positions. The profiles are the
dictionary the situational item fold (#1450) uses to qualify a draft, so their honesty is what the whole feature
rests on. Three consequences: the fold takes the **full participant pool** (a profile describes the champion, not
its mains — only remakes and non-canonical positions are excluded); **only participants carrying the context
columns count**, so the flag ships `false` and the pre-#1448 history is flagged without diluting anything; and the
**ranged flag is the one static attribute**, read from Data Dragon and `COALESCE`d on write so a CDN outage never
blanks it, while an item-metadata outage aborts the run — flagging a match without its
archetypes would lose them for good. Shares, means and per-minute rates are read-time arithmetic over the sums;
readers apply their own games floor — an additive fold cannot know a row's final count — #1449.

**A champion's damage profile is read through the fold's snapshot, split by build in a sibling table, and an
unprofiled champion gets a class, never a share (2026-10-05).** `GET /champions/damage-profiles` (#1905) serves the
profile shares for the desktop draft's team damage bars. Three calls:
- **One snapshot rule.** The endpoint, the item-context fold and the next-item read resolve profiles through
  `ChampionProfileSnapshotRules` (lookback 2 patches, floor 100 games — the ingestor options default to it), so a
  bar the player sees and the axis that drives the build advice cannot disagree; a test pins that a client
  rebuilding a team's magic share from the payload lands in the same `EnemyMagicDamage` bucket as
  `DraftAxisEvaluator`.
- **The build split is a sibling table, not a key column.** `champion_damage_profile_stats` holds the damage sums
  per `(champion, position, patch, archetype)`, folded in the profile's pass under the same `ProfileAggregated`
  gate. Adding the archetype to `champion_profile_stats`' key would multiply every row the item-context fold
  reads and change what a profile means; the blended profile stays the draft-time expectation. The archetype is
  the one the final inventory leans on — counted per item, so one hybrid item does not flip an AD build to AP;
  ties go AP > crit > armour-pen > on-hit > tank; `None` when nothing is classified — stored as text (a
  dimension read in ad-hoc SQL). **No backfill**: resetting `ProfileAggregated` would fold every match into the
  profile a second time, and a per-match flag of its own buys one retained window; the table fills forward and
  a build's share is over the table's own games, so a partly covered patch is a smaller sample, not a skewed
  one. `flexDamage` = two builds with opposite dominant damage types each holding ≥ 20% of the games — one cut for
  every champion, not a per-champion list.
- **Fallback = a class, never a percentage.** Preference: measured at the lane → measured at the best-covered lane
  → Data Dragon's `info.attack` / `info.magic` ratings (gap ≥ 3 names a type, else `mixed`) → nothing.
  CommunityDragon's `tacticalInfo.damageType` and Meraki were the alternatives: Data Dragon was already a
  dependency (the ranged flag) with a client, and both others are a new source for the same coarse answer.
  The ratings are hand-authored and old, so they never produce a share — #1905.

**A situation is only allowed to explain an item it could mechanically answer — the whitelist is the feature.**
`champion_item_context_stats` (#1450) measures an item's pick rate at each end of fifteen draft axes and keeps the
axes that move it. Over a patch's games plenty of unrelated draft features correlate with an item's pick rate, so
"significant" alone would eventually surface *"Zhonya's Hourglass, built against AD-heavy teams"* with a perfectly
good p-value, and one sentence like that costs more credibility than ten correct ones earn. Eligibility is
therefore **derived from the item's own CommunityDragon categories**, not from a maintained list: magic resistance
may answer magic damage, armour may answer physical damage / crit / lethality / melee, tenacity may answer crowd
control, Grievous Wounds may answer sustain, penetration may answer a frontline, health *with no resistance behind
it* may answer either damage type. Non-eligible pairs are not merely hidden — they are never counted, which is
also what keeps the table at the scale of the matchup pre-aggregation. Three floors together decide a finding
(games in both buckets, absolute lift, two-proportion significance): a large sample makes a two-point gap
significant and a spectacular gap over ten games is noise, so no single floor is enough — #1450.

**An item is explained only by the end of an axis it answers, not by the axis.** The fold counts both ends of
every eligible axis — it needs both to measure a lift — and the builder kept whichever end took the step more. On a
two-item branch, whatever pushes the rival out pushes the item in, so an item lit up at the end of its *rival's*
situation: *"Lord Dominik's Regards, when the team has little magic damage"*, magic resistance *"against a team with
little magic damage"*. True, and nonsense as a reason to build it. `ItemContextWhitelist.Answers` now names the
end: the threat end of every threat axis; both ends of the axes whose two ends are both situations (the lane
opponent's range and lane pressure, the gold lead at 15); an ability-power item the "team short of magic damage"
end of the ally axis and any other damage item the "already deals magic damage" end; a team-facing item the "no
frontline" end. A finding on the other end is dropped, not inverted — the same gap stays readable on the rival,
whose reason it is. It is applied when the verdicts are built, never at fold time, so it costs a verdict rebuild and
no re-fold — #2256.

**An item-context verdict is about an edge of the build tree, not about an item.**
The first grain measured an item against every game of its slot — "how often does this champion ever finish this
item". That is not a decision anybody makes, and it is confounded by game length: being ahead at 15 minutes means
a longer game and more gold, so *every* late item is completed more often. Measured on production at the time:
851 of 980 findings were `OwnGoldLeadAt15`, 828 of them at the `High` end, and it was the top finding 844 times —
nine situational cards in ten said "when ahead at 15 min". Since #1496 every counter and every verdict is scoped
to the branch the step was taken on, `(slot, parentItem → item)`, and a branch's denominator is the games that
reached the parent **and completed a further item**. The siblings then partition the branch, so no axis can lift
all of them at once and the confounder dies mechanically instead of being suppressed. A step nothing competes
with — no sibling clears `MinAlternativeShare`, the same 10% the build tree prunes its children at — is `Core`
whatever its rate: there was no decision to explain. Draft-time findings are ordered ahead of the gold lead,
whose bands were also moved from ±300 to the measured deciles (±1 800 over 194 510 lanes), so `High` means
snowballing rather than "the game lasted long enough to buy things" — #1496, #1450.

**Verdicts are derived and rebuilt; the counters are additive and folded once per match.**
The same process does both, and the split is the point. The counters follow the house rule (one fold per match,
flagged on `matches`, frozen patches freeze). The verdicts are recomputed wholesale for the scopes a run touched,
which is what makes the API read a lookup with no statistics in it — the requirement the table exists for — and
means a re-tuned threshold costs a verdict rebuild rather than a re-fold of the retained history — #1450.

**A thin bucket widens backwards through patches, both ends together, and says so.**
A situation is much rarer than a champion, so a bucket can be thin on a patch the champion itself is well covered
on; a per-patch floor alone would starve exactly the axes that matter most. The builder folds previous patches
into **both** ends of an axis until the floor is met (never one — two rates read off different windows are not
comparable), up to `MaxPatchLookback`, and records the window per finding so the sentence can say "over the last
three patches". The class and the pick rate are never widened: those describe the served patch alone — #1450.

**The item context carries no elo dimension, unlike every sibling aggregate.**
Splitting by rank multiplies the rows by eleven *and* divides every bucket's sample by the same factor, which
starves the buckets the feature rests on. The verdicts therefore describe every rank together and the read says
so, rather than letting a card look rank-scoped beside panels that are — #1450.

**Known gap: the lane opponent is not held out of a team-level axis.**
An axis could in principle be carried by one recurring lane opponent rather than by the situation. Testing it needs
the opponent as a dimension of the counters, which multiplies them by the number of opponents a champion meets
(~70 measured on production) — prohibitive at this grain, so it is deliberately not done and tracked in #1462.
What blocks the absurd cases meanwhile is the mechanical whitelist above — #1450.

**The next-item model predicts the mains' choice from the item-context counters; it is not a win-rate argmax.**
The desktop app asks on every purchase, so the read must be a lookup: the fold derives, beside the verdicts,
`champion_next_item_terms` — per build/boots branch, each candidate's base log-share and, per axis bucket, the
log-ratio that bucket shifts it by, shrunk towards zero by 50 pseudo-games so a thin bucket costs nothing and no
floor has to be right. A game's score is base + the terms of the buckets it sits in (naive Bayes), normalised
over the candidates it does not already hold. An item's win rate is mostly the game state it is bought in, so it is
returned as a fact, never as the ranking key. Terms read their shift over the served patch plus the lookback
window and their base share on the served patch alone (widened only below 30 branch games) — #1749.

**The model shipped on a held-out measurement, and the measurement says where its value is.** Trained on the
16.16–16.18 counters, replayed on 54 243 real decisions of 16.19 (30 most-played champion-lanes, the mains'
games of one day; `backend/Tools/NextItemEvaluation`): boots top-1 61.8 % against 60.4 % for "the branch's most
common child", and where the two disagree the model is right 400 times to the baseline's 215; legendaries 55.0 %
against 54.9 %, a coin flip where they disagree (534 to 509). The draft composition moves the mains' boots, barely
their items — what the enemies have *built* (#1750) is the lever the in-game panel needs. Grouping correlated axes
so each group spoke once was measured too and did no better than plain summing, so the model sums — #1749.

**The next item reacts to what the enemies have built: seven in-game axes, measured when each decision opened (2026-10-21).**
The draft axes read the enemies' *usual* profile; in game the board says more — a Kai'Sa gone ability power, a top
laner on two armour items. A final inventory cannot measure that, because item *k* was chosen against the enemies'
inventories at the time, so the item-context fold replays the five enemies' `ItemEvents` (stored for all ten) to the
**completion of the parent item** — the instant the decision opened. The first component bought towards the child was
the alternative; it leaks the decision into its own context (which component comes first is part of the choice), so
the parent's completion is the last instant every sibling was still open. Only **completed** items count (the build
path's own eligibility, completed boots, an inventory transform's source); components are replayed past and count from
the event that completed them. Armour and magic resist are **Data Dragon's stats** (`item.json`, a new
`IItemStatsProvider` beside the champion statics: CommunityDragon's catalogue has categories, not figures), summed over
the enemy team and over the lane opponent; healing is life steal or omnivamp (Data Dragon's `SpellVamp` tag — omnivamp
has no stat key), counted per enemy; the damage built is the magic share of the enemies' completed damage items (two
at least); crit counts completed crit items. The whitelist extends under the same rule — penetration answers the
resistances built, armour the crit built, either resistance the damage type built, Grievous Wounds the healing built —
on the build slot only. The **root branch carries none**: at 0:00 nobody has built anything, so every game would share a
bucket. A branch whose parent the timeline never shows completing is not guessed. The axes are marked `[InGame]` in the
axis enum, so draft-time findings still outrank them. The bands are **provisional**, set in item units (an armour item
is 40–80 armour): no distribution of "armour held when this decision opened" existed to put quantiles on, so every run's
summary reports the quantiles it measured (`builtAxes`), and the bands move onto them after the preprod re-fold, as the
gold lead's did. Counters stay additive per match, so a backfill is a re-fold of the retained window; no migration
re-arms it — the axes fill from the matches folded after the deploy, both ends of a bucket from the same games, and the
next patch has them whole (the #2101 / #2183 rule) — #1750.

**The site does not show the in-game axes of what the enemies built; the overlay alone reads them (2026-10-05).**
They are marked `OverlayOnly`: the fold counts them and the next-item model derives terms from them, but the verdict
builder never judges them, so the champion page's hover cards and their vitest mirror stay as they are. The app words
them itself, as game states ("once the enemies have built armor") — product owner's call on #1750.

**The fold loads the enemies' timelines one query per side, and the batch size waits for a measurement (2026-10-21).**
The item-context fold read the cohort member's timeline only; it now also needs the enemies'. They are asked for by
team — every match of the batch that needs that side in one array — and only for untracked participants (a tracked
one came with the builds), so a batch costs two more round trips and five more timelines per match with a member on
one side, never a query per match: the bound the pattern fold lacked when it was OOM-killed (#600).
`MatchBatchSize` stays at 300 until a preprod re-fold measures the batch; resizing it from an estimate is what the
issue ruled out — #1750.

**No pick+ban "presence" figure, despite it being standard elsewhere.**
Pick rate's denominator is tracked mains' games at a lane; ban rate's is every observed match. The two are not
addable, and a presence number computed from them would be arithmetic without meaning. Offering a meta-wide
pick rate purely to make them addable was rejected: it would put two different pick rates on the same page —
#920.

**A dimension's identity is enforced by the schema, not repaired afterwards.**
`champion_dim_rune_pages` kept the two secondary perks in the player's selection order, so one page existed
as `(8451, 8444)` and `(8444, 8451)`. The 11-column unique index does not catch a permutation, so the page's
games and wins were split across both rows — roughly halving its displayed pick rate and distorting the
top-N. It reached 48% of the dimension (20 370 pairs) before anyone noticed, because the two rows render
pixel-identically (#911). `champion_dim_starter_items` failed the same way one level up: its unique key was a
string the application built by joining the basket in *price* order, so a re-priced starter — or an item
whose metadata went missing, which prices it at 0 — re-keyed a basket already stored, and 17 baskets sat
split in production. Both were first answered with a repair (a pipeline step, a data migration), and both
came back, because a repair leaves the state reachable.

Since #1418 the guarantee is in the schema: a UNIQUE index over each dimension's *canonical expression*
(`LEAST`/`GREATEST` on an order-insensitive pair), a CHECK on the two dimensions whose canonical form is a
column order so a writer regression fails loudly, and for starter baskets a **stored generated column** —
Postgres derives the key from the basket itself, ids ascending, so no writer computes it. Identity may not
depend on data that changes, and item prices change. `champion_dim_builds` and `champion_dim_skill_orders`
stay on their plain column index: there the order *is* the datum. The ingestor's dimension resolver inserts
with `ON CONFLICT DO NOTHING` and re-reads, so a disagreement between its normalisation and the schema's
costs a re-read instead of a failed aggregation run; `RunePageDeduplicationProcess` was deleted with the
merge folded into the same migration that adds the constraints — #1418, #911, #924.

**A champion stat row's invariants are write-time CHECKs, added `NOT VALID`; the one lane sentinel is pinned, not
made `NULL`.** Every table with an `int Games` and an `int Wins` carries `Wins <= Games`, applied by convention in
`Data/DataQuality/ChampionStatInvariants.cs` so a new stat table gets it from its first migration;
`champion_matchup_stats` adds `LaneGames <= Games`; the fold lane columns (matchups, opponents, synergies and their
baselines, profiles) must be one of the five canonical lanes, and an opponent or partner a real champion (`> 0`).
The reason is the #1418 one moved to the counters: the folds are additive and a frozen patch is never recomputed
(#466), so a writer regression is permanent the moment its patch freezes, and only a constraint fails it on the
batch that would have written it. **`NOT VALID`, deliberately:** every insert and update is checked from the
migration on, but the rows already written are not scanned — frozen patches hold rows folded under older rules
(positions before #1087, lane counters folded off their own flag before #1445) that nothing can rebuild, and a
failed `VALIDATE` would stop the deploy carrying it. The live window's rows are all folded under the current
rules, so the folds never update a row the check refuses. **The sentinel:** `champion_aggregate_scopes.Position`
is the only lane column with a "no lane" value in its meaning; it stays non-nullable and the check pins `''` as
its single spelling (it had been written `''` and `' '`). Turning it into `NULL` would touch every reader of the
column for no gain the check does not already give. `match_participants` is left out: its `TeamPosition` is Riot's
raw value and its `elo_bracket` is the rank stamp #1367 owns — #1365.

**Rank snapshots are capped at one row per account per UTC day (DB-level unique index).**
Intra-day LP granularity has no consumer. Accepted: rank history, match detail and the "nearest snapshot" elo
resolvers are day-precision — #907.

**`(GameName, TagLine, PlatformId)` on `riot_accounts` is a plain, NON-unique index. PUUID is the only real identity.**
A Riot ID is mutable and recyclable, so a stale row and a freshly renamed row legitimately collide. The unique
constraint made one collision roll back the whole `AccountRefresh` batch, which then reselected and failed
forever — the process was dead from 2026-07-26 — #901 / PR #902.

**PUUID indexing is intentional — do not propose dropping it or migrating to `RiotAccountId`-only.**
Standing instruction from the project owner. Related chores (#123 LZ4 TOAST, #124 perk-selection PK) are
separate.

**`match_participants."ItemEvents"` / `"SkillEvents"` are TOAST-compressed with LZ4, not the cluster default PGLZ (2026-10-06).**
The two jsonb event payloads are the bulk of the table; LZ4 compresses JSON smaller and decompresses faster.
Per column, never cluster-wide `default_toast_compression`. Set in the model (`UseCompressionMethod("lz4")`) but
applied by raw SQL in the migration: Npgsql's generated `SET COMPRESSION` lacks its `;` and breaks the idempotent
script. `SET COMPRESSION` only affects new writes; the existing rows are rewritten by the `match_participants`
repack (#1946), never by a migration — #123.

**Pattern aggregates use a junction model (`champion_aggregate_patterns` + globally deduplicated `champion_dim_*`).**
This replaced both the original 23-column wide table (index maintenance on every column, a migration for every
new dimension) and the Sprint-5 per-scope dim tables, which had *lost cross-dimension correlation* — you could
not ask "when this player picks AD-crit Yasuo, what runes do they run?". Phase 6 restored it, exposed as
`GET /champions/{id}?buildId=` — `docs/phase-5-data-split-rfc.md`, `docs/phase-6-pattern-junction-rfc.md`.

## The patch is a column on `matches`, not a `LIKE` prefix over `GameVersion` (2026-09-02)

Every champion read narrows to one patch, and until #1368 every one of them did it the same way:
`EF.Functions.Like(m.GameVersion, '16.17.%')`. `PatchFilter`'s own comment said the quiet part out loud —
that predicate is **never index-assisted**. There is no index on `GameVersion`, and Postgres only turns a
`LIKE` prefix into a range scan for a *literal* pattern under a `text_pattern_ops` index, never for a
parameter. With `max_parallel_workers_per_gather = 0` (#589, and it stays off), each champion read was a
single-threaded scan of `matches` joined to `match_participants`. Measured cold on production on 2026-09-02:
roam 3.4–5.1 s, synergies ~2 s, the directory 2.1 s.

`matches."Patch"` is now a **stored generated column** holding the `major.minor` prefix, and the filter is a
plain equality on an indexed column. Two indexes, because there are two access shapes: `(Patch, QueueId)` for
the reads that filter one patch, and `(QueueId, Patch, PlatformId)` for the two writers that *enumerate*
patches — retention's live window and the pattern aggregation's live-key `DISTINCT`.

**Generated, not written by the ingestor.** The alternative was a plain column filled at insert time plus a
backfill, and it loses on the thing that matters: a second writer (a repair job, a manual `UPDATE`, a restored
dump) can put a row in `matches` whose `Patch` disagrees with its `GameVersion`, and the disagreement is
invisible — the row simply vanishes from a patch's numbers. `GENERATED ALWAYS AS (...) STORED` makes that
unrepresentable, and costs nothing at read time. Stored rather than virtual because Postgres cannot index a
virtual generated column, which is the entire point.

**The SQL expression is a transcription of `PatchVersion.TryParse(...).ToMajorMinor()`, deliberately.** Same
answer for the awkward inputs — empty segments dropped, segments trimmed, `16.04.5` → `16.4` because each
segment is re-rendered through `::int`, and **NULL** where the C# rule returns "not a patch". One divergence,
on purpose: segments are capped at nine digits, so a ten-digit major that `int.TryParse` would still accept
yields NULL here instead of an out-of-range cast that would fail the INSERT. The expression lives in
`MatchConfiguration.PatchComputedColumnSql`, and `MatchPatchColumnIntegrationTests` runs the two
implementations against each other on real Postgres — nothing else ties them together, and a column that
quietly disagrees with the C# rule just drops rows out of every champion read.

**Not a startup migration.** Adding a STORED column rewrites the table under `ACCESS EXCLUSIVE` and the two
index builds follow it; at ~274 k rows that is seconds, but it goes out of band through the
rollout's `migrate` job like every other migration (`docs/production-migrations.md`, #598). The
indexes are ordinary `CREATE INDEX`, not `CONCURRENTLY`: the rewrite already holds the strongest lock there
is, so concurrency would buy nothing and cost the ability to run inside the script's transaction.

## A final inventory is slots 0–5 plus the role-bound slot, never the trinket (2026-09-17)

**Every build derivation reads a participant's end-of-game inventory through `Data/BuildFacts/FinalInventory`:
the six inventory slots and Riot's `roleBoundItem`, stored as `match_participants."RoleBoundItemId"`.**
`item6` is the trinket slot and nothing else (ward, lens, Farsight, the odd Eye of the Herald). It used to be
handed to the resolvers as a seventh "final item" and kept out of builds only by an id filter on the
trinkets. Leaving it out of the input makes a trinket in a build impossible rather than merely filtered.

The role-bound slot exists since the role quests. It **always** holds a bot laner's boots, quest done or not
(8,127 of 8,378 bot-lane rows on preprod, 2026-09-17; the other roles keep theirs in slots 0–5), so an ADC
can end on six items *and* boots. The other roles get their quest reward there (not in the store, so no
build picks it up), and a support gets a Control Ward (a consumable, filtered the same way). Reading the slot
is what lets the boots fallback and the profile fold's item archetypes see those boots.

**The column is nullable: `NULL` means "never recorded", 0 means "empty".** Rows ingested before the column
existed lost a bot laner's boots entirely, since they are in neither slots 0–5 nor the trinket.
`MatchRoleBoundItemBackfillProcess` recovers them from the stored item timeline: the last pair bought, or the
last pair seen when none was bought (a rune's boots). On preprod's new rows this matched Riot's value for 99 %
of bot laners, and every miss was that rune's boots, which the fallback covers. Re-fetching from Riot was
rejected: it spends the match-v5 budget on ~1M rows to recover what the row already holds. The other roles'
legacy rows stay `NULL` and read as empty, because their quest reward appears nowhere else. The column was
dropped and re-added rather than altered, so no row was rewritten on a 35 GB table. The backfill step and the lane-position correction (#791) were retired once every retained match carried
the column and the ingest-time mapper applied the same lane rule: their runs had long reported no work, and the
retained patch window had aged the pre-fix rows out (2026-11-10, #2481).

**The match row and the scoreboard draw the inventory the way the game does** (`match/MatchItemGrid.vue`):
slots 0–5 as a 3×2 grid in slot order, then the trinket over the role-bound slot. #1607 pulled the boots out
of the grid into that column, thinking a seventh item came through the inventory slots. That left a gap in
nearly every grid and made the trinket read as one of the six items — `#1612`.

## The pace benchmark is a per-minute histogram folded from the timeline in memory, never a grid (2026-10-05)

**`pace_benchmark_stats` holds, per (patch, tier, position, minute, metric), a fixed-width histogram of a laner's
cumulative CS and gold earned — and nothing per participant.** The per-minute grid was removed on purpose (#772,
#1599), so the values are read off the match-v5 timeline while `TimelineIngestionService` holds it and only the bin
counts are written, in the same transaction, behind `matches.PaceBenchmarkAggregated`. That flag is flipped by a
conditional `UPDATE … WHERE NOT … RETURNING`, so two accounts ingesting one match cannot both count it; a match whose
timeline was ingested before the fold shipped is never folded — its minutes are gone. Histograms rather than sums,
because a mean cannot say where a player stands; the bins stay additive (`ON CONFLICT … + EXCLUDED`), and the
quartiles are read-time arithmetic (`Core/Lol/Pace/PaceHistogram.cs`, 5 CS and 200 gold a bin, interpolated inside
it). **The whole lobby is counted at the tracked account's tier at game time** (`EloBracketResolver`, the lower
median when several tracked accounts disagree); counting only tracked rows would benchmark mains, which the product
owner excludes. A lobby with no ranked tracked account, a remake or a minute the game did not reach adds nothing.
The read pools the newest three patches (pace barely moves between patches, and pooling fills the thin tiers) and
serves no quartile under 50 samples. The table joins `AggregateRetention` — #1912.

## The form benchmark is a whole-game histogram folded with the pace benchmark, from the same games (2026-10-20)

**`form_benchmark_stats` holds, per (patch, tier, position, metric), a fixed-width histogram of a laner's end-of-game
KDA, kill participation, CS/min, deaths and vision/min** — the figures of the dashboard's form tiles, each computed the
way the tiles compute it (`kdaRatio`'s deaths floored at one; kill participation over the team's kills). It is folded in
the pace benchmark's pass and under its claim (`matches.PaceBenchmarkAggregated`), at the same lobby tier, and the
low-tier `PaceSampling` folds the same game's lines beside its timeline — so both benchmarks describe one sample, and
Iron → Platinum come without a call more. A separate table rather than a `Minute = 0` row in `pace_benchmark_stats`:
the grain differs and a sentinel minute would be read by every pace query. Matches folded before it shipped are not
back-filled — the pace claim is already spent on them — so it fills from the deploy on; the read serves nothing under
the floor meanwhile. Same read rules as the pace benchmark: newest three patches, 50 samples per tier, bins in
`Core/Lol/Benchmarks/FormHistogram.cs` (0.1 KDA, 1 % KP, 0.1 CS/min, one death, 0.05 vision/min, clamped to a ceiling)
— #2076.

**One truncated-match table outlives match retention, on two bounded tiers (2026-11-02, #2358, #2368).** Both issues
keep part of a match past the full-match window; they share one table rather than two. When retention deletes a
match, its ten seats are written as truncated rows: the patch, rank band and game start, and per seat the champion,
position, summoner spells, rune page, starter, completed items in order with their minute, boots, skill order, account
key and K/D/A. All ten seats stay about four patches, which widens matchup and draft samples; after that only tracked
accounts' seats stay, up to eight patches, so a profile lists games older than match retention. No timelines, no
participant JSON (#680 still applies).
**A first version was written against an estimate that was wrong by a factor of four.** Summing a few column sizes gave
about 120 bytes a seat, and a season-long second tier looked cheap; the first preprod run measured over 500 bytes a seat
with its overhead and indexes, and the 16.x "season" runs a whole year, about 24 patches, which projected close to
production's disk headroom — the #680 failure mode. So the row dropped what no read uses (`Puuid`, `GameVersion`, the
truncation date) and the second tier became a patch count. **Truncation is off in production**
(`TruncatedRetainedPatchCount: 0`) until preprod has measured the slimmed row at a patch flip and the retention time it
adds, since a flip deletes a whole patch in one run; turning it on is its own decision.
**The matchup tool reads them for its build, not its lane or its list (2026-11-02).** A selected truncated game votes with
the facts kept at truncation and scores on the seats it kept (past the first tier a match only keeps its tracked seats, so
its draft reads as partly unknown). It has no timeline, so the lane read stays on the live games and prints its own
denominator, and no row, so the games drawer lists the live ones and says how many older ones also count. A player's own
games stay live ones: a truncated seat keeps no puuid.
**A profile's older games are a simplified row (2026-11-02).** The row shows what the seat kept: champion, lane, K/D/A,
spells, runes, items, result and the teams (partial past the first tier). No LP or performance grade: the grade is computed
from timeline snapshots retention deletes, and computing it at truncation would move API logic into the ingestor for a row
far down a history. It has no detail to open, and it stays out of the form tiles, where a missing CS would read as zero —
#2358.
