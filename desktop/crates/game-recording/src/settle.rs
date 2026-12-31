//! A game's result, read from the match history and written on what is kept of
//! it: its recording and its clips.
//!
//! The history can publish a game after the app stopped waiting for it — the
//! next game started, the app was closed — and a clip is often cut before it
//! does. [`unsettled`] names the games still without a result, so they can be
//! asked for again at any time.

use std::collections::BTreeSet;
use std::io;

use lcu::record::HistoryParticipant;

use crate::clips::ClipStore;
use crate::highlights::{self, HighlightSource};
use crate::moments;
use crate::session::GameOutcome;
use crate::store::{RecordingDir, RecordingMeta, RecordingStatus, Store};
use crate::teamfights;
use crate::win_probability::RecordedWinProbability;

/// Write what the history says of the game on its recording, and mark it ready.
/// Without a timeline the live highlights stay; without the game, everything
/// written at the stop does.
pub(crate) fn apply(
    dir: &RecordingDir,
    meta: &mut RecordingMeta,
    outcome: GameOutcome<'_>,
) -> io::Result<()> {
    let me = outcome.game.and_then(|game| game.participants.first());
    if let Some(me) = me {
        meta.champion_id = Some(me.champion_id).filter(|id| *id > 0);
        meta.win = Some(me.stats.win);
        meta.kills = Some(me.stats.kills);
        meta.deaths = Some(me.stats.deaths);
        meta.assists = Some(me.stats.assists);
    }
    if let (Some(me), Some(timeline)) = (me, outcome.timeline) {
        meta.highlights = highlights::from_timeline(timeline, me.participant_id);
        meta.highlights_source = Some(HighlightSource::Timeline);
        meta.teamfights = teamfights::from_timeline(timeline, me.participant_id);
        let my_team = match me.team_id {
            100 | 200 => me.team_id,
            _ if me.participant_id <= 5 => 100,
            _ => 200,
        };
        meta.objectives = moments::objectives(timeline, my_team);
        if let Some(scoreboard) = outcome.scoreboard {
            let recorded = RecordedWinProbability::from_game(scoreboard, timeline, my_team);
            // The recording stands without its curve: never fail it for that.
            if let Err(error) = dir.write_win_probability(&recorded) {
                tracing::warn!(%error, "could not keep the game's win-probability timeline");
            }
        }
    }
    meta.status = RecordingStatus::Ready;
    dir.write_meta(meta)
}

/// The games on disk without a result, `busy` — the recording the app is still
/// writing or finalising — left out.
pub fn unsettled(store: &Store, clips: &ClipStore, busy: Option<&str>) -> io::Result<Vec<i64>> {
    let recordings = store.list()?;
    let busy_game = recordings
        .iter()
        .find(|recording| Some(recording.dir.id().as_str()) == busy)
        .map(|recording| recording.meta.game_id);
    let of_recordings = recordings
        .iter()
        .filter(|recording| recording.meta.win.is_none())
        .map(|recording| recording.meta.game_id);
    let clips = clips.list()?;
    let of_clips = clips
        .iter()
        .filter(|clip| clip.meta.win.is_none())
        .map(|clip| clip.meta.game_id);
    let games: BTreeSet<i64> = of_recordings
        .chain(of_clips)
        .filter(|game| Some(*game) != busy_game)
        .collect();
    // The latest first: the one the player is most likely looking at.
    Ok(games.into_iter().rev().collect())
}

/// Write a game's result on its recordings and clips that have none.
pub fn settle_game(
    store: &Store,
    clips: &ClipStore,
    game_id: i64,
    outcome: GameOutcome<'_>,
) -> io::Result<()> {
    let waiting = store
        .list()?
        .into_iter()
        .filter(|recording| recording.meta.game_id == game_id && recording.meta.win.is_none());
    for mut recording in waiting {
        apply(&recording.dir, &mut recording.meta, outcome)?;
    }
    match outcome.game.and_then(|game| game.participants.first()) {
        Some(me) => settle_clips(clips, game_id, me),
        None => Ok(()),
    }
}

/// Write a game's result on its clips that have none: those cut before the
/// history had the game.
pub fn settle_clips(clips: &ClipStore, game_id: i64, me: &HistoryParticipant) -> io::Result<()> {
    let waiting = clips
        .list()?
        .into_iter()
        .filter(|clip| clip.meta.game_id == game_id && clip.meta.win.is_none());
    for mut clip in waiting {
        clip.meta.champion_id = Some(me.champion_id).filter(|id| *id > 0);
        clip.meta.win = Some(me.stats.win);
        clip.meta.kills = Some(me.stats.kills);
        clip.meta.deaths = Some(me.stats.deaths);
        clip.meta.assists = Some(me.stats.assists);
        clip.dir.write_meta(&clip.meta)?;
    }
    Ok(())
}

#[cfg(test)]
mod tests {
    use lcu::detail::GameTimeline;
    use lcu::record::HistoryGame;

    use super::*;
    use crate::anchor::{Anchor, Segment};
    use crate::clips::ClipMeta;
    use crate::settings::RecordingSettings;

