//! What brings a panel on screen besides its own moment: its trigger, the
//! chords a trigger may not take, and the keys the shell's watch reads for
//! them.

use serde::{Deserialize, Serialize};

use super::{OverlayPanel, OverlaySettings};
use crate::keys::{Chord, KeysDown};

/// What brings a panel on screen during a game, on top of its own moment
/// (the next item's `OverlayShow`) and the global hide shortcut.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize, specta::Type)]
#[serde(tag = "kind", rename_all = "camelCase")]
pub enum PanelTrigger {
    /// For the whole game.
    Always,
    /// Only while the chord is held.
    WhileHeld { chord: Chord },
    /// Each press of the chord shows or hides the panel, for this game: each
    /// game starts from `start_shown`.
    Toggle {
        chord: Chord,
        #[serde(rename = "startShown")]
        start_shown: bool,
    },
}

impl PanelTrigger {
    /// Before triggers existed, the item value showed while TAB was held and
    /// the others always: each panel's default is that. The lane gold sits on
    /// the scoreboard, so it is there exactly while TAB is.
    pub fn default_for(panel: OverlayPanel) -> Self {
        if panel.with_scoreboard() {
            PanelTrigger::WhileHeld { chord: Chord::TAB }
        } else {
            PanelTrigger::Always
        }
    }

    /// TAB alone, held: the scoreboard's own moment.
    pub fn is_scoreboard(&self) -> bool {
        *self == PanelTrigger::WhileHeld { chord: Chord::TAB }
    }

    pub fn chord(&self) -> Option<Chord> {
        match self {
            PanelTrigger::Always => None,
            PanelTrigger::WhileHeld { chord } | PanelTrigger::Toggle { chord, .. } => Some(*chord),
        }
    }
}

/// One flag per panel.
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub struct PanelFlags([bool; 6]);

impl PanelFlags {
    pub fn get(&self, panel: OverlayPanel) -> bool {
        self.0[panel.index()]
    }

    pub fn set(&mut self, panel: OverlayPanel, on: bool) {
        self.0[panel.index()] = on;
    }
}

impl OverlaySettings {
    /// Why `trigger` cannot be `panel`'s: a chord refused on its own
    /// (`Chord::refusal`), or one another panel already uses — except TAB
    /// held, which the scoreboard's two panels share.
    pub fn refusal(&self, panel: OverlayPanel, trigger: &PanelTrigger) -> Option<String> {
        let chord = trigger.chord()?;
        let tab_alone =
            panel.with_scoreboard() && matches!(trigger, PanelTrigger::WhileHeld { .. });
        if let Some(reason) = chord.refusal(tab_alone) {
            return Some(reason.to_string());
        }
        OverlayPanel::ALL
            .into_iter()
            .filter(|other| *other != panel)
            .filter(|other| self.panel(*other).trigger.chord() == Some(chord))
            .find(|other| {
                let shared = other.with_scoreboard()
                    && trigger.is_scoreboard()
                    && self.panel(*other).trigger.is_scoreboard();
                !shared
            })
            .map(|other| format!("Already the shortcut of {}.", other.name()))
    }

    /// The panel `chord` brings on screen, if one does: the mark key
    /// may not be a panel's chord too.
    /// Why `trigger` cannot be `panel`'s, the recording's mark key
    /// (`mark_key`) counted: no panel may share it.
    pub fn refusal_beside(
        &self,
        panel: OverlayPanel,
        trigger: &PanelTrigger,
        mark_key: Option<Chord>,
    ) -> Option<String> {
        self.refusal(panel, trigger).or_else(|| {
            let marks = trigger.chord().is_some() && trigger.chord() == mark_key;
            marks.then(|| "Already the key that marks a moment while a game records.".to_string())
        })
    }

    /// Why `chord` cannot be the recording's mark key: refused on its own,
    /// like a panel's, or a panel's chord already.
    pub fn mark_key_refusal(&self, chord: &Chord) -> Option<String> {
        if let Some(reason) = chord.refusal(false) {
            return Some(reason.to_string());
        }
        self.panel_on(chord)
            .map(|panel| format!("Already the shortcut of {}.", panel.name()))
    }

    pub fn panel_on(&self, chord: &Chord) -> Option<OverlayPanel> {
        OverlayPanel::ALL
            .into_iter()
            .find(|panel| self.panel(*panel).trigger.chord().as_ref() == Some(chord))
    }

    /// The settings with every panel on `chord` back to its default trigger:
    /// the chord is the mark key's.
    pub fn freeing(mut self, chord: &Chord) -> Self {
        while let Some(panel) = self.panel_on(chord) {
            self.panel_mut(panel).trigger = PanelTrigger::default_for(panel);
            if self.panel(panel).trigger.chord().as_ref() == Some(chord) {
                self.panel_mut(panel).trigger = PanelTrigger::Always;
            }
        }
        self
    }

    /// The keys the panels' chords name, for the shell to read and no other.
    pub fn chord_keys(&self) -> Vec<crate::keys::KeyCode> {
        let mut keys: Vec<_> = OverlayPanel::ALL
            .into_iter()
            .filter_map(|panel| self.panel(panel).trigger.chord()?.key)
            .collect();
        keys.sort_unstable();
        keys.dedup();
        keys
    }

    /// The panels whose trigger starts shown, a game's first toggle state.
    pub fn toggles_at_start(&self) -> PanelFlags {
        let mut flags = PanelFlags::default();
        for panel in OverlayPanel::ALL {
            if let PanelTrigger::Toggle { start_shown, .. } = self.panel(panel).trigger {
                flags.set(panel, start_shown);
            }
        }
        flags
    }
}

/// The panels' chords as the keyboard holds them, read on every tick of the
/// shell's watch: which are held, and what each toggle's presses left.
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub struct PanelKeys {
    held: PanelFlags,
    /// `None` until a toggle is pressed this game: each starts from its default.
    toggled: Option<PanelFlags>,
}

impl PanelKeys {
    /// One read of the keyboard — empty while the game is not frontmost, so
    /// nothing reacts there. True when a panel's visibility may have changed.
    pub fn read(&mut self, settings: &OverlaySettings, keys: &KeysDown) -> bool {
        let mut held = PanelFlags::default();
        let mut changed = false;
        for panel in OverlayPanel::ALL {
            let trigger = settings.panel(panel).trigger;
            let down = trigger.chord().is_some_and(|chord| chord.is_down(keys));
            held.set(panel, down);
            match trigger {
                PanelTrigger::Always => {}
                PanelTrigger::WhileHeld { .. } => changed |= down != self.held.get(panel),
                PanelTrigger::Toggle { .. } => {
                    if down && !self.held.get(panel) {
                        let mut toggled = self.toggled(settings);
                        toggled.set(panel, !toggled.get(panel));
                        self.toggled = Some(toggled);
                        changed = true;
                    }
                }
            }
        }
        self.held = held;
        changed
    }

    pub fn held(&self) -> PanelFlags {
        self.held
    }

    pub fn toggled(&self, settings: &OverlaySettings) -> PanelFlags {
        self.toggled.unwrap_or_else(|| settings.toggles_at_start())
    }

    /// The game ended: the next starts from each toggle's default.
    pub fn reset_toggles(&mut self) {
        self.toggled = None;
    }
}
