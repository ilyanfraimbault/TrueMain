//! The Recordings page's and its editor's commands. Each id the webview sends
//! is checked to name a folder of ours (`game_recording::store::is_id`), and
//! the files they touch are only those the store wrote.

use std::path::{Path, PathBuf};

use game_recording::clips::clean_title;
use game_recording::{auto_clips, AutoClip, RecordingSettings, StoredClip, StoredRecording};
use shell_state::keys::Chord;
use tauri::{AppHandle, State};

use crate::contract::{CommandError, Loose};
use crate::overlay::{SharedOverlay, TriggerCheck};
use crate::telemetry::{self, Feature};

use super::cut::cut_clip;
use super::views::{ClipView, GameView, LibraryView, SettingsView, WinProbabilityView};
use super::{emit_library, emit_status, RecordingStatusView, SharedRecorder};

fn settings_view(recorder: &SharedRecorder, overlay: &SharedOverlay) -> SettingsView {
    let settings = recorder.settings();
    let mark_key = settings.mark_key.map(|chord| overlay.chord_view(&chord));
    SettingsView::new(settings, recorder.folder(), mark_key)
}

#[tauri::command]
#[specta::specta]
pub fn recording_settings(
    recorder: State<'_, SharedRecorder>,
    overlay: State<'_, SharedOverlay>,
) -> SettingsView {
    settings_view(&recorder, &overlay)
}

fn mark_key_refusal(chord: &Chord, overlay: &SharedOverlay) -> Option<String> {
    overlay.settings().mark_key_refusal(chord)
}

/// Whether `chord` can be the mark key, and how it reads, before the page
/// saves it — the overlay's `overlay_check_trigger` for the mark key.
#[tauri::command]
#[specta::specta]
pub fn recording_check_mark_key(
    overlay: State<'_, SharedOverlay>,
    chord: Loose<Chord>,
) -> Result<TriggerCheck, CommandError> {
    let chord: Chord =
        serde_json::from_value(chord.into_value()).map_err(|_| "a key this app does not know")?;
    Ok(TriggerCheck {
        refusal: mark_key_refusal(&chord, &overlay),
        chord: Some(overlay.chord_view(&chord)),
    })
}

/// Replace the settings. Read leniently, like the file: a value out of range
/// falls back alone. A smaller budget applies at once. A mark key that is a
/// panel's chord is refused with the reason, as the page's check words it.
#[tauri::command]
#[specta::specta]
pub fn set_recording_settings(
    app: AppHandle,
    recorder: State<'_, SharedRecorder>,
    overlay: State<'_, SharedOverlay>,
    settings: Loose<RecordingSettings>,
) -> Result<SettingsView, CommandError> {
    let settings = RecordingSettings::from_json(&settings.json());
    if let Some(reason) = settings
        .mark_key
        .and_then(|chord| mark_key_refusal(&chord, &overlay))
    {
        return Err(reason.into());
    }
    recorder.replace_settings(settings)?;
    let protect = recorder
        .activity()
        .folder()
        .map(|id| recorder.folder().join(id));
    let pruned = recorder
        .store()
        .prune(recorder.games_budget(), protect.as_deref())?;
    if !pruned.is_empty() {
        tracing::info!(
            count = pruned.len(),
            "recordings deleted to fit the new budget"
        );
    }
    emit_library(&app);
    Ok(settings_view(&recorder, &overlay))
}

#[tauri::command]
#[specta::specta]
pub async fn recording_status(
    recorder: State<'_, SharedRecorder>,
) -> Result<RecordingStatusView, CommandError> {
    let recorder = recorder.inner().clone();
    Ok(tokio::task::spawn_blocking(move || recorder.status()).await?)
}

#[tauri::command]
#[specta::specta]
pub async fn request_capture_permission(
    app: AppHandle,
    recorder: State<'_, SharedRecorder>,
) -> Result<RecordingStatusView, CommandError> {
    let recorder = recorder.inner().clone();
    let status = tokio::task::spawn_blocking(move || {
        recorder.request_permission()?;
        Ok::<_, String>((recorder.status(), recorder))
    })
    .await??;
    emit_status(&app, &status.1);
    Ok(status.0)
}

