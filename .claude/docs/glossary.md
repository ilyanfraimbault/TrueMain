# TrueMain glossary

The project's language: what each League of Legends and TrueMain term means, and which word to use when several
compete. Domain only — no class, table or endpoint names; thresholds live in the decision log and the code, not
here. Maintained with the `domain-modeling` skill.

## Words that compete

- **Position** is the canonical word for where a player plays (top, jungle, middle, bottom, utility). "Role" is
  fine in UI copy; "lane" means the laning phase (lane win rate, lane leads), never the position of a jungler.
- **Elo bracket** is the bucket a game is counted in; **rank** is a player's standing; **ranked tier** is Riot's
  ladder step (Iron…Challenger); **champion tier** is the S–D grade. "Tier" alone is ambiguous: qualify it.
- **Match** is the record fetched from Riot and stored; **game** is the unit counted and shown ("120 games").
- **Platform** (euw1, kr, na1) is what the UI calls "region"; a **regional route** (europe, americas, asia) is a
  different thing, used only for Riot calls.
- **Lane** also names the two halves of the ingestion pipeline: always say **fetch lane** / **aggregate lane**.

## Players and mains

**True main**:
A player with sustained and current investment in one champion, measured by their play rate on it over recent
ranked solo/duo games. Champion statistics are built from true mains by default. "Truemains" (one word) in UI copy.
_Avoid_: OTP (a narrower verdict), "main" unqualified in UI copy

**OTP**:
A true main whose play rate on the champion is so high they almost only play it. A verdict and a badge, a subset
of true mains.
_Avoid_: one-trick as a synonym for true main

**Extended sample**:
True mains admitted under a lowered play-rate bar because their champion has too few mains; labelled as such.

**Active / inactive main**:
Whether the player still plays the champion. An inactive main is retired by a flag, never deleted.

**Retired sample**:
A main whose games have aged out of retention: their figures stay, dated as a past measurement. Distinct from
inactive.

**Signature champion**:
A player's most-played main; the champion their Truemain score, profile and leaderboard row talk about.

