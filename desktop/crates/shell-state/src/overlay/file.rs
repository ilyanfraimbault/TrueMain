//! The settings file: read leniently, field by field, and written versioned.

use std::fs;
use std::io;
use std::path::Path;

use serde::de::DeserializeOwned;
use serde_json::Value;

use super::{
    OverlayAnchor, OverlayPanel, OverlayPoint, OverlaySettings, PanelSettings, PanelTrigger,
    MAX_OPACITY, MAX_SCALE, MIN_OPACITY, MIN_SCALE, SETTINGS_VERSION,
};
use crate::scoreboard::MAX_NUDGE;

impl OverlaySettings {
    /// Read the settings file. A missing or unreadable file is the defaults.
    pub fn load(path: &Path) -> Self {
        fs::read_to_string(path)
            .map(|body| Self::from_json(&body))
            .unwrap_or_default()
    }

    /// Parse the settings file leniently: each field that does not parse, or
    /// is out of range, is that field's default.
    pub fn from_json(body: &str) -> Self {
        let Ok(Value::Object(fields)) = serde_json::from_str::<Value>(body) else {
            return Self::default();
        };
        // Before version 2 a dragged place was the panel's centre: read as
        // version 2 it would land elsewhere, so the panel goes back to its spot.
        let version = parse::<u32>(fields.get("version")).unwrap_or(1);
        let mut settings = Self::from_fields(&fields, version >= 2);
        // Before version 4 there were no plates: they follow the item value,
        // on only if the scoreboard's numbers were.
        if version < 4 {
            settings.lane_gold.enabled = settings.item_value.enabled;
        }
        settings
    }

    /// Parse settings the app sends, as leniently as the file. They are
    /// always this build's format: the app holds what the shell gave it, which
    /// carries no version — only the file does.
    pub fn from_app(body: &str) -> Self {
        let Ok(Value::Object(fields)) = serde_json::from_str::<Value>(body) else {
            return Self::default();
        };
        Self::from_fields(&fields, true)
    }

    fn from_fields(fields: &serde_json::Map<String, Value>, current: bool) -> Self {
        let defaults = Self::default();
        let in_range = |min: f64, max: f64| move |value: &f64| (min..=max).contains(value);
        let panel = |key: &str, fallback: PanelSettings| {
            let field = fields.get(key);
            PanelSettings {
                trigger: parse(field.and_then(|f| f.get("trigger"))).unwrap_or(fallback.trigger),
                enabled: parse(field.and_then(|f| f.get("enabled"))).unwrap_or(fallback.enabled),
                anchor: parse(field.and_then(|f| f.get("anchor"))).unwrap_or(fallback.anchor),
                custom: parse::<OverlayPoint>(field.and_then(|f| f.get("custom"))).filter(
                    |point| {
                        current && (0.0..=1.0).contains(&point.x) && (0.0..=1.0).contains(&point.y)
                    },
                ),
            }
        };

        Self {
            enabled: parse(fields.get("enabled")).unwrap_or(defaults.enabled),
            show: parse(fields.get("show")).unwrap_or(defaults.show),
            scale: parse(fields.get("scale"))
                .filter(in_range(MIN_SCALE, MAX_SCALE))
                .unwrap_or(defaults.scale),
            opacity: parse(fields.get("opacity"))
                .filter(in_range(MIN_OPACITY, MAX_OPACITY))
                .unwrap_or(defaults.opacity),
            next_item: panel("nextItem", defaults.next_item),
            win_probability: panel("winProbability", defaults.win_probability),
            item_value: panel("itemValue", defaults.item_value),
            stats: panel("stats", defaults.stats),
            objectives: panel("objectives", defaults.objectives),
            lane_gold: panel("laneGold", defaults.lane_gold),
            scoreboard_nudge: parse(fields.get("scoreboardNudge"))
                .filter(in_range(-MAX_NUDGE, MAX_NUDGE))
                .unwrap_or(defaults.scoreboard_nudge),
        }
        .with_new_panels_placed(|panel| fields.contains_key(panel.field()))
        .with_valid_triggers()
    }

    /// Each panel the file does not know — it predates the panel — on its
    /// default spot, unless a panel the file places already holds that spot:
    /// then on the first one no panel holds. The objectives' default is the
    /// item value's former one, which a file from before the
    /// objectives still gives the item value.
    fn with_new_panels_placed(mut self, known: impl Fn(OverlayPanel) -> bool) -> Self {
        // The lane gold sits on the scoreboard, never on an anchor: it holds no spot.
        let anchored = |panel: OverlayPanel| panel != OverlayPanel::LaneGold;
        for panel in OverlayPanel::ALL
            .into_iter()
            .filter(|panel| anchored(*panel) && !known(*panel))
        {
            let held = |anchor: OverlayAnchor| {
                OverlayPanel::ALL
                    .into_iter()
                    .filter(|p| anchored(*p))
                    .any(|other| {
                        let settings = self.panel(other);
                        other != panel && settings.custom.is_none() && settings.anchor == anchor
                    })
            };
            if !held(self.panel(panel).anchor) {
                continue;
            }
            if let Some(free) = OverlayAnchor::ALL.into_iter().find(|anchor| !held(*anchor)) {
                self.panel_mut(panel).anchor = free;
            }
        }
        self
    }

    /// Each refused trigger back to its panel's default, in panel order: of
    /// two panels on one chord, the first keeps it.
    fn with_valid_triggers(mut self) -> Self {
        for panel in OverlayPanel::ALL {
            let trigger = self.panel(panel).trigger;
            let mut earlier = self;
            for later in OverlayPanel::ALL
                .into_iter()
                .skip_while(|p| *p != panel)
                .skip(1)
            {
                earlier.panel_mut(later).trigger = PanelTrigger::Always;
            }
            if earlier.refusal(panel, &trigger).is_some() {
                self.panel_mut(panel).trigger = PanelTrigger::default_for(panel);
            }
        }
        self
    }

    /// Write the settings, versioned, through a temporary file so a crash
    /// mid-write never leaves half a file behind.
    pub fn save(&self, path: &Path) -> io::Result<()> {
        let mut value = serde_json::to_value(self).map_err(io::Error::other)?;
        value["version"] = SETTINGS_VERSION.into();
        crate::files::write_json_atomic(path, &value)
    }
}

fn parse<T: DeserializeOwned>(value: Option<&Value>) -> Option<T> {
    value.and_then(|value| serde_json::from_value(value.clone()).ok())
}
