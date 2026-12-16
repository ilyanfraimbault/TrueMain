//! The game's own keybindings, read from the client or Riot's defaults, so a
//! chord the game also uses comes with a warning.

use std::collections::BTreeMap;

use serde_json::Value;

use crate::{Chord, KeyCode};

/// One of the game's keybindings: a key with its modifiers, and what it does.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct GameBind {
    pub alt: bool,
    pub shift: bool,
    pub ctrl: bool,
    pub key: KeyCode,
    /// The game's name for the action (`evtCastSpell1`).
    pub event: String,
}

/// The player's League keybindings, read from the client
/// (`/lol-game-settings/v1/input-settings`: sections of `evtName → "[Ctrl][q],[F5]"`),
/// or Riot's defaults when the client is not there to ask.
#[derive(Debug, Clone, Default, PartialEq, Eq)]
pub struct GameBinds {
    pub binds: Vec<GameBind>,
    /// Read from the player's own settings rather than Riot's defaults.
    pub own: bool,
}

/// Riot's default keybindings for the keys a chord would use, the fallback
/// when the client cannot be read. Not every bind: those of keys the
/// picker could offer.
const DEFAULT_BINDS: &[(&str, &str)] = &[
    ("evtCastSpell1", "[q]"),
    ("evtCastSpell2", "[w]"),
    ("evtCastSpell3", "[e]"),
    ("evtCastSpell4", "[r]"),
    ("evtCastAvatarSpell1", "[d]"),
    ("evtCastAvatarSpell2", "[f]"),
    ("evtLevelSpell1", "[Ctrl][q]"),
    ("evtLevelSpell2", "[Ctrl][w]"),
    ("evtLevelSpell3", "[Ctrl][e]"),
    ("evtLevelSpell4", "[Ctrl][r]"),
    ("evtSelfCastSpell1", "[Alt][q]"),
    ("evtSelfCastSpell2", "[Alt][w]"),
    ("evtSelfCastSpell3", "[Alt][e]"),
    ("evtSelfCastSpell4", "[Alt][r]"),
    ("evtUseItem1", "[1]"),
    ("evtUseItem2", "[2]"),
    ("evtUseItem3", "[3]"),
    ("evtUseVisionItem", "[4]"),
    ("evtUseItem4", "[5]"),
    ("evtUseItem5", "[6]"),
    ("evtUseItem6", "[7]"),
    ("evtUseItem7", "[b]"),
    ("evtOpenShop", "[p]"),
    ("evtShowScoreBoard", "[Tab]"),
    ("evtCameraLockToggle", "[y]"),
    ("evtCameraSnap", "[Space]"),
    ("evtPlayerAttackMove", "[a]"),
    ("evtPlayerStopPosition", "[s]"),
    ("evtPlayerHoldPosition", "[h]"),
    ("evtShowCharacterMenu", "[c]"),
    ("evtChampionOnly", "[`]"),
    ("evtSelectSelf", "[F1]"),
    ("evtSelectAlly1", "[F2]"),
    ("evtSelectAlly2", "[F3]"),
    ("evtSelectAlly3", "[F4]"),
    ("evtSelectAlly4", "[F5]"),
    ("evtEmoteJoke", "[Ctrl][1]"),
    ("evtEmoteTaunt", "[Ctrl][2]"),
    ("evtEmoteDance", "[Ctrl][3]"),
    ("evtEmoteLaugh", "[Ctrl][4]"),
    ("evtEmoteToggle", "[Ctrl][5]"),
    ("evtRadialEmoteOpen", "[t]"),
    ("evtChatHistory", "[z]"),
    ("evtToggleFPSAndLatency", "[Ctrl][f]"),
];

impl GameBinds {
    /// Riot's defaults.
    pub fn defaults() -> Self {
        let mut binds = Vec::new();
        for (event, value) in DEFAULT_BINDS {
            binds.extend(parse_binds(event, value));
        }
        Self { binds, own: false }
    }

    /// The client's `input-settings` answer. An event the player left at its
    /// default is absent from it, so the defaults fill in what is not set;
    /// `None` if the answer is not that shape.
    pub fn from_input_settings(body: &str) -> Option<Self> {
        let Ok(Value::Object(sections)) = serde_json::from_str::<Value>(body) else {
            return None;
        };
        let mut set: BTreeMap<String, String> = DEFAULT_BINDS
            .iter()
            .map(|(event, value)| (event.to_string(), value.to_string()))
            .collect();
        for section in sections.values() {
            let Value::Object(events) = section else {
                continue;
            };
            for (event, value) in events {
                if let Value::String(value) = value {
                    set.insert(event.clone(), value.clone());
                }
            }
        }
        let binds = set
            .iter()
            .flat_map(|(event, value)| parse_binds(event, value))
            .collect();
        Some(Self { binds, own: true })
    }

