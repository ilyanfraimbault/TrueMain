//! The watch that feeds the panels' rule, for the app's life: whether the
//! game is frontmost and which keys are held — and, while a game records, a
//! press of the mark key or of the player's Flash.

use std::sync::atomic::Ordering;
use std::time::Duration;

use shell_state::keys::KeysDown;
use tauri::{AppHandle, Manager};

use super::{apply, apply_now, locate_game, platform, SharedOverlay};
use crate::recording::SharedRecorder;

const KEYS_EVERY: Duration = Duration::from_millis(30);
/// Ticks of `KEYS_EVERY` between two looks at the frontmost app (~240 ms):
/// often enough that the panels follow a switch away without a visible lag.
const FRONTMOST_EVERY: u32 = 8;

/// Follows the frontmost app and the keys for the app's life.
pub(super) fn watch(app: &AppHandle) {
    let mut held = false;
    let mut marking = false;
    let mut flashing = false;
    let mut flash_keys = Vec::new();
    let mut tick: u32 = 0;
    loop {
        tick = tick.wrapping_add(1);
        if tick.is_multiple_of(FRONTMOST_EVERY) {
            flash_keys = read_flash_keys(app);
            let handle = app.clone();
            let _ = app.run_on_main_thread(move || {
                let front = platform::game_frontmost();
                let overlay = handle.state::<SharedOverlay>().inner().clone();
                if overlay.set_game_frontmost(front) {
                    tracing::info!(front, "the game's frontmost state changed");
                }
                if front {
                    locate_game(&handle);
                }
                // Also picks up a death, a respawn and the game's end.
                apply_now(&handle);
            });
        }

        // The keys only mean something over the game.
        let overlay = app.state::<SharedOverlay>().inner().clone();
        let front = overlay.game_frontmost.load(Ordering::SeqCst);
        let down = front && platform::keys::shortcut_down();
        if down && !held {
            let hidden = overlay.toggle_hidden();
            tracing::info!(hidden, "overlay shortcut");
            apply(app);
        }
        held = down;
        // Only the keys the panels' chords and the mark key name: a few
        // reads per tick. The mark key only while a game records.
        let recorder = app.try_state::<SharedRecorder>().map(|r| r.inner().clone());
        let mark_key = recorder.as_ref().and_then(|recorder| recorder.mark_key());
        let keys = if front {
            let mut named = overlay.settings().chord_keys();
            named.extend(mark_key.and_then(|chord| chord.key));
            named.extend(flash_keys.iter().copied());
            platform::keys::read(&named)
        } else {
            KeysDown::default()
        };
        if overlay.read_keys(&keys) {
            apply(app);
        }
        let down = mark_key.is_some_and(|chord| chord.is_down(&keys));
        if let (true, false, Some(recorder)) = (down, marking, recorder) {
            // Off this loop: the mark is written to disk, then confirmed.
            let handle = app.clone();
            std::thread::spawn(move || {
                if let Some(length) = recorder.mark() {
                    crate::overlay::confirm(&handle, length.saved());
                }
            });
        }
        marking = down;
        let down = flash_keys.iter().any(|key| keys.keys.contains(key));
        if let (true, false, Some(recorder)) = (down, flashing, app.try_state::<SharedRecorder>()) {
            let recorder = recorder.inner().clone();
            std::thread::spawn(move || recorder.flash());
        }
        flashing = down;
        std::thread::sleep(KEYS_EVERY);
    }
}

/// The keys that cast the player's Flash: the summoner spell slot the
/// game's feed shows Flash in, through the player's binds. None unless a game
/// records with the Flash plays chosen, or without Flash.
fn read_flash_keys(app: &AppHandle) -> Vec<shell_state::keys::KeyCode> {
    let reads = app
        .try_state::<SharedRecorder>()
        .is_some_and(|recorder| recorder.reads_flash());
    if !reads {
        return Vec::new();
    }
    let slot = app.try_state::<crate::game::SharedGame>().and_then(|game| {
        let feed = game.lock().expect("game mutex poisoned");
        let me = feed.current()?.players.iter().find(|player| player.is_me)?;
        me.spells
            .iter()
            .position(|spell| spell.key == "SummonerFlash")
    });
    match slot.and_then(|slot| u8::try_from(slot + 1).ok()) {
        Some(slot) => app.state::<SharedOverlay>().summoner_spell_keys(slot),
        None => Vec::new(),
    }
}
