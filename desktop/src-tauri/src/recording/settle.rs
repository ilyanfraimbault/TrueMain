//! The recordings and clips still without a result, asked for again: the
//! runner gives up on a game once the next one starts, and closing the app
//! ends its wait.

use std::collections::HashMap;
use std::time::Duration;

use game_recording::{settle_game, unsettled, GameOutcome};
use lcu::{GameflowPhase, LcuClient};
use tauri::{AppHandle, Manager};
use tokio::sync::watch;

use super::{emit_library, SharedRecorder};
use crate::client::SharedClient;

const FIRST_PASS: Duration = Duration::from_secs(10);
const EVERY: Duration = Duration::from_secs(60);
/// Reads of one game before it is left alone until the app next opens: another
/// account's game, or one the history never lists.
const TRIES: u32 = 5;

/// How often each game was asked for, by the account that asked.
type Tries = HashMap<(String, i64), u32>;

pub async fn run(app: AppHandle, recorder: SharedRecorder, phases: watch::Receiver<GameflowPhase>) {
    let mut tries = Tries::new();
    tokio::time::sleep(FIRST_PASS).await;
    loop {
        if !phases.borrow().is_game_running() {
            if let Some(client) = app.state::<SharedClient>().current() {
                pass(&app, &recorder, &client, &mut tries).await;
            }
        }
        tokio::time::sleep(EVERY).await;
    }
}

async fn pass(app: &AppHandle, recorder: &SharedRecorder, client: &LcuClient, tries: &mut Tries) {
    let listing = recorder.clone();
    let games = tokio::task::spawn_blocking(move || {
        let activity = listing.activity();
        unsettled(&listing.store(), &listing.clips(), activity.folder())
    })
    .await;
    let games = match games {
        Ok(Ok(games)) if !games.is_empty() => games,
        Ok(Err(error)) => {
            tracing::warn!(%error, "could not look for games without a result");
            return;
        }
        _ => return,
    };
    let Ok(me) = client.current_summoner().await else {
        return;
    };
    let mut settled = 0;
    for game_id in games {
        let tried = tries.entry((me.puuid.clone(), game_id)).or_default();
        if *tried >= TRIES {
            continue;
        }
        *tried += 1;
        let last = *tried == TRIES;
        if settle(recorder, client, &me.puuid, game_id, last).await {
            settled += 1;
        }
    }
    if settled > 0 {
        tracing::info!(settled, "results found for games recorded earlier");
        emit_library(app);
    }
}

/// Ask the client for one game and write its result; whether it had it. A
/// result without its timeline is only settled for on the `last` try.
async fn settle(
    recorder: &SharedRecorder,
    client: &LcuClient,
    puuid: &str,
    game_id: i64,
    last: bool,
) -> bool {
    let Ok(scoreboard) = client.game(game_id).await else {
        return false;
    };
    let Some(mine) = scoreboard.seen_by(puuid) else {
        return false;
    };
    let timeline = client.game_timeline(game_id).await.ok();
    if timeline.is_none() && !last {
        return false;
    }
    let recorder = recorder.clone();
    let written = tokio::task::spawn_blocking(move || {
        let outcome = GameOutcome {
            game: Some(&mine),
            timeline: timeline.as_ref(),
            scoreboard: Some(&scoreboard),
        };
        settle_game(&recorder.store(), &recorder.clips(), game_id, outcome)
    })
    .await;
    match written {
        Ok(Ok(())) => true,
        Ok(Err(error)) => {
            tracing::warn!(%error, game_id, "a game's result was not written");
            false
        }
        Err(error) => {
            tracing::warn!(%error, game_id, "writing a game's result failed");
            false
        }
    }
}