    /// The keys that cast the summoner spell in `slot` (1 for D, 2 for F by
    /// default), whatever the cast mode the player bound them to
    /// (`evtCastAvatarSpell1`, `evtSmartCastAvatarSpell1`, …), modifiers
    /// aside: the Flash plays read them.
    pub fn summoner_spell_keys(&self, slot: u8) -> Vec<KeyCode> {
        let suffix = format!("CastAvatarSpell{slot}");
        let mut keys: Vec<KeyCode> = self
            .binds
            .iter()
            .filter(|bind| bind.event.starts_with("evt") && bind.event.ends_with(&suffix))
            .map(|bind| bind.key)
            .collect();
        keys.sort();
        keys.dedup();
        keys
    }

    /// What pressing `chord` also does in game, if anything: the game sees its
    /// key with its modifiers (TAB is no modifier to it, so Tab+Q casts Q).
    pub fn conflict(&self, chord: &Chord) -> Option<String> {
        let key = chord.key?;
        let bind = self.binds.iter().find(|bind| {
            bind.key == key
                && bind.alt == chord.alt
                && bind.shift == chord.shift
                && bind.ctrl == chord.ctrl
        })?;
        Some(format!(
            "{} in game: the shortcut will also {}.",
            capitalise(&action(&bind.event)),
            action(&bind.event)
        ))
    }
}

/// `[Ctrl][q],[F5]` → one bind per alternative. `[<Unbound>]` and keys no
/// chord can use are skipped.
fn parse_binds(event: &str, value: &str) -> Vec<GameBind> {
    value
        .split(',')
        .filter_map(|alternative| {
            let mut bind = GameBind {
                alt: false,
                shift: false,
                ctrl: false,
                key: KeyCode::Space,
                event: event.to_string(),
            };
            let mut key = None;
            for token in alternative
                .trim()
                .trim_start_matches('[')
                .trim_end_matches(']')
                .split("][")
            {
                match token.to_ascii_lowercase().as_str() {
                    "alt" => bind.alt = true,
                    "shift" => bind.shift = true,
                    "ctrl" => bind.ctrl = true,
                    other => key = KeyCode::from_bind(other).or(key),
                }
            }
            bind.key = key?;
            Some(bind)
        })
        .collect()
}

/// What a game event does, worded to follow "the shortcut will also".
fn action(event: &str) -> String {
    let slot = |prefix: &str| {
        event
            .strip_prefix(prefix)
            .and_then(|n| n.parse::<u8>().ok())
    };
    let ability = |n: u8| ["Q", "W", "E", "R"].get(usize::from(n.max(1)) - 1).copied();
    if let Some(name) = slot("evtCastSpell").and_then(ability) {
        return format!("cast your {name} ability");
    }
    if let Some(name) = slot("evtSelfCastSpell").and_then(ability) {
        return format!("self-cast your {name} ability");
    }
    if let Some(name) = slot("evtLevelSpell").and_then(ability) {
        return format!("level up your {name} ability");
    }
    if let Some(n) = slot("evtCastAvatarSpell") {
        return format!("cast your summoner spell {n}");
    }
    if event == "evtUseItem7" {
        return "recall".to_string();
    }
    if let Some(n) = slot("evtUseItem") {
        return format!("use your item {n}");
    }
    match event {
        "evtUseVisionItem" => "use your trinket",
        "evtOpenShop" => "open the shop",
        "evtShowScoreBoard" => "open the scoreboard",
        "evtCameraLockToggle" => "lock or unlock the camera",
        "evtCameraSnap" => "center the camera",
        "evtPlayerAttackMove" => "attack-move",
        "evtPlayerStopPosition" => "stop your champion",
        "evtPlayerHoldPosition" => "hold your position",
        "evtShowCharacterMenu" => "open your stats",
        "evtChampionOnly" => "target champions only",
        "evtSelectSelf" => "center the camera on you",
        "evtRadialEmoteOpen" => "open the emote wheel",
        "evtChatHistory" => "show the chat history",
        "evtToggleFPSAndLatency" => "show FPS and latency",
        _ if event.starts_with("evtSelectAlly") => "center the camera on an ally",
        _ if event.starts_with("evtEmote") => "play an emote",
        _ => "trigger a game bind",
    }
    .to_string()
}

fn capitalise(text: &str) -> String {
    let mut chars = text.chars();
    match chars.next() {
        Some(first) => first.to_uppercase().chain(chars).collect(),
        None => String::new(),
    }
}
