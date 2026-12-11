//! One game recorded from start to recap: the steps the #1745 capture spike
//! measured (`docs/desktop-capture-spike.md`), run by the app.
//!
//! When the phase enters a game and the player turned recording on for its
//! queue, the helper is started — retried every few seconds, since it can fail
//! on the loading screen — and the game clock and live events are followed so
//! the highlights land on the video. When the game ends the video is closed,
//! the recap is opened on it, and the recording is finalised once the match
//! history has the game (its timeline gives the definitive highlights and the
//! objectives) — then the plays the player chose are cut as clips (#1766).

use std::path::{Path, PathBuf};
use std::sync::{Arc, Mutex};
use std::time::{Duration, SystemTime, UNIX_EPOCH};

use capture_helper::{media, HelperCapture};
use game_recording::anchor::ClockSample;
use game_recording::{
    Change, GameInfo, GameOutcome, MomentKind, RecordingDir, RecordingMeta, Session,
};
use lcu::detail::GameTimeline;
use lcu::live::LiveClient;
use lcu::record::HistoryGame;
use lcu::{GameflowPhase, LcuClient};
use tauri::{AppHandle, Manager};
use tokio::sync::watch;

use super::{
    cut, emit_library, emit_recap, emit_status, Activity, Availability, SharedRecorder,
    SharedSession,
};
use crate::client::SharedClient;

/// The capture can fail to start on the loading screen: it is tried again
/// while the game runs rather than giving up on the game.
const START_ATTEMPTS: u32 = 6;
const START_RETRY: Duration = Duration::from_secs(5);
/// Game-clock reads, for the anchor; live events, as the fallback highlights.
const CLOCK_EVERY: u32 = 5;
const EVENTS_EVERY: u32 = 2;
const HISTORY_WAIT: Duration = Duration::from_secs(300);
const HISTORY_RETRY: Duration = Duration::from_secs(10);
const THUMBNAIL_WIDTH: u32 = 640;
/// A video this short whose game clock never ran holds a loading screen and
/// nothing else — a game quit or crashed before it began: not kept.
const LOADING_ONLY_MS: u64 = 60_000;
/// What the helper captures. On macOS, the display with only the game's
/// windows drawn: a full-screen game is not composited, so its window alone
/// sends nothing but idle frames — a black video that ends seconds after the
/// loading screen. On Windows, the window: a display there is the whole
/// monitor, everything on it included.
const SOURCE: &str = if cfg!(target_os = "macos") {
    "display"
} else {
    "window"
};

/// Where the runner stands once it is done with a game.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum Done {
    /// The game ended while it was followed: a phase in a game from here on is
    /// the next one — which may already be running, if it started while the
    /// last one waited for the match history.
    Ended,
    /// Left while the game still runs — not recorded, or its capture failed:
    /// nothing more until it is over, or the same game would start a second
    /// recording over the first.
    Running,
}

fn now_ms() -> i64 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map(|d| d.as_millis() as i64)
        .unwrap_or_default()
}

pub async fn run(
    app: AppHandle,
    recorder: SharedRecorder,
    mut phases: watch::Receiver<GameflowPhase>,
) {
    let Some(helper) = recorder.helper().map(Path::to_path_buf) else {
        return;
    };
    loop {
        if phases
            .wait_for(|phase| phase.is_game_api_up())
            .await
            .is_err()
        {
            return;
        }
        let done = record_game(&app, &recorder, &helper, &mut phases)
            .await
            .unwrap_or_else(|error| {
                tracing::warn!(%error, "the game was not recorded");
                Done::Running
            });
        recorder.set_activity(Activity::default());
        emit_status(&app, &recorder);
        if done == Done::Running
            && phases
                .wait_for(|phase| !phase.is_game_running())
                .await
                .is_err()
        {
            return;
        }
    }
}

/// A game whose capture started: what closing and finalising it read.
struct Recording {
    client: Arc<LcuClient>,
    game: GameInfo,
    settings: game_recording::RecordingSettings,
    root: PathBuf,
    session: SharedSession,
    dir: PathBuf,
    id: String,
}