    const GAME: i64 = 7_100_000_001;

    fn scoreboard() -> HistoryGame {
        serde_json::from_str(
            r#"{ "gameId": 7100000001, "queueId": 2400,
                 "participantIdentities": [
                   { "participantId": 4, "player": { "puuid": "me" } },
                   { "participantId": 8, "player": { "puuid": "foe" } }],
                 "participants": [
                   { "participantId": 8, "teamId": 200, "championId": 7, "stats": { "win": false } },
                   { "participantId": 4, "teamId": 100, "championId": 103,
                     "stats": { "win": true, "kills": 16, "deaths": 3, "assists": 9 } }] }"#,
        )
        .unwrap()
    }

    fn timeline() -> GameTimeline {
        serde_json::from_str(
            r#"{ "frames": [{ "timestamp": 0, "participantFrames": {}, "events": [
                 { "type": "CHAMPION_KILL", "timestamp": 95000, "killerId": 4, "victimId": 8, "assistingParticipantIds": [] }
               ] }] }"#,
        )
        .unwrap()
    }

    /// A recording left waiting by the app, and a clip cut from it.
    fn waiting(store: &Store, clips: &ClipStore, game_id: i64) -> RecordingDir {
        let mut meta =
            RecordingMeta::new(game_id, 2400, RecordingSettings::default().quality, game_id);
        meta.status = RecordingStatus::Processing;
        meta.duration_ms = Some(1_500_000);
        meta.anchor = Some(Anchor {
            segments: vec![Segment {
                from_game_ms: 0,
                offset_ms: 20_000,
            }],
        });
        let dir = store.create(&meta).unwrap();
        std::fs::write(dir.video_path(), b"video").unwrap();
        let clip = ClipMeta::cut_from(&meta, &dir.id(), 0, 30_000, "Marked", game_id);
        clips.create(&clip).unwrap().write_meta(&clip).unwrap();
        dir
    }

    #[test]
    fn a_game_left_without_a_result_gets_it_later_and_so_do_its_clips() {
        let root = tempfile::tempdir().unwrap();
        let (store, clips) = (Store::new(root.path()), ClipStore::new(root.path()));
        let dir = waiting(&store, &clips, GAME);
        let mut kept = dir.read_meta().unwrap();
        kept.pinned = true;
        dir.write_meta(&kept).unwrap();
        assert_eq!(unsettled(&store, &clips, None).unwrap(), vec![GAME]);

        let scoreboard = scoreboard();
        let mine = scoreboard.seen_by("me").unwrap();
        let timeline = timeline();
        let outcome = GameOutcome {
            game: Some(&mine),
            timeline: Some(&timeline),
            scoreboard: Some(&scoreboard),
        };
        settle_game(&store, &clips, GAME, outcome).unwrap();

        let meta = dir.read_meta().unwrap();
        assert_eq!(meta.status, RecordingStatus::Ready);
        assert_eq!((meta.champion_id, meta.win), (Some(103), Some(true)));
        assert_eq!(meta.highlights_source, Some(HighlightSource::Timeline));
        assert_eq!(meta.moments()[0].video_ms, 115_000);
        assert!(meta.pinned);
        assert_eq!(dir.read_win_probability().unwrap().champions.len(), 2);
        let clip = clips.list().unwrap().remove(0).meta;
        assert_eq!((clip.champion_id, clip.win), (Some(103), Some(true)));
        assert_eq!(
            (clip.kills, clip.deaths, clip.assists),
            (Some(16), Some(3), Some(9))
        );
        assert_eq!(clip.title, "Marked");
        assert!(unsettled(&store, &clips, None).unwrap().is_empty());
    }

    #[test]
    fn a_clip_whose_recording_is_gone_still_gets_its_result() {
        let root = tempfile::tempdir().unwrap();
        let (store, clips) = (Store::new(root.path()), ClipStore::new(root.path()));
        waiting(&store, &clips, GAME).delete().unwrap();
        assert_eq!(unsettled(&store, &clips, None).unwrap(), vec![GAME]);

        let mine = scoreboard().seen_by("me").unwrap();
        let outcome = GameOutcome {
            game: Some(&mine),
            ..GameOutcome::default()
        };
        settle_game(&store, &clips, GAME, outcome).unwrap();
        assert_eq!(clips.list().unwrap()[0].meta.win, Some(true));
    }

    #[test]
    fn the_latest_games_come_first_and_the_one_in_progress_not_at_all() {
        let root = tempfile::tempdir().unwrap();
        let (store, clips) = (Store::new(root.path()), ClipStore::new(root.path()));
        for game in [GAME, GAME + 1, GAME + 2] {
            waiting(&store, &clips, game);
        }
        let busy = store
            .list()
            .unwrap()
            .into_iter()
            .find(|recording| recording.meta.game_id == GAME + 2)
            .unwrap();
        assert_eq!(
            unsettled(&store, &clips, Some(&busy.dir.id())).unwrap(),
            vec![GAME + 1, GAME]
        );
    }
}
