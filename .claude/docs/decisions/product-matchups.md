# Matchups and the draft tool

Part of the [decision log](../decisions.md). Format: **Decision** — why — `source`.

**Matchups are a pre-aggregated read table — explicitly revising the earlier live-self-join design.**
#90 chose a self-join "for simplicity, not volume". Prod measurement showed the aggregate is bounded by
dimensions rather than games: ~22.2k rows, a few MB, versus a self-join over ~35 GB running single-threaded.
Reads became ~13-row indexed selects — #606.

**The matchup opponent-search reads the aggregate, like the panel — this reverses #606's "the search stays live".**
#606 kept the `opponent=` path on a live self-join because "an aggregate built at floor 10" could not answer a
one-game lookup. The rows were never stored with a floor, only the read applied one, so the premise was wrong from
the start — and the split cost real correctness. The live join sees the retention window (2 patches of
`match_participants`) while the aggregate keeps every patch it ever folded, so on production the same matchup
answered **22 games / 27% on the leaderboard and 13 games / 15% in the search**. Worse, #976 had already moved the
search's *lane* counters onto the aggregate while leaving its games live, so rows came back reporting a gold gap
averaged over **more lanes than the games shown beside them** (Singed: 13 games, 16 lanes). Both halves now come
from the same rows, and the search keeps its floor-free contract by simply not applying the read's floors. The
player-scoped slice stays live — the aggregate has no account dimension — #1087.

**The matchups leaderboard floors on a *share* of the champion's games, and ranks on Wilson bounds, not the raw rate.**
An absolute floor cannot work across champions three orders of magnitude apart in volume: 10 games is the whole
matchup on a rarely played champion and 0.07% of the sample on a heavily played one. Measured on Viego JUNGLE, the
11 opponents under 30 games were **0.3% of 53 739 games and held 5/5 of "best" and 3/5 of "worst"** — the panel was
a small-sample detector, because on a field of 86 opponents the most extreme rate is essentially always the
thinnest sample. Two changes, both needed: `MinMatchupPlayRate` (0.5%) combined with `MinMatchupGames` by taking
the **larger**, which keeps 51 of 71 opponents (94.6% of games) on a popular champion and goes inert on a thin one;
and ranking best on the Wilson **lower** bound and worst on the **upper** one, which self-regulates by sample size
so no floor has to be tuned per champion. Three of the five previous "best" matchups had an interval containing the
50% baseline. The floors are the read side's, so moving them is a config change and never a re-fold — #1087.

**The lane win rate carries its own floor, because it is its own sample.**
`MinDecidedLaneGames` (10) is separate from every games floor above it: the production median decided/games ratio
is **0.58**, so a row clearing 40 games can rest its lane column on six decided lanes — and it was printing "100%
lane" off seven, the most confident-looking cell on the panel resting on its smallest sample. Below the floor the
rate is null (an em dash) while `decidedLaneGames` is still returned, so the caller can say *why* rather than
silently omitting it — #1087.