async fn record_game(
    app: &AppHandle,
    recorder: &SharedRecorder,
    helper: &Path,
    phases: &mut watch::Receiver<GameflowPhase>,
) -> Result<Done, String> {
    let Some((recording, live)) = begin_game(app, recorder, helper, phases).await? else {
        return Ok(Done::Running);
    };
    follow(&recording.session, &live, phases).await;
    // The game is over: the mark key marks nothing more, and the status says
    // it is being processed from this very step.
    recorder.finish_recording();
    emit_status(app, recorder);
    // From here on a failure is logged, never returned: an error would read as
    // a game still running and skip the next one, which may already have begun.
    let done = if phases.borrow().is_game_running() {
        Done::Running
    } else {
        Done::Ended
    };
    if close_game(app, recorder, helper, &recording, done).await {
        finalise_game(app, recorder, helper, recording, phases).await;
    }
    Ok(done)
}

/// Start capturing the game the phase just entered — `None` when this one is
/// not to be recorded: recording off or not for its queue, or no client to
/// read it from (a tape or the simulator stands in for the client's events but
/// not its API, and there is no game window to capture behind them).
async fn begin_game(
    app: &AppHandle,
    recorder: &SharedRecorder,
    helper: &Path,
    phases: &watch::Receiver<GameflowPhase>,
) -> Result<Option<(Recording, LiveClient)>, String> {
    let settings = recorder.settings();
    if !settings.enabled {
        return Ok(None);
    }
    let Some(client) = app.state::<SharedClient>().current() else {
        return Ok(None);
    };
    let game = game_info(&client).await.ok_or("the client named no game")?;
    if !settings.records(game.queue_id) {
        return Ok(None);
    }
    if recorder.status().availability != Availability::Ready {
        emit_status(app, recorder);
        return Err("the app cannot record the screen".into());
    }

    let root = recorder.folder();
    let live = LiveClient::new().map_err(|e| e.to_string())?;
    let session: SharedSession = Arc::new(Mutex::new(Session::new(HelperCapture::new(
        helper.to_path_buf(),
        None,
        SOURCE.into(),
        true,
    ))));

    let dir = start(&session, game, &settings, &root, phases).await?;
    crate::telemetry::feature(app, crate::telemetry::Feature::GameRecorded);
    let id = RecordingDir::new(dir.clone()).id();
    recorder.set_activity(Activity::Recording {
        game_id: game.game_id,
        folder: id.clone(),
        session: session.clone(),
    });
    emit_status(app, recorder);
    emit_library(app);
    let recording = Recording {
        client,
        game,
        settings,
        root,
        session,
        dir,
        id,
    };
    Ok(Some((recording, live)))
}

/// Close the video and open the recap on it, with the marked moments cut.
/// False when there is nothing more to do with the game: the stop itself
/// failed, or the video held its loading screen alone and was deleted.
async fn close_game(
    app: &AppHandle,
    recorder: &SharedRecorder,
    helper: &Path,
    recording: &Recording,
    done: Done,
) -> bool {
    let stopped = {
        let session = recording.session.clone();
        let root = recording.root.clone();
        let settings = recording.settings.clone();
        tokio::task::spawn_blocking(move || {
            lock(&session).on_phase(GameflowPhase::EndOfGame, None, &settings, &root, now_ms())
        })
        .await
    };
    match &stopped {
        Ok(Ok(_)) => {}
        Ok(Err(error)) => {
            tracing::warn!(%error, "the recording did not stop cleanly; keeping what was written");
        }
        Err(error) => {
            tracing::warn!(%error, "stopping the recording failed; keeping what was written");
            emit_library(app);
            return false;
        }
    }
    if done == Done::Ended && loading_only(&recording.dir) {
        tracing::info!("the game closed on its loading screen; its recording is not kept");
        if let Err(error) = RecordingDir::new(recording.dir.clone()).delete() {
            tracing::warn!(%error, "could not delete the loading-screen recording");
        }
        emit_library(app);
        return false;
    }
    emit_recap(app, recording.id.clone());
    thumbnail(helper, &recording.dir).await;
    emit_library(app);
    cut_marks(app, recorder, helper, &recording.dir).await;
    true
}

