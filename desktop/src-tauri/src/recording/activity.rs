//! What the recorder is busy with, and whether it can record at all: the two
//! states the status, the library and the mark and Flash keys all read.

use serde::Serialize;

use super::SharedSession;

/// What the runner is busy with: one state, read by the mark and
/// Flash keys, the status the sidebar shows and the library alike, so none of
/// them can say a game records while another says it is over. Mirrored as
/// `RecordingActivity` in `desktop/app/app/types/recordings.ts`.
#[derive(Clone, Default, Serialize, specta::Type)]
#[serde(tag = "kind", rename_all = "camelCase")]
pub enum Activity {
    #[default]
    Idle,
    /// A game records: the mark and Flash keys write into its session.
    Recording {
        #[serde(rename = "gameId")]
        game_id: i64,
        /// The id of the recording being written.
        #[serde(skip)]
        folder: String,
        #[serde(skip)]
        session: SharedSession,
    },
    /// The game is over: its recording is being stopped, cut and finalised
    /// once the match history has it (highlights not final yet).
    Processing {
        #[serde(rename = "gameId")]
        game_id: i64,
        #[serde(skip)]
        folder: String,
    },
}

impl Activity {
    /// The id of the recording being written or finalised.
    pub fn folder(&self) -> Option<&str> {
        match self {
            Self::Idle => None,
            Self::Recording { folder, .. } | Self::Processing { folder, .. } => Some(folder),
        }
    }

    /// Whether the recording `id` is the one being written right now.
    pub fn records(&self, id: &str) -> bool {
        matches!(self, Self::Recording { folder, .. } if folder == id)
    }

    pub(super) fn session(&self) -> Option<&SharedSession> {
        match self {
            Self::Recording { session, .. } => Some(session),
            _ => None,
        }
    }

    /// The game ended: what was recording is now being processed.
    pub(super) fn finished(self) -> Self {
        match self {
            Self::Recording {
                game_id, folder, ..
            } => Self::Processing { game_id, folder },
            other => other,
        }
    }
}

impl std::fmt::Debug for Activity {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        match self {
            Self::Idle => f.write_str("Idle"),
            Self::Recording {
                game_id, folder, ..
            } => f
                .debug_struct("Recording")
                .field("game_id", game_id)
                .field("folder", folder)
                .finish_non_exhaustive(),
            Self::Processing { game_id, folder } => f
                .debug_struct("Processing")
                .field("game_id", game_id)
                .field("folder", folder)
                .finish(),
        }
    }
}

/// Whether the app can record. Mirrored as `CaptureAvailability`.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, specta::Type)]
#[serde(rename_all = "camelCase")]
pub enum Availability {
    /// The helper is there and Screen Recording is allowed.
    Ready,
    /// Screen Recording is not allowed for the app (macOS).
    Permission,
    /// No capture helper on this platform (Linux), or a Windows too old for
    /// window capture.
    Unsupported,
    /// The helper should be there and is not (a broken install).
    Missing,
}

#[cfg(test)]
mod tests {
    use std::path::PathBuf;
    use std::sync::{Arc, Mutex};

    use capture_helper::HelperCapture;
    use game_recording::Session;

    use super::*;

    fn session() -> SharedSession {
        Arc::new(Mutex::new(Session::new(HelperCapture::new(
            PathBuf::from("helper"),
            None,
            "window".into(),
            false,
        ))))
    }

    fn recording() -> Activity {
        Activity::Recording {
            game_id: 7,
            folder: "game-7".into(),
            session: session(),
        }
    }

    #[test]
    fn only_a_recording_game_has_a_session_for_the_mark_key() {
        assert!(Activity::Idle.session().is_none());
        assert!(recording().session().is_some());
        assert!(recording().finished().session().is_none());
    }

    #[test]
    fn a_finished_recording_is_processed_under_the_same_game_and_folder() {
        let processing = recording().finished();
        assert!(matches!(
            &processing,
            Activity::Processing { game_id: 7, folder } if folder == "game-7"
        ));
        assert_eq!(processing.folder(), Some("game-7"));
        assert!(!processing.records("game-7"), "no longer being written");
        assert!(recording().records("game-7"));
        assert!(!recording().records("game-8"));
    }

    #[test]
    fn finishing_anything_but_a_recording_changes_nothing() {
        assert!(matches!(Activity::Idle.finished(), Activity::Idle));
        assert!(matches!(
            recording().finished().finished(),
            Activity::Processing { game_id: 7, .. }
        ));
        assert_eq!(Activity::Idle.folder(), None);
    }

    #[test]
    fn the_wire_shape_is_the_apps_union() {
        let json = |activity: Activity| serde_json::to_value(activity).expect("serialises");
        assert_eq!(json(Activity::Idle), serde_json::json!({ "kind": "idle" }));
        assert_eq!(
            json(recording()),
            serde_json::json!({ "kind": "recording", "gameId": 7 })
        );
        assert_eq!(
            json(recording().finished()),
            serde_json::json!({ "kind": "processing", "gameId": 7 })
        );
        assert_eq!(
            serde_json::to_value(Availability::Permission).expect("serialises"),
            serde_json::json!("permission")
        );
    }
}