**The matchup folds count mains of the champion, not every account we know.**
`champion_matchup_stats` gated on `RiotAccountId != null` while the champion aggregates feeding the header, the
tier list, the trend and the builds gate on `main_champion_stats.IsMain`. On production that put **14 576 games
behind the matchups panel and 4 605 behind the header directly above it** — same champion, lane and patch, ×3.2 —
and the read-side comment asserted the two cohorts matched. The gate now lives in `Data/Aggregation/ChampionCohort.cs`
(named `MatchupCohort` until #1365 generalised it to all four folds) so the folds that write those rows cannot
drift apart from each other or from the pattern reader. **Champion
side only**: the opponent stays whoever held that lane, since narrowing both sides would measure mains-versus-mains,
a different and far thinner question. Because both folds are additive and flag-gated, tightening the gate corrects
nothing already written — the migration wipes the table and re-folds the retained window, which loses the matchups
of patches whose raw matches are already gone (accepted: the panel became per-patch in the same change, so those
patches were no longer readable anyway) — #1087.

**Every champion-page fold takes its cohort from one place, and a remake is not a game.**
#1087 fixed the matchup folds and stopped there, so two panels on the same page kept counting a different
population from the header above them: `ChampionSynergyAggregationProcess` and
`ChampionPowerspikeAggregationProcess` still gated on `RiotAccountId != null` — any tracked account, main or
not — while the header, the tier list, the builds and the matchups gated on `IsMain`. The gate is now
`Data/Aggregation/ChampionCohort.cs` (the generalised `MatchupCohort`), composed by all four folds: **tracked
account + `main_champion_stats.IsMain` + canonical `TeamPosition` + not a remake**. A unit test greps the
fold sources (three since power spikes were removed, #1599) for `RiotAccountId`, `IsMain`, a private copy of the canonical positions and `GameDurationSeconds`,
because the failure mode is not a wrong answer, it is a plausible line added to one fold that nobody re-compares
against the header. Three things this pins.
**The partner side stays everyone.** Only the queried/`SELF` side of a synergy pairing is a main; the ally is
whoever shared the game, because the expected value the metric subtracts is built from a partner near the
population mean (#922). Narrowing it would bias every synergy on the site rather than tighten it.
**Remakes are a duration floor, in one place.** Riot's `gameEndedInEarlySurrender` is not stored on
`match_participants` (checked, not assumed), so `ChampionCohort.MinimumGameDurationSeconds` (300) is the rule —
4 762 stored matches, 1.7% of production. The header keeps its own stricter 15-minute floor, which is not a
second opinion about remakes but a timeline-completeness rule (no build, no skill path); a test pins the
ordering of the two.
**The re-fold recovers the live window only.** The migration deletes the synergy, powerspike **and matchup**
rows of the patches that still have matches and re-arms all four per-match flags — the matchup table is in there
for the remake clause alone, since #1087 already gave it the right population and an additive fold cannot correct
what it has already added — deliberately *not* a
`TRUNCATE` like #1087's, because these two aggregates hold frozen patches whose source matches retention has
already deleted (#466) and which no re-fold could rebuild. So there is a seam, on purpose: frozen patches keep
synergy and powerspike numbers counting any tracked account, live ones count mains. Two further costs, accepted:
a live match whose dense timeline grid was already pruned to {5,10,15,20,30} (#772) re-folds its curve points but
no event spike, so the spikes panel goes thin on the live patches and refills forward (the same coverage bargain
#957 took); and `powerspike_sigma_stats` is emptied with them, since it carries no patch dimension and a re-fold
would otherwise add a match's spread to a total that already holds it — σ becomes the spread over the retained
window instead of a double-counted lifetime average — #1365.

**The live champion reads compose that same cohort, and the ones that pick another population still take its
matches.** The panels computed live from `match_participants` each restated "who counts" in their own words:
item timings and scaling said `RiotAccountId IS NOT NULL` (any tracked account), the trio synergies the same
under a duo aggregate folded over mains, and the mains comparison pool `IsMain AND IsActive` — and all of them
counted remakes. They now compose `ChampionCohort.Members(db, queue, patch)`, an `IQueryable` built from the
same private predicate the folds' `LoadAsync` runs, so the live panels and the folded ones count one population
(the comparison pool loses `IsActive`, as the header never tested it). Three reads keep a different champion side
on purpose — one player's own matchups, the composition recommender and the matchup-scoped builds over the full
pool, because a build is valid whoever piloted it (#563, #923) — and those take their matches from
`ChampionCohort.Games(db, queue, patch)`, so a remake still never counts. A unit test greps the read sources for
`RiotAccountId != null`, `IsMain`, a private lane list and a bare `db.Matches`, like the fold guard. Item timings
keep their `jsonb` unnest in raw SQL, composed as a subquery under the cohort's LINQ rather than restating it.
The composition recommender's preference for main-piloted games (`IsMain AND IsActive` on the puuid) is a
ranking signal, not a population, and stays as it was — #1365.

**The matchups panel follows the page's patch filter on the global route, and deliberately does not on the player one.**
It forwarded position and elo but never patch, and its aggregate outlives the matches it was folded from, so the
panel spanned **16.12→16.15 (53 739 games) under a header reading 4 603** — two contradicting numbers a few
centimetres apart. The player-scoped slice stays cross-patch on purpose, for the opposite reason the global one
needed scoping: one player meets the same lane opponent a handful of times *in total*, so a patch filter would cut
an already thin history to a game or two per opponent — #1087.

**One player's matchups carry no games floor, and the player champion page can read every position at once.**
The per-player floor (`MinPlayerMatchupGames`, 3) left a typical truemain's card with one line: a player with ~20
games on a champion meets ~15 distinct opponents, almost all of them once or twice, and the global page's reason
for a floor — variance outranking real matchups in a population read — does not hold for a reader looking up their
own history against a pick, where each row already shows its game count. The setting is gone; the global
leaderboard keeps both of its floors. The same page's position picker offers "All positions" — an explicit
`?position=ALL`, distinct from no position, which still resolves to the dominant one — on the build, performance
and matchups routes of `/truemains/{nameTag}/champions/{id}` only: the build folds every position's scopes at the
resolved patch, and the matchups pair each game with the role opponent of the position the player held in it,
one line per opponent champion. The global champion page stays one position at a time (its spread and the
server-rendered best/worst are per-lane by construction) — 2026-10-20, #2158.

**The champion page shows its matchups as a spread on the lane win rate at 15 min, and the sidebar list is gone.**
The best/worst panel in the sidebar ranked opponents by *game* win rate in a column too narrow for more than ten
rows. The question a reader brings to a matchup is "do I win the lane", and a game is decided by nine other players;
the lane win rate (#919) is the measurement that answers it, so the spread places every opponent on that axis alone.
Centred on 50%, not on the champion's own average: "ahead at 15 against this pick" has an absolute answer, and an
average would move the centre line every time the opponent pool shifts. Opponents with no lane rate (under
`MinDecidedLaneGames`) are left off rather than drawn on the centre line, which would read as "dead even". The
role picker is the panel's own and selects the lane on both sides, as the aggregate is keyed. The player-scoped
champion page kept the list at first (its live route had no lane data) — 2026-10-18, #2094.
**The player champion page shows the same spread, on the player's own lanes.** The list sat in the sidebar under
the performance card, the one place on the site where matchups still read as best/worst rows. The player route now
judges each of the player's games at 15 minutes from their own timeline snapshots, with the fold's rule
(`LaneOutcomeRules`, 300 gold) — never the population-wide aggregate, which is not one player's lane — and with no
decided-lane floor, as it has no games floor: one decided lane places an icon, and the tooltip states how many
lanes the rate rests on. The spread sits in the main column between the build and the games, cross-patch like the
list was, and its role picker offers All positions there — product call, 2026-10-22.
The strip carries no caption, band labels, ring colours, counts or hardest/easiest summary: the icons' positions
say it, and each icon's tooltip reads only the opponent and its lane win rate. The card is titled "Matchups" — product call after seeing it live, 2026-10-20, #2159. **Confirmed 2026-12-14
(#2726, #2721):** no band captions or "Loses lane / Wins lane" labels were added; #2159 stands.
**The spread follows the page's lane only, says "WR", and washes red to blue.** The panel's own role picker is
gone: the opponent is always whoever held the role the reader is looking at, and a lane picked inside the panel
apart from the page's contradicted the build beside it. The tooltip reads only `54% WR` (plus `(N games)` on the
player page) — the icon already names the opponent, and "lanes won" read wrong on a jungler, whose 15-minute lead
is the same measure but not a lane; the accessible name keeps the opponent's name. The strip's wash takes the match
rows' result colours (`result-tone.ts`: red on the losing left, blue on the winning right) rather than the
rose-gold `data-*` axis — product call, 2026-10-22. Confirmed on 2026-12-14 (#2721): the wash stays and is written
into `DESIGN.md` as the "result colours" exception (`decisions/design-system.md`).

**The spread says "Lane WR … (at 15 minutes)", and a touch reader can read it (2026-11-01).** Revises the "WR" half of the entry
above: everywhere else on the site "WR" is the game win rate, and the SSR build summary ranks best and worst
matchups by game win rate, so one page answered "what counters this champion" with two metrics under one label.
The tooltip and the accessible name now read `Lane WR 43% (at 15 minutes)` — the minute spelled out, not an
`@15` shorthand; the terse tooltip stays. Tooltips are hover-only,
so on touch the first tap on an icon selects it (outlined) and one line under the strip reads its rate alone (no
name, no link: the outlined icon already names the opponent); a second tap follows the icon's link. The strip catches the tap in its capture phase,
because the icon's link would otherwise navigate first. The optional hardest/easiest list was left out: the
strip still carries no counts or extremes — #2354.
**Confirmed 2026-12-14 (#2725, after #2721's phone audit):** the tap line stays without the opponent's name; the
audit's `Xerath: Lane WR 43% (at 15 minutes)` reading was declined, and the accessible name keeps carrying it.

**Lane win rate stores three counters and divides by the *decided* lanes, not by games played.**
A gold *threshold* at 15 min (`LaneOutcomeRules.GoldLeadThreshold`, 300) is what defines a won lane, and
a threshold necessarily creates a third outcome: lanes inside the band were neither won nor lost. Folding those
into losses would print "lane lost" where nothing was decided, so wins and losses are stored separately and the
rate divides by their sum. `LaneGames` is separate from the matchup's `Games` for a different reason: a match
with no ingested timeline, or one that ended before 15 minutes, is a game but not a judgeable lane — dividing
by `Games` would understate every lane win rate by the share of those. The threshold is a product judgement,
and changing it re-defines every stored counter and frozen patches can never be recomputed (#466), so old rows
keep the threshold in force when they were folded (each fold run records it in its summary). It is one constant
read by the fold and by the API's live passes, not an option per host: two options sharing a default let one
deployment override split the champion page from the matchup tool (2026-11-10, revises the configurable
threshold) — #2481.
⚠️ #919's own premise was stale: it assumed the per-matchup 15-min leads were already aggregated from #606/#595,
but #889 dropped that aggregate with the "Lead vs role opponent" chart. What survives is the raw timeline
snapshot at the canonical marks, which is why the fold flag could ship `false` and pick up the whole retained
window instead of starting at deploy like #920's bans — #919.

**A match's game counters and its lane counters are folded in one pass, off one flag.** They were two
processes — the matchup fold, then the lane fold a moment later — and that is representable only while nothing
the row key depends on can change in between. `elo_bracket` can: it is part of the key and is stamped
asynchronously by `MatchParticipantEloBracketEnrichment` once an account's first rank snapshot lands, and since
#1362 the fetch lane ingests matches while the aggregate lane is mid-run. So a match could be counted as a game
under one band and as a lane under another, splitting one match across two rows. Preprod showed the shape
exactly: 10 rows with `LaneGames = Games + 1`, every one of them in the unstamped `''` band, against 45 775 rows
where `Games >= LaneGames` held. The reader impact was small — the `''` band is only reachable through the
default "all ranks" view — but the two counters on a row are meant to describe one cohort, and there they
described two. One fold, one `MatchupLeadAggregated`, one read of the participants makes the split
unrepresentable rather than rare; the flag the lane fold used is dropped, and the live patches were re-folded
(#466 keeps the frozen ones as they were measured). The gold threshold keeps its own config section, because it
is a product judgement shared with the API's live pass, not a pacing knob — #1445.

**A matchup-scoped build page is folded live, not aggregated** (#923). `champion_matchup_stats` carries the
opponent dimension but only games/wins; the pattern aggregates carry the build data but are grained on
(account, champion, patch, platform, queue, position, elo) with no opponent — so a matchup build has no
aggregate to read, and adding an opponent dimension would multiply the scope rows by the roster. Measured on
production before deciding (patch 16.13, per champion x opponent x position, all elos): 49 411 pairs, median
**4 games**, p75 18, p90 79, p99 355, max 1 562, with only 24% of pairs reaching 20 games. Two consequences:
the live fold is cheap (a few hundred rows, capped at 2 000 for the tail), and **the binding constraint is the
sample, not the latency** — which is the opposite of what the issue assumed. Decided 2026-07-30: show the
matchup whatever its volume, with the game count on every variation, rather than hiding thin sections or
silently widening the window. The reader is told how thin the answer is instead of being given a fabricated one.

↳ **`/matchup` was the one place that didn't follow this, and now does** (#1075). The draft tool carried its own
`MATCHUP_SAMPLE_FLOOR = 8`: below it the matchup build was replaced by the champion's standard build behind a
warning banner, with the real build one "Show it anyway" click away. Against the measurement above — median
**4 games** per pair — that floor was withholding the matchup build for **more than half of every pair a reader
can select**, which is exactly the "hiding thin sections" this decision rejected. The build now always renders
and is qualified in place by `RecommendationPanel`'s existing low-sample icon, whose own floor (20 games) sits
well above anything the removed one caught. Only the genuinely empty case survives — no recorded game at all,
where there is no matchup build to show — and even that is now an icon-and-tooltip on the standard build's card
rather than a banner. **Caveats belong in a tooltip on the answer, not in a block above it**: a banner pushes
the thing the reader came for down the page and gets dismissed as chrome either way.

↳ **A figure about the matchup does not live inside the card about the sample** (#1098). #976 folded the lane
verdict into `RecommendationPanel`'s strip, on the reasoning that a win rate and a gold gap are one sentence
read at two points in the game. True of the reading, wrong about the lifetime: that card is a live query over
the retention window, and on the fallback path above it does not render at all — so a matchup with nothing
left in `match_participants` lost **every number on the page** at the exact moment the build under it was the
champion's global one rather than the matchup's. The matchup's record (games, win rate, matchup rate, lane
figures) now has its own strip on the page, mounted on champion / role / opponent alone; the card keeps only
what describes its own sample. `champion_matchup_stats` outlives the matches it was folded from, which is why
the strip still answers where the live query cannot. The general rule: **two populations, two strips** — a
figure belongs to the component whose mount condition matches the data's, not to the one it reads well beside.
Same PR, same reasoning applied to the fallback build: it renders the standard build's core and tree only, not
the champion page's variations and rune list, which are the champion's answer to a question this page isn't
asking and are read as the matchup's simply by sitting here.

↳ **A column caption belongs to every rendering of the rows, and outranks a tooltip** (#1494). The champion
page's matchups panel printed its `Lane` / `Game` captions above the best and worst sections only, so filtering
on one opponent — the panel's own search — left a single row of three unlabelled figures. The captions are a
component now and head the filtered row too. The row's two tooltips went with the fix: they spelled the exact
figures back ("11 game(s) · 1.8% of this champion's matchups") over a value already on screen, which is never
what the reader is missing — they need to know *what* the number is, which is what the caption says, statically,
without a hover no touch device has. The one figure those tooltips carried that isn't on the row, the average
gold gap at 15 min, is on `/matchup`'s record strip, one click away down the link every row already carries.

**The draft tool is the "Matchup" page (`/matchup`), and its opponent is the *role* opponent.**
"Lane opponent" is meaningless for a jungler, and the page is not a build editor — it answers "what do I build
into this opponent". The wording is now `role opponent` everywhere in that feature, down to
`CompositionSearchOptions.RoleOpponentWeight`. `/builder` stays alive as a query-preserving redirect (the three
matchup inputs are deep-linked, so shared links exist) and is excluded from the sitemap. The *laning-phase*
vocabulary elsewhere — performance score, power spikes, champion matchups — genuinely means the lane and was
left alone — #939.

**The recommendation shows no situational-items row.**
#921 rendered the API's `situationalItems` (off-core items with pick/win rates) under the build panel. It
restated what the build tree above it already shows, minus the ordering, so #939 removed the whole chain —
component, read-model field, backend aggregation and the `SituationalItemCount` option. Reviving it means
reviving the aggregator, not just the component — #939.

**The matchup tool judges the lane over its own sampled games — this finishes #1111's merge.**
#1111 put the recommendation's figures and the matchup's lane figures on one line but left the lane half reading
`champion_matchup_stats`. Two populations behind one strip, and they disagree in a way readers spot immediately:
the aggregate's champion side is **mains-only** since #1087 while a composition sample takes any pilot, so a
matchup showing **"8 games used · 0 by mains"** sat beside a lane win rate of **"—"**. Reported from production
as "pourquoi il n'y a pas de lane winrate ? pourtant tous les matchs qu'on a récupéré ont le bon matchup" — and
that is exactly right: those games *are* games of the matchup, they were simply not the games being measured.
The backend now judges the lane over the selection itself, so every cell counts the same games and the strip
makes one request instead of two.
↳ **Not the scan #606 retired.** The selection already holds its games' `(MatchId, ParticipantId)` keys — at most
`CompositionSearch:TopK` (100) of them — so this reads two snapshot rows per game by key. #606 retired a
self-join over every retained match, which is a different thing.
↳ **The trade accepted:** the lane now rests on tens of games instead of the aggregate's hundreds, so it is
noisier. It is also *the right games*, the cell always prints its own denominator ("of 5 decided"), and
`MinDecidedLaneGames` is deliberately **not** applied here — that floor belongs to the champion page's
leaderboard, where a reader is comparing matchups; here they are looking at one draft, and blanking the figure
would fail exactly the thin drafts the tool exists to answer.
↳ **"The lane was won" is now defined once**, in `Core/Lol/Lane/LaneOutcomeRules.cs`, shared by the ingestor's
fold and this live pass. The threshold stays a separate option per consumer — changing the ingestor's re-defines
every *stored* counter and cannot be applied retroactively (#919), while this one recomputes per request — but
both default to the same constant, and a deployment overriding one must override both — #1117.

**`/matchup` carries one line of numbers, not two — and it stores the XP gap beside the gold one.**
The page had grown a "This matchup" strip (games / win rate / matchup rate / lane WR / gold @15) above a
recommendation card that opened with its own (games used / draft match / win rate): **two `games` figures and two
`win rate` figures centimetres apart**, measuring different populations, with nothing on screen saying so. Merged
into four cells — games used, draft match, win rate, lane win rate — on the reasoning that every game in the
sample *is* a game of this matchup. **The win rate kept is the sample's**, decided by the product owner; the
matchup-wide record (its own game count, win rate and matchup rate) is gone from the page rather than shown
twice, and each surviving cell states its own denominator because the two populations are still different sizes.
↳ The strip stays mounted **outside** `RecommendationPanel`, which is #1098's reason and still holds: that card
does not render on the standard-build fallback, and the figures used to vanish exactly where the reader most
needs them. The provenance-drawer *button* moved into the strip while the drawer itself stayed in the card, which
already fetches the item / rune / spell maps it needs — the page owns the open flag between them.
↳ **Since #2241 the lane cell sits in the draft board's lane duel**, between the two teams, as the desktop app's
champion select draws it; the strip keeps the sample's three cells. Still one sample and no figure twice: the lane
read is over the same games, and it is shown once.
↳ **XP @15 is stored, not derived** (`LaneXpDiffSum` over its own `LaneXpDiffGames`, mirroring #976's gold pair).
Gold is who bought more, XP is who is bigger, and they routinely disagree: a lane won on kills and lost on waves
shows a gold lead over an XP deficit, which the next all-in reverses. Only gold is banded — 300 XP is a third of
a level, not "a very good lane" — so the verdict badge stays gold's alone and the two gaps share an uncoloured
line, since one tone cannot speak for two numbers pointing opposite ways.
↳ **The migration re-folds rather than backfilling**, because an additive flag-gated fold cannot correct itself.
It was nearly free to do here: #1087's own wipe had not yet reached production, so the two migrations apply back
to back and prod re-folds its window **once**, with gold and XP together. Preprod, which had already consumed
#1087, paid a second re-fold of its single retained patch — #1111.

**The role opponent is a database filter, and a pinned matchup is used whole.**
Measured from outside on production, a cold `composition-build` answered in 1–43 s, and cold is the
common case: the cache is keyed on the exact draft, so every slot edit is a fresh entry and the page
refires 400 ms later. The draft slots were not the cost — opponent-only and full-draft timed the same,
because the composition only scores rows already loaded. The cost was that the role opponent, although
a *hard* requirement since #563's revision, was applied in memory: the request loaded the champion's
whole retained history, sorted it to keep the 5 000 most recent, and then threw away everything that
was not this matchup. The filter now runs in SQL, in `Data.Queries.MatchupParticipantQuery` — shared
with the matchup-scoped champion page (#923) so "facing X" cannot mean two things.
↳ **The pool cap stopped being the selection rule and became a guardrail.** A pinned matchup holds 4
games at the median and 1 562 at the measured maximum, so there is nothing to truncate: the selection
keeps *every* game of the matchup the retained window holds, and `CandidatePoolCap` (5 000) is there
only so an unexpectedly huge pair cannot turn a page view into an unbounded fold. `TopK` (100) still
applies when no opponent is pinned, where the pool is the champion's recent games and past the first
hundred similarity decides nothing.
↳ **Recency ordering *is* patch ordering**, so asking for "every game of the two retained patches"
needed no new sort: patches are chronological and retention keeps two
(`MatchDataRetention:RetainedPatchCount`), so the table already holds exactly that window.
↳ **`candidatePoolSize` changed meaning** for a pinned draft — it counts the games of the matchup, not
the champion's games scanned to find them. The confidence block reads as a smaller, truer number.
↳ **Votes are weighted by patch and by pilot, multiplicatively** (`CompositionVoteWeight`): current
patch ×3, older retained patch ×2, crossed with main ×4 / non-main ×1, on top of the existing
similarity and win weights. Multiplied rather than tiered so no factor silences another — a main's
game on the previous patch still outvotes a stranger's on the current one — and never zero, because
down-weighting a game is not the same as dropping it. Chosen by the product owner — #1659.
↳ **The core path is voted one slot at a time, not as a whole prefix** (`WalkCorePath`). Voting on
the three-item prefix made each prefix its own candidate: on a 15-game sample every one was unique,
the tie went to the first game of the selection, and a win that ended on one legendary made the path
`[6610]` over 1 game, with an empty tree under it (Aatrox vs Yone, preprod). Now the first item is
voted over every game, each next one over the games that followed the path so far; a step past the
first needs the champion page's gates (2 games, 20% of the games that reached it), unless the path is
already down to one game, which it keeps following — #2247.

**A refetch on `/matchup` shows skeletons, not the previous answer dimmed.**
The page has no submit: every draft edit refires 400 ms later, and until #1659 the panel and the
four-cell stats strip kept the previous recommendation at 60% opacity while the next one loaded.
That reads as loading only when loading is brief. Measured on preprod after #1659, a cold
recommendation still runs 11–25 s, and across that span a dimmed panel reads as a page that dimmed
itself — while its numbers stay legible enough to be taken for the answer to the draft now on screen,
which is the one thing the strip must never do (#1117 exists because two populations sat centimetres
apart). Both surfaces now render the skeletons they already had for the first fetch. The flicker this
reintroduces on a fast refetch is the accepted cost: it is honest about which numbers are current.
Decided by the product owner.

**The draft assistant's lane guess is an assignment solved by exact enumeration, not per-champion
arg-maxes and not Hungarian.** Independent arg-maxes put two champions mid and nobody jungle, and then
hand the wrong opponent to whoever asks. Five lanes give at most 120 placements, so enumerating them is
exact, free, and obviously correct on inspection, where a hand-written Hungarian's bugs are silent. The
user's pins are hard constraints the rest re-solves around (one correction fixes several slots); a pin
on a champion no longer in the draft is ignored on its own, not taken as a contradiction; equally-good
placements break towards the one already on screen, because a panel that reshuffles under a timer is
worse than one slightly wrong. `LaneAssignmentSolver` — #1674, #1706.

**Lane priors read the ally synergy baselines, not the scope table, and decay over four patches rather
than switching.** Scopes only cover champions our population mains, so a champion nobody mains would
have no lane distribution at all — precisely the rare picks a guess is most needed for. A fresh patch is
empty for hours while the fold drains, and a current-patch-only reading would be blind on the one day
lanes move. `Games` keeps counting every patch as the evidence behind a prior; a champion seen only
outside the window reads as unseen (uniform), never as impossible on every lane. `LanePriorQueryService`
— #1674, #1706.

↳ **Pooled across elo bands, unlike the rest of the draft response (2026-10-05).** The matchup, blind, strength,
synergy and enemy-team readings honour `eloBracket`; the prior does not, and its cache key carries no bracket. A
champion's lane barely moves with rank, and splitting the baselines by band would blind the prior on exactly the
rare picks it exists for — coverage matters more than scope here. Decided by the product owner; pinned by
`DraftRecommendationQueryServiceTests` — #1707.

**Draft candidates are ranked by measured deltas kept separate, never a fabricated win probability.**
The reference apps show a probability out of a black box; we have no trained composition model, and inventing one
breaks the rule that every number on the site comes from a measurement. Every component is a win-rate difference
with the games behind it, scoped to the requested bracket, and kept separate so the client can say which one carries
a pick. A candidate under the games floor is flagged `thinSample` and still returned — hiding a pick the player owns
would hide the decision, not inform it. `DraftRecommendationQueryService` — #1675, #1706.

↳ **Reworked in #1906, because the order read as random.** The flat `matchup + synergy` sum gave the most common
moment — picking before the lane opponent — no signal at all (the pool's own order), let a synergy summed over four
allies outweigh the lane, and bet the matchup on the solver's top placement even at a coin-flip confidence. Now:
- **lane** — each placed enemy's matchup weighted by the probability the solver gives it of being our opponent,
  summed over every placement it weighs (`LaneAssignmentSolver.LaneOccupancy`), not the top guess alone;
- **blind safety** — for the share of the lane still unknown, the matchup deltas into the opponents still
  available (not banned, not picked, not hovered by an ally), weighted by their games on the lane (ALLY synergy
  baselines, which cover every champion), plus a lower tail: how many of the 8 most-played it is clearly behind
  into (shrunk delta ≤ −2 pts). This replaces "before the enemy picks: pool order";
- **synergy** — the **mean** over the allies on the board, locked at weight 1 and hovered at 0.5 (flagged
  tentative), an unmeasured pairing counting as no effect: four allies weigh what one does;
- **ranking** — `Lane × [P(occupied) × lane + (1 − P) × blind] + Strength × strength + Synergy × synergy`, each
  delta shrunk towards zero by its games (`delta × n / (n + k)`) instead of the binary 30-game floor as the
  ordering device; *strength* is the champion's own win rate at the lane minus the lane's average (the matchup and
  blind terms are deltas against that rate, so without it a champion that wins everywhere scores like one that
  loses everywhere). The values come from `backend/Tools/DraftEvaluation` (AUC of the score against the result,
  training on earlier patches, testing on a later one), never from taste. First preprod run (test 16.19, training
  16.18, 39,659 main picks): lane known, old 0.5071 against new 0.5096–0.5110, rising with k up to the grid's edge
  (400), synergy weight 0 to 0.25 indistinguishable at k = 400 and worse beyond; blind, the delta-only blind
  safety (0.5031 at best) stayed under the plain lane win rate (0.5046) — which is what the strength term adds.
  Second run, same data, wider grid with the strength term: lane known peaks at 0.5123 (k = 400 or 800, strength
  0.5, synergy 0–0.25), strength 1 and k ≥ 1600 both lose; blind with strength 0.5 reaches 0.5058 (k 400–1600),
  above the lane win rate's 0.5046. **Settled: k = 400, strength 0.5, synergy 0.25** (0.5122, within 0.0001 of
  the best, keeping the ally term the reasons need). Every gap here is small — a few thousandths of AUC on
  ~40k picks — so these are the best measured values, not a large effect, and the next back-test may move them.
  The total is a ranking key, never displayed, and there are **no letter grades** (product owner, 2026-10-05: a
  grade binned from these deltas would still be a derived number);
- **reasons** — the 2–3 parts of the score that move it most, either way, as text-free data the client words
  (`laneMatchup`, `blindSafety`, `synergy`, plus the lane phase at 15 minutes as a reason that is never a score
  term). The enemy team beyond our lane (#1713) and the team composition (below) are measured and returned, weight 0
  until a back-test sets them.
`DraftCandidateScorer`, `Core/Lol/Draft/DraftScoring.cs` — #1906.

**The team composition is measured on the item-context fold's counters, and stated before it is scored
(2026-10-21).** The issue asked for "the candidate's win rate when its allies' magic share (and frontline count) falls
in the band the current draft is in, minus its overall rate" on a new champion-level aggregate. None was needed:
`champion_item_context_totals` already counts games and wins per champion, lane, `AllyMagicDamage` /
`AllyFrontline` band and unconditioned (`Overall`), on the root branch of the build slot — every game that completed
a first item. Both rates come from that one cohort, so what it leaves out cancels in the difference; it has no elo
dimension, so the term pools every rank. The board is placed by the fold's own `DraftAxisEvaluator`, profile snapshot
and thresholds; an ally not picked yet counts as an unprofiled member, so the axes appear with three allies on the
board. The term is the mean over the placed axes, shrunk like the others, and **weighs 0** like the enemy team: the
back-test (`Tools/DraftEvaluation`, now exporting the totals and the profiles) sets it on preprod data. First run
(training 16.20, test 16.21, 7,549 main picks, every one placed): lane known 0.5200 at weight 0, rising with the
weight to 0.5255 at 1 — inside the AUC's noise at that size (≈ 0.006), so it stays 0 until a mature patch or prod
volume confirms it; the same run had the enemy team falling with its weight (0.5200 → 0.5134 at 1). Meanwhile the
axis that moves the pick most is a `teamFit` reason (≥ 30 games, ≥ 0.1 pt once shrunk) — a measured figure with its
games, like the lane phase. Facts that are not score terms (lane phase, team composition) are stated after the
up-to-three score terms rather than only when one of the three slots is free: with a full card they would never show.
`DraftTeamFitReader` — #1906, #1905, #1907.

**The enemy team is measured on its own opposing-pair aggregate, folded in the synergy pass, and enters the score
only once a back-test sets its weight (pass merged 2026-12-14).** `champion_opponent_stats` pairs a tracked seat
with each enemy, and the draft term is observed minus expected — the synergy formula (`SynergyMath`) with the
enemy's rate as faced by tracked players in place of an ally's — so a champion everybody loses to is not held
against any one pick. The lane opponent stays the matchup table's; every other enemy counts whatever lane the guess
gives it, weighted by the chance it is *not* our lane opponent. The term ships with weight 0, and the back-test
(`Tools/DraftEvaluation`, reading `champion_opponent_*`) sets it.
↳ **Reversed: one pass, not its own process.** It shipped as a separate process behind its own
`Match.OpponentAggregated` because the synergy flag was already set on every retained match, and only a new gate
could drain the retained history without double-counting synergies. That backfill is long done, and the two folds
read exactly the same input — the batch's canonical seats and its cohort — so two steps re-loaded and re-walked it.
`ChampionPairAggregationProcess` now loads a batch once and folds both sides from it, writing the four tables and
setting both flags in one transaction. Equality is pinned by `ChampionPairAggregationEqualityIntegrationTests`:
the rows the two separate folds stored on one corpus, at any batching. The second flag stays until every match
has both set; then #2840 drops it. Until then a match is folded only on the side whose flag is still false.
`ChampionPairAggregationProcess`, `DraftEnemyReader` — #1713, #1906, #2834.

**Draft ban suggestions protect something.** `POST /champions/draft/bans`, its own endpoint because bans are asked
on the ban turn and picks on the pick turn. With a declared pick (the player's planning-phase hover) the threat of
enemy E is how far the pick is behind into E, shrunk, times E's share of the lane's games — a champion it loses to
that nobody plays is not worth a ban; without one, the same over the pool's top 10 by mastery. Never suggested: a
champion banned, picked, or locked or hovered by an ally (banning a teammate's intended pick is worse than no
suggestion), nor the protected champions. With nothing to protect, or no measured threat, the lane's most banned
champions (≥ 25% of their games on the lane), labelled with their ban rate — not presented as a threat. The enemy
team beyond the lane waits for #1713's opposing-pair aggregate. `DraftBanQueryService` — #1906.

**Draft reads use the current patch, with the previous one as a per-champion fallback.** The app sent no patch, so
every draft figure averaged every stored patch — several balance states at once. Without a requested patch the
draft reads the two newest patches of the synergy baselines — the app still sends none on purpose: on patch day the
client is on a patch the tables have barely seen, and the server knows which patch holds data (the bracket is sent:
the player's tier and above, `decisions/desktop.md`). A champion's matchup record comes from the current
patch when it has 200 games at the lane there, from both summed otherwise (lane shares: 2,000 games), and a pairing
the current patch lacks is looked up on the previous one. Per champion, not per draft: on patch day the popular
picks are measured hours before a niche one. `DraftPatchScopeResolver`, `DraftLaneReader` — #1906, #1467.

**`/matchup` draws its draft as the desktop app's champion select, not as a form.**
Each team's five picks are tall loading-art cards over their lanes, the lane duel between them; the played role
decides which two cards are the matchup (yours ringed, the role opponent's ringed faintly), and every slot — the
matchup's two and the eight context slots alike — is picked the same way, a click on its card opening one shared
champion search. It replaces the portrait stage over a card of eight `ChampionPicker` selects (#921, #1063–#1071):
the stage was right that the portrait should be the control, but sixteen selects under it read as a form, and the
site and the app drew the same draft two different ways. The cards stay wordless (#1067, #1071); the roles strip
moved into the duel, where the lane it names is the one being read. Before a role is picked, a card's click takes
its lane as the role first — the one thing the board needs to know whose card is whose — #2241.
↳ **The centre's role alone says whose cards are the matchup (2026-12-04).** A card's click used to take its lane
as the role when none was picked, the centre repeated the two matchup portraits as `? vs ?`, each card carried a
blue/red hairline and a hover `+`, and the focus ring a picked card kept once the search closed was the player's own
ring — so any filled card read as *your* champion. The operator asked for the ten cards alone: the centre holds the
role picker and the lane read, the ten picks are lane-keyed slots whose matchup pair is re-read when the role
changes (nothing cleared), the cards are plain apart from the matchup pair's ring and *You* / *Opponent* tag, and
focus is a neutral outline.
↳ **No draft card carries a side line, in either app (2026-12-26).** Sharing `DraftCard` had brought the hairline
back on the board; the operator asked again for it gone, so the card has no `team` prop at all: the side is said by
the column's place and heading. The hover brightens a layer inside the card, never the ringed button itself: WebKit
clips the ring of a filtered element, and the card read as shrinking under the pointer in the desktop app — #2944.

**A matchup slice states its games where the build is read, and a thin one carries the warning dot (2026-11-02).**
Picking an opponent re-slices every build section with no pick-rate floor (2026-07-30: the honest answer to a thin
slice is its game count), and the median champion-vs-opponent pair holds a handful of games on a patch — yet the
count only rode a hover tooltip, and the API reports `minSampleMet: true` for every matchup slice. A line above the
build tabs now carries the count ("Build against Zed · 64 games"); under 20 games, the draft panel's floor shared as
`LOW_SAMPLE_GAMES`, the `WarningDot` sits beside the opponent's name, its tooltip stating the fact ("Only 5 games
against Zed"). The first version wrote the warning on the page with a button back to the standard build, which broke
the qualifier rule (design-system, 2026-10-13); the operator removed both: a thin sample is never written out, and
the filter bar already clears the opponent. Widening a thin slice across the retained patches was the alternative
and was left out: it would change what the slice means — #2355.

**The matchup tool answers first from the cached matchup slice, then refines (2026-11-01).** The composition build
refolds `match_participants` live on every debounced draft edit, and a cold recommendation runs for tens of seconds
— too long for champion select, where the page is most useful. With champion, role and opponent set, the
recommendation card now shows the champion page's `?vs=` matchup slice (behind the champion read cache) while the
composition build runs, labelled "Refining with the draft", and the refined answer replaces it, labelled "Refined
with the draft" when the draft holds picks beyond the matchup. The two are different selections (the slice is every
game of the pair, the recommendation a mains-first similarity sample), which is why both states are labelled rather
than swapped silently. Pre-warming the most played pairs was left out — #2361.
