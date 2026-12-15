//! A session played from a tape instead of a client (`TRUEMAIN_LCU_REPLAY`).

use std::path::Path;
use std::time::Duration;

use lcu::tape::{Played, Tape};
use lcu::{ChampSelectSession, ChampionMastery, CurrentSummoner, GameflowPhase};
use shell_state::AppState;

use super::{Feed, Source};

/// How fast to play the tape. `1` is real time, `0` skips every wait.
const SPEED_VAR: &str = "TRUEMAIN_LCU_REPLAY_SPEED";

/// A session read from a tape: its first reading, then its events and game
/// readings with the pacing they were recorded at. The tape only stands in
/// for the client's answers: the live rule decides when a pool is read, and
/// the tape hands out the readings in the order they were recorded — a tape
/// recorded before the app read mastery replays with an empty pool.
pub(super) struct TapeSource {
    tape: Tape,
    timeline: std::vec::IntoIter<(Duration, Played)>,
    masteries: std::vec::IntoIter<serde_json::Value>,
    speed: f64,
}

impl TapeSource {
    pub(super) fn load(path: &Path) -> lcu::Result<Self> {
        let tape = Tape::load(path)?;
        let initial = tape.initial();
        let masteries: Vec<_> = initial
            .mastery
            .into_iter()
            .chain(tape.later_masteries())
            .collect();
        let timeline = tape.timeline();
        let speed = replay_speed();
        tracing::info!(readings = timeline.len(), speed, "playing a tape");
        Ok(Self {
            tape,
            timeline: timeline.into_iter(),
            masteries: masteries.into_iter(),
            speed,
        })
    }
}

impl Source for TapeSource {
    async fn open(&mut self) -> AppState {
        let initial = self.tape.initial();
        let mut state = AppState {
            // A tape only exists because a client was there when it was recorded.
            connected: true,
            phase: initial
                .phase
                .and_then(|data| serde_json::from_value(data).ok())
                .unwrap_or(GameflowPhase::None),
            draft: initial
                .session
                .and_then(|data| serde_json::from_value::<ChampSelectSession>(data).ok())
                .map(|session| session.draft_state()),
            ..AppState::default()
        };
        let summoner = initial
            .summoner
            .and_then(|data| serde_json::from_value::<CurrentSummoner>(data).ok());
        state.set_summoner(summoner.as_ref());
        state
    }

    async fn next(&mut self) -> Option<Feed> {
        let (gap, played) = self.timeline.next()?;
        if self.speed > 0.0 {
            tokio::time::sleep(gap.div_f64(self.speed)).await;
        }
        Some(match played {
            Played::Event(event) => Feed::Event(event),
            Played::Game(payload) => Feed::Game(payload),
        })
    }

    async fn mastery(&mut self) -> Vec<ChampionMastery> {
        tape_mastery(self.masteries.next())
    }
}

fn tape_mastery(data: Option<serde_json::Value>) -> Vec<ChampionMastery> {
    data.and_then(|data| serde_json::from_value(data).ok())
        .unwrap_or_default()
}

/// `1` is the pace the tape was recorded at; `0` plays it with no waits at all,
/// which is how a scenario is opened on its end state.
fn replay_speed() -> f64 {
    std::env::var(SPEED_VAR)
        .ok()
        .and_then(|raw| raw.parse::<f64>().ok())
        .filter(|speed| *speed >= 0.0)
        .unwrap_or(1.0)
}