**Tracked account**:
A Riot account the pipeline knows and ingests, identified by its PUUID (name#tag is not unique).

**Known player** (code: *persona*):
A person — a pro, a streamer, a creator, or any notable player — together with the Riot accounts public sources list
for them. The site shows their name, never the word "persona"; their page is `/players/{slug}`. Not the same thing as a
true main: a known player need not main anything, and a true main is usually nobody in particular.

**Takedown** (of a known player):
Removing a known player at the person's request: the page goes and their accounts are barred from every known player.
A plain *removal* only retires a persona that should not exist and leaves its accounts free.

**Homonyms** (known players):
Live known players with the same name once case, spaces, dots, dashes and underscores are ignored. Claiming the same
account or listing the same social channel makes them one person (merged automatically); without either, the operator
merges them or marks them as *different people*.

**Conflict** (known players):
Two known players that look like one person and need a decision. An *account conflict* is a Riot account one claims
while the other holds it (recorded, settled by move / keep / detach / merge); a *channel conflict* is a social channel
both list (derived from their links, settled by a merge or *different people*).

**Candidate**:
A (player, champion) pair proposed as a possible true main, found on the apex ladder, added by an operator, or
harvested from games already stored. It moves New → Scored → Queued → Processing → Validated, and leaves only
by demotion (back to Scored, into the pool) or by being pruned when stale; no candidate is ever rejected.
_Avoid_: rejected candidate

**Main analysis**:
The decision, per account, champion and platform, of whether the player is a true main or an OTP.

**Cohort**:
Whose games count in a champion page's figures: a tracked true main of the champion played, in a canonical
position, in a game that is not a remake.

**Remake**:
A game ended in its first minutes by the remake vote — Riot's `gameEndedInEarlySurrender`, or shorter than five
minutes for the matches ingested before that flag was stored; never counted as a game.

**Shell match**:
A match Riot recorded although no game was played (`endOfGameResult` is an `Abort_*` value rather than
`GameComplete`). Refused at ingest, never stored. Not a remake: a remake was played, briefly.

## Ranks and populations

**Elo bracket**:
The ranked-tier bucket a game is counted in: the player's tier when the game was played. "All" is a union read
at query time; "Tier+" means this tier and above. Master+ is the champion pages' default.
_Avoid_: elo, rank bracket, rank scope

**Rank**:
A player's ranked standing: ranked tier, division and LP, captured at most once a day.

**Apex cutoff**:
The LP a region's Grandmaster or Challenger tier starts at on a given day: the lowest LP in that league, which
moves daily (below Master a tier starts at a fixed LP). Measured from the ladder; the days before the first
measurement are estimated once from the tracked accounts' snapshots (`IsEstimated`).
_Avoid_: threshold (for the apex tiers), GM line

**Solo/Duo tier**:
The player's ranked tier in ranked solo/duo, the only queue TrueMain stores.

**Population**:
Whose games a champion figure is built from: true mains (the default) or everyone tracked (a strict superset).
The page header always names it.

## Champion statistics

**Aggregate**:
A stored, pre-computed slice of champion statistics per player, champion, patch, platform, queue, position and
elo bracket. Aggregates are the site's history once raw matches are deleted.

**Pattern**:
One observed combination of build, rune page, skill order, summoner spells and starter items in an aggregate;
each match counts in exactly one.

**Dimension**:
A deduplicated build component (build, rune page, skill order, spell pair, starter basket), identified by a
canonical key.

**Fold**:
Counting each match once, incrementally, into an aggregate. A **live fold** counts raw games at request time
instead.
_Avoid_: recompute

**Re-fold**:
Wiping and re-folding an aggregate; it can only recover live patches.

**Replace-by-scope**:
Refreshing champion aggregates by rebuilding the scopes of live patches only; frozen patches are never touched.

**Live patch / frozen patch**:
A live patch still has its raw matches retained and can be re-folded; a frozen patch has lost them, and its
aggregates are permanent history.

**Light per-patch record**:
What a patch keeps once its full aggregates are dropped: games and wins per champion × position × elo bracket
(`champion_patch_stats`) and the ban pair — enough for the win, pick and ban rates of "Trend by patch".
_Avoid_: patch summary, light aggregate

**Served patch**:
The patch the site shows by default: the newest with enough data to fill the champion directory.
_Avoid_: current patch, latest patch (when this is meant)

**Sample**:
The number of games a figure rests on. A **thin sample** below its floor shows with a caveat, never a 404.

**Build**:
A distinct item path played on a champion; **core** is the most-played option of each dimension inside a build.

**Build archetype**:
The class of completed items a build leans on: crit, armour penetration, on-hit, AP, tank, or none.
_Avoid_: item archetype

**Champion tier**:
A champion's S–D grade within one of its dominant lanes on a patch, presence weighted before win rate.

**Dominant lane**:
One of a champion's (at most two) most-played positions.

**Matchup**:
A champion against the **role opponent**, the enemy who held the same position.
_Avoid_: lane opponent (a jungler has no lane)

**Lane outcome**:
How a lane stood at 15 minutes: won, lost or undecided. **Lane win rate** counts decided lanes only.

**Synergy**:
How much better a champion does with a same-team partner than expected — observed minus expected win rate,
never the raw pair win rate.

**Champion profile**:
What a champion measurably does on a lane and patch (damage split, healing, crowd control, tankiness, lane
leads), measured from games, never hand-labelled. Its **damage profile** is the physical / magic / true split.

**Item context**:
Why an item is built: each build step is **Core** (nearly always), **Situational** (a measurable situation — a
**draft axis** such as enemy magic damage — moves its pick rate) or **Preference** (taste, shown as nothing).
An **in-game axis** is a situation only the game reveals — our gold lead at 15, or what the enemies have **built**
(completed items, never components) when a decision opens; draft-time findings outrank it.

**Next item**:
The completed item true mains build next from where the player stands — what mains choose, not the best win rate.

**Pace benchmark**:
The distribution of a laner's CS and gold minute by minute, per patch, ranked tier and position, against which
the overlay compares the player.

## Scores

**Truemain score**:
How much a champion is "yours", from 0 to 100, from play-rate commitment and mastery. Called dedication score in
the code and the API.
_Avoid_: dedication score in UI copy

**Performance score**:
How well one player played one game, from 0 to 100, from components weighted by position; decides the MVP/ACE
accolade and the placement.

**Candidate score**:
The blend that ranks candidates for promotion into the ingestion queue.

## Ingestion pipeline

**Process**:
One named step of the ingestion pipeline; each execution is a **process run**.

**Fetch lane / aggregate lane**:
The two halves of the pipeline: the fetch lane is bound by Riot calls, the aggregate lane by the database.

**Fetch worker**:
A permanent per-region loop that claims, fetches and writes matches beside the fetch lane's **maintenance pass** (#1457).
_Avoid_: ingestion lane, worker lane

**Claim**:
Match ingestion taking a batch of accounts to fetch; it sizes every upstream budget (**intake capacity**).

**Lease**:
The time-bounded hold a claim places on an account's candidates while they are fetched.

**Established main**:
An already-validated true main, as opposed to a new candidate, in a claim.

**New candidate**:
In a claim, an account never ingested that holds a `Queued` candidate — the breadth class; an already-ingested
account is never one (#1535).

**Coverage**:
Active true mains per platform and champion; the **coverage deficit** of a platform allocates every budget
between platforms.

**Data quality**:
The admin's health checks and detectors, which should read zero on healthy data.

## Draft and desktop

**Draft tool**:
The web matchup page: your champion, position and role opponent, plus optional draft slots, give a build from
similar drafts.
_Avoid_: builder

**Champion select**:
The desktop app's live view of the League client's draft, with pick and ban suggestions each ranked on a
measured reason. Never a win probability.

**Blind safety**:
How safe a pick is while the role opponent is still unknown.

**Game page**:
The desktop view from the loading screen into the live game: a board of the ten players, a lane per row — each one's
standing, record on their champion, last ten games and the **TrueMain mark** (the badge on a player who is a true main
of their champion) — over one lane's matchup.

**Role fit**:
A player's relation to the position they are playing: main role, secondary role, or **autofill**.

**Lane edge**:
The game page's per-lane arrow and chance towards the favoured side: the champions' head-to-head, moved by each
player's form on their champion.

**Overlay**:
The in-game panels drawn over League (next item, win probability, pace, item value, objectives, lane gold — the per-row gap plates on the TAB scoreboard); click-through.

**Kit**:
A player's own build on one champion, offered on one or several positions, kept by the desktop app: a branching item tree (the first
branch the default), a rune page, two summoner spells, a starter and boots (several to pick between). Every kit is offered in champion select on its
positions, beside TrueMain's builds; the one picked there is the one the next item follows in game.
_Avoid_: build (TrueMain's measured one), my build, loadout

**Highlight**:
A recorded game's kill, death or assist of the player, placed on its video from the game's timeline (or its live feed).
Found by the app, never chosen by the player.

**Marked moment**:
A moment the player kept by pressing the **mark key** while the game recorded; it becomes a clip of the 30 seconds,
the minute or the two minutes before the press, as chosen in the settings — the app's instant replay (#1767).
_Avoid_: highlight (the app's own kills, deaths and assists), replay buffer (recording without keeping the full game,
not offered)

**Automatic clip**:
A play the app proposes as a clip once a game is finalised, of a kind the player picked in the settings (a multi-kill, a
steal, an ace, first blood, a teamfight, kills into an objective), titled from the game's events alone. It waits in the
editor ("Ready to add") and becomes a clip when the player adds it.
_Avoid_: highlight (the player's kills, deaths and assists on the timeline), auto-highlight

**Win probability**:
An in-game estimate from lane leads and map objectives; overlay and post-game only.

**Dashboard**:
The desktop home page: the player's own record, read from their League client.