fn recordings(recorder: &SharedRecorder) -> Result<Vec<StoredRecording>, CommandError> {
    Ok(recorder.store().list()?)
}

fn library(recorder: &SharedRecorder) -> Result<LibraryView, CommandError> {
    Ok(LibraryView::new(
        &recordings(recorder)?,
        &recorder.clips(),
        &recorder.activity(),
        recorder.settings().budget_bytes,
        recorder.folder(),
    )?)
}

#[tauri::command]
#[specta::specta]
pub async fn recording_library(
    recorder: State<'_, SharedRecorder>,
) -> Result<LibraryView, CommandError> {
    let recorder = recorder.inner().clone();
    tokio::task::spawn_blocking(move || library(&recorder)).await?
}

fn find(recorder: &SharedRecorder, id: &str) -> Result<StoredRecording, CommandError> {
    recordings(recorder)?
        .into_iter()
        .find(|recording| recording.dir.id() == id)
        .ok_or_else(|| "this recording is no longer on disk".into())
}

/// The editor's win-probability curve data, read apart from the library since
/// only the editor needs it. `None` for a recording that has none.
#[tauri::command]
#[specta::specta]
pub fn recording_win_probability(
    recorder: State<'_, SharedRecorder>,
    id: String,
) -> Result<Option<WinProbabilityView>, CommandError> {
    let recording = find(&recorder, &id)?;
    Ok(WinProbabilityView::new(&recording))
}

/// The automatic clips of the plays the player chose in the settings, for the
/// editor to propose. None until the game is final: its timeline places them.
#[tauri::command]
#[specta::specta]
pub fn recording_ready_clips(
    recorder: State<'_, SharedRecorder>,
    id: String,
) -> Result<Vec<AutoClip>, CommandError> {
    let recording = find(&recorder, &id)?;
    if !GameView::new(&recording, &recorder.activity()).is_ready() {
        return Ok(Vec::new());
    }
    Ok(auto_clips(&recording.meta, &recorder.settings().auto_clips))
}

/// Give a full game back to the budget. Games were once kept by hand, exempt
/// from it: this is the way out of that, and there is no way in.
#[tauri::command]
#[specta::specta]
pub fn recording_release(
    app: AppHandle,
    recorder: State<'_, SharedRecorder>,
    id: String,
) -> Result<GameView, CommandError> {
    let recording = find(&recorder, &id)?;
    let mut meta = recording.dir.read_meta()?;
    meta.pinned = false;
    recording.dir.write_meta(&meta)?;
    emit_library(&app);
    let recording = find(&recorder, &id)?;
    Ok(GameView::new(&recording, &recorder.activity()))
}

/// Delete the full game. Its clips are their own files and stay.
#[tauri::command]
#[specta::specta]
pub fn recording_delete(
    app: AppHandle,
    recorder: State<'_, SharedRecorder>,
    id: String,
) -> Result<(), CommandError> {
    if recorder.activity().records(&id) {
        return Err("this game is still being recorded".into());
    }
    let recording = find(&recorder, &id)?;
    recording.dir.delete()?;
    telemetry::feature(&app, Feature::RecordingDeleted);
    emit_library(&app);
    Ok(())
}

pub(super) fn find_clip(recorder: &SharedRecorder, id: &str) -> Result<StoredClip, CommandError> {
    let dir = recorder
        .clips()
        .get(id)
        .ok_or("this clip is no longer on disk")?;
    let meta = dir.read_meta()?;
    let size_bytes = dir.size_bytes();
    Ok(StoredClip {
        dir,
        meta,
        size_bytes,
    })
}

pub(super) fn clip_view(recorder: &SharedRecorder, id: &str) -> Result<ClipView, CommandError> {
    Ok(ClipView::new(
        &find_clip(recorder, id)?,
        &recordings(recorder)?,
    ))
}