/// Finalise the recording once the match history has the game — its timeline
/// gives the definitive highlights and the objectives — then cut the plays the
/// player chose as clips.
async fn finalise_game(
    app: &AppHandle,
    recorder: &SharedRecorder,
    helper: &Path,
    recording: Recording,
    phases: &watch::Receiver<GameflowPhase>,
) {
    let (history, timeline, scoreboard) =
        wait_for_history(&recording.client, recording.game.game_id, phases).await;
    let budget = recorder.games_budget();
    let (session, root) = (recording.session, recording.root);
    let finalised = tokio::task::spawn_blocking(move || {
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
    cut_auto_clips(app, recorder, helper, &recording.dir).await;
}

/// The clips of the plays the player chose to clip automatically, once the
/// game is finalised: its timeline places them best.
async fn cut_auto_clips(app: &AppHandle, recorder: &SharedRecorder, helper: &Path, dir: &Path) {
    let kinds = recorder.settings().auto_clips;
    if kinds.is_empty() {
        return;
    }
    let recorder = recorder.clone();
    let (helper, dir) = (helper.to_path_buf(), dir.to_path_buf());
    let cut =
        tokio::task::spawn_blocking(move || cut::cut_auto_clips(&recorder, &helper, &dir, &kinds))
            .await;
    match cut {
        Ok(0) => {}
        Ok(count) => {
            tracing::info!(count, "plays saved as automatic clips");
            emit_library(app);
        }
        Err(error) => tracing::warn!(%error, "cutting the automatic clips failed"),
    }
}

/// The clips of the moments the player marked, cut as soon as the video is
/// closed: the recap opened on the game lists them at once.
async fn cut_marks(app: &AppHandle, recorder: &SharedRecorder, helper: &Path, dir: &Path) {
    let recorder = recorder.clone();
    let (helper, dir) = (helper.to_path_buf(), dir.to_path_buf());
    let cut = tokio::task::spawn_blocking(move || cut::cut_marks(&recorder, &helper, &dir)).await;
    match cut {
        Ok(0) => {}
        Ok(count) => {
            tracing::info!(count, "marked moments saved as clips");
            emit_library(app);
        }
        Err(error) => tracing::warn!(%error, "cutting the marked moments failed"),
    }
}

/// Whether the recording in `dir` holds a loading screen alone (`is_loading_only`).
fn loading_only(dir: &Path) -> bool {
    RecordingDir::new(dir.to_path_buf())
        .read_meta()
        .is_ok_and(|meta| is_loading_only(&meta))
}

/// A recording of a loading screen alone: the game clock never ran under it,
/// and it is too short to be a game. Without the length, a game the live feed
/// never answered for would go too; without a known length, nothing goes.
fn is_loading_only(meta: &RecordingMeta) -> bool {
    meta.anchor.is_none() && meta.duration_ms.is_some_and(|ms| ms < LOADING_ONLY_MS)
}

fn lock(session: &SharedSession) -> std::sync::MutexGuard<'_, Session<HelperCapture>> {
    session.lock().expect("session poisoned")
}

async fn game_info(client: &LcuClient) -> Option<GameInfo> {
    // The game id can trail the phase by a moment.
    for _ in 0..5 {
        if let Ok(Some(session)) = client.gameflow_session().await {
            if session.game_data.game_id > 0 {
                return Some(GameInfo {
                    game_id: session.game_data.game_id,
                    queue_id: session.game_data.queue.id,
                });
            }
        }
        tokio::time::sleep(Duration::from_secs(1)).await;
    }
    None
}

/// Start the helper, again every few seconds while the game runs.
async fn start(
    session: &SharedSession,
    game: GameInfo,
    settings: &game_recording::RecordingSettings,
    root: &Path,
    phases: &watch::Receiver<GameflowPhase>,
) -> Result<PathBuf, String> {
    let mut attempt = 0;
    loop {
        attempt += 1;
        let (session, settings, root) = (session.clone(), settings.clone(), root.to_path_buf());
        let change = tokio::task::spawn_blocking(move || {
            lock(&session).on_phase(
                GameflowPhase::InProgress,
                Some(game),
                &settings,
                &root,
                now_ms(),
            )
        })
        .await
        .map_err(|e| e.to_string())?;
        match change {
            Ok(Change::Started(dir)) => return Ok(dir),
            Ok(other) => return Err(format!("the recording did not start: {other:?}")),
            Err(error) => {
                tracing::warn!(%error, attempt, "the capture did not start");
                if attempt >= START_ATTEMPTS || !phases.borrow().is_game_running() {
                    return Err(format!("the capture never started: {error}"));
                }
                tokio::time::sleep(START_RETRY).await;
            }
        }
    }
}

/// Follow the game until it ends or the capture fails: the clock for the
/// anchor, the live feed for the fallback highlights and the plays it
/// announces, the player list for their sides.
async fn follow(
    session: &SharedSession,
    live: &LiveClient,
    phases: &mut watch::Receiver<GameflowPhase>,
) {
    let mut tick: u32 = 0;
    let mut player_known = false;
    let mut players_known = false;
    loop {
        tokio::select! {
            _ = tokio::time::sleep(Duration::from_secs(1)) => {}
            _ = phases.changed() => {}
        }
        if !phases.borrow().is_game_running() {
            return;
        }
        tick += 1;
        let failure = lock(session).capture().failure.lock().unwrap().clone();
        if let Some(failure) = failure {
            tracing::warn!(%failure, "the capture stopped on its own");
            return;
        }
        if !player_known {
            if let Ok(player) = live.active_player().await {
                lock(session).note_player(player);
                player_known = true;
            }
        }
        if !players_known {
            if let Ok(players) = live.player_list().await {
                players_known = !players.is_empty();
                lock(session).note_players(players);
            }
        }
        if tick.is_multiple_of(CLOCK_EVERY) {
            let before = lock(session).video_clock();
            let stats = live.game_stats().await;
            let after = lock(session).video_clock();
            if let (Some(before), Ok(stats), Some(after)) = (before, stats, after) {
                lock(session).note_clock(ClockSample {
                    video_before_ms: before,
                    video_after_ms: after,
                    game_time_s: stats.game_time,
                });
            }
        }
        if tick.is_multiple_of(EVENTS_EVERY) {
            if let Ok(events) = live.events().await {
                lock(session).note_events(events);
            }
        }
    }
}

/// The game's line in the player's history, its timeline and its full
/// scoreboard, once the history lists the game — or nothing, if it never does
/// or the next game starts first.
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
                // All ten, for the recap's win-probability curve: the history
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
async fn thumbnail(helper: &Path, dir: &Path) {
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

#[cfg(test)]
mod tests {
    use game_recording::anchor::Segment;
    use game_recording::{Anchor, RecordingMeta, RecordingSettings};

    use super::is_loading_only;

    fn meta(duration_ms: Option<u64>, clock_ran: bool) -> RecordingMeta {
        let mut meta = RecordingMeta::new(1, 420, RecordingSettings::default().quality, 0);
        meta.duration_ms = duration_ms;
        meta.anchor = clock_ran.then(|| Anchor {
            segments: vec![Segment {
                from_game_ms: 0,
                offset_ms: 50_000,
            }],
        });
        meta
    }

    #[test]
    fn a_short_recording_the_clock_never_ran_under_is_a_loading_screen() {
        assert!(is_loading_only(&meta(Some(13_464), false)));
    }

    #[test]
    fn a_game_is_kept_once_its_clock_ran_or_it_lasts() {
        assert!(!is_loading_only(&meta(Some(13_464), true)));
        // A long game the live feed never answered for.
        assert!(!is_loading_only(&meta(Some(1_822_647), false)));
        // The video's length unknown: a stop that failed keeps what was written.
        assert!(!is_loading_only(&meta(None, false)));
    }
}
