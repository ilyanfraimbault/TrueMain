//! After the game: the recording finalised once the match history has the
//! game, and its card image.

use std::path::Path;
use std::time::Duration;

use capture_helper::media;
use game_recording::{settle_clips, GameOutcome, MomentKind, RecordingDir};
use lcu::detail::GameTimeline;
use lcu::record::HistoryGame;
use lcu::{GameflowPhase, LcuClient};
use tauri::AppHandle;
use tokio::sync::watch;

use super::{lock, Recording};
use crate::recording::{emit_library, SharedRecorder};

const HISTORY_WAIT: Duration = Duration::from_secs(300);
const HISTORY_RETRY: Duration = Duration::from_secs(10);
const THUMBNAIL_WIDTH: u32 = 640;

/// Finalise the recording once the match history has the game — its timeline
/// gives the definitive highlights, the objectives and the clips proposed
/// from them (`recording_ready_clips`).
pub(super) async fn finalise_game(
    app: &AppHandle,
    recorder: &SharedRecorder,
    helper: &Path,
    recording: Recording,
    phases: &watch::Receiver<GameflowPhase>,
) {
    let (history, timeline, scoreboard) =
        wait_for_history(&recording.client, recording.game.game_id, phases).await;
    let budget = recorder.games_budget();
    let (clips, game_id) = (recorder.clips(), recording.game.game_id);
    let (session, root) = (recording.session, recording.root);
    let finalised = tokio::task::spawn_blocking(move || {
        // The marked moments were cut before the history had the game.
        if let Some(me) = history.as_ref().and_then(|game| game.participants.first()) {
            if let Err(error) = settle_clips(&clips, game_id, me) {
                tracing::warn!(%error, "the game's clips did not get its result");
            }
        }
        lock(&session).finalise(
            GameOutcome {
                game: history.as_ref(),
                timeline: timeline.as_ref(),
                scoreboard: scoreboard.as_ref(),
            },
            budget,
            &root,
        )
    })
    .await;
    match finalised {
        Ok(Ok(Some(finalised))) if !finalised.pruned.is_empty() => {
            tracing::info!(
                count = finalised.pruned.len(),
                "recordings deleted to fit the budget"
            );
        }
        Ok(Ok(_)) => {}
        Ok(Err(error)) => tracing::warn!(%error, "the recording was not finalised"),
        Err(error) => tracing::warn!(%error, "finalising the recording failed"),
    }
    thumbnail(helper, &recording.dir).await;
    emit_library(app);
}

/// The game's line in the player's history, its timeline and its full
/// scoreboard, once the history lists the game — or nothing, if it never does
/// or the next game starts first (`settle.rs` asks for it again later).
async fn wait_for_history(
    client: &LcuClient,
    game_id: i64,
    phases: &watch::Receiver<GameflowPhase>,
) -> (
    Option<HistoryGame>,
    Option<GameTimeline>,
    Option<HistoryGame>,
) {
    let deadline = tokio::time::Instant::now() + HISTORY_WAIT;
    while tokio::time::Instant::now() < deadline && !phases.borrow().is_game_running() {
        if let Ok(history) = client.match_history(0, 5).await {
            if let Some(game) = history
                .games
                .games
                .into_iter()
                .find(|g| g.game_id == game_id)
            {
                let timeline = client.game_timeline(game_id).await.ok();
                // All ten, for the editor's win-probability curve: the history
                // list carries the player alone.
                let scoreboard = client.game(game_id).await.ok();
                return (Some(game), timeline, scoreboard);
            }
        }
        tokio::time::sleep(HISTORY_RETRY).await;
    }
    (None, None, None)
}

/// The recording's card image: the player's first kill if there is one, else
/// its first moment, else a third of the way in.
pub(super) async fn thumbnail(helper: &Path, dir: &Path) {
    let dir = RecordingDir::new(dir.to_path_buf());
    let Ok(meta) = dir.read_meta() else { return };
    let moments = meta.moments();
    let at = moments
        .iter()
        .find(|m| m.kind == MomentKind::Kill)
        .or_else(|| moments.first())
        .map(|m| m.end_video_ms.max(0) as u64)
        .unwrap_or_else(|| meta.duration_ms.unwrap_or(0) / 3);
    let helper = helper.to_path_buf();
    let result = tokio::task::spawn_blocking(move || {
        media::thumbnail(
            &helper,
            &dir.video_path(),
            &dir.thumbnail_path(),
            at,
            THUMBNAIL_WIDTH,
        )
    })
    .await;
    if let Ok(Err(error)) = result {
        tracing::warn!(%error, "no thumbnail for the recording");
    }
}