/// Cut `start_ms..end_ms` of a recording into its own file, with a thumbnail.
/// With `replaces`, the range is a saved clip's, adjusted in the editor (a
/// marked moment's, most often): the new cut takes its favourite and the old
/// clip goes once the new one is written. A clip published on YouTube is not
/// replaced — its link is the video's, not the new cut's.
#[tauri::command]
#[specta::specta]
pub async fn clip_save(
    app: AppHandle,
    recorder: State<'_, SharedRecorder>,
    recording_id: String,
    start_ms: u64,
    end_ms: u64,
    title: String,
    replaces: Option<String>,
) -> Result<ClipView, CommandError> {
    let recorder = recorder.inner().clone();
    let helper = recorder
        .helper()
        .map(Path::to_path_buf)
        .ok_or("clips are not available on this platform yet")?;
    let view = tokio::task::spawn_blocking(move || {
        let recording = find(&recorder, &recording_id)?;
        let replaced = replaces
            .map(|id| find_clip(&recorder, &id))
            .transpose()?
            .filter(|old| old.meta.recording_id.as_deref() == Some(recording_id.as_str()));
        if replaced
            .as_ref()
            .is_some_and(|old| old.meta.youtube_url.is_some())
        {
            return Err("a clip published on YouTube keeps its range".into());
        }
        // An automatic clip added as it was proposed keeps what it is.
        let ready = auto_clips(&recording.meta, &recorder.settings().auto_clips)
            .into_iter()
            .find(|clip| (clip.start_ms, clip.end_ms) == (start_ms, end_ms));
        let id = cut_clip(
            &recorder,
            &helper,
            &recording.dir,
            &recording.meta,
            (start_ms, end_ms),
            &title,
            ready.as_ref(),
        )?;
        if let Some(old) = replaced {
            if old.meta.favorite {
                let clip = find_clip(&recorder, &id)?;
                let mut meta = clip.meta;
                meta.favorite = true;
                clip.dir.write_meta(&meta)?;
            }
            if let Err(error) = old.dir.delete() {
                tracing::warn!(%error, "the adjusted clip's previous cut stays");
            }
        }
        clip_view(&recorder, &id)
    })
    .await??;
    telemetry::feature(&app, Feature::ClipSaved);
    emit_library(&app);
    Ok(view)
}

#[tauri::command]
#[specta::specta]
pub fn clip_update(
    app: AppHandle,
    recorder: State<'_, SharedRecorder>,
    id: String,
    title: Option<String>,
    favorite: Option<bool>,
) -> Result<ClipView, CommandError> {
    let clip = find_clip(&recorder, &id)?;
    let mut meta = clip.meta;
    if let Some(title) = title {
        meta.title = clean_title(&title);
    }
    if let Some(favorite) = favorite {
        meta.favorite = favorite;
    }
    clip.dir.write_meta(&meta)?;
    emit_library(&app);
    clip_view(&recorder, &id)
}

#[tauri::command]
#[specta::specta]
pub fn clip_delete(
    app: AppHandle,
    recorder: State<'_, SharedRecorder>,
    id: String,
) -> Result<(), CommandError> {
    find_clip(&recorder, &id)?.dir.delete()?;
    emit_library(&app);
    Ok(())
}

/// Show a file of the recordings folder in Finder / Explorer.
#[tauri::command]
#[specta::specta]
pub fn reveal_recording_file(
    recorder: State<'_, SharedRecorder>,
    path: PathBuf,
) -> Result<(), CommandError> {
    // The folder exists once a game was recorded; before that, showing it
    // creates it rather than failing.
    let folder = recorder.folder();
    std::fs::create_dir_all(&folder)?;
    let folder = folder.canonicalize()?;
    let path = path.canonicalize()?;
    if !path.starts_with(&folder) {
        return Err("only the recordings folder can be shown".into());
    }
    Ok(reveal(&path)?)
}

#[cfg(target_os = "macos")]
fn reveal(path: &Path) -> std::io::Result<()> {
    std::process::Command::new("open")
        .arg("-R")
        .arg(path)
        .spawn()
        .map(|_| ())
}

#[cfg(target_os = "windows")]
fn reveal(path: &Path) -> std::io::Result<()> {
    let mut select = std::ffi::OsString::from("/select,");
    select.push(path);
    std::process::Command::new("explorer")
        .arg(select)
        .spawn()
        .map(|_| ())
}

#[cfg(not(any(target_os = "macos", target_os = "windows")))]
fn reveal(path: &Path) -> std::io::Result<()> {
    let folder = if path.is_dir() {
        path
    } else {
        path.parent().unwrap_or(path)
    };
    std::process::Command::new("xdg-open")
        .arg(folder)
        .spawn()
        .map(|_| ())
}
