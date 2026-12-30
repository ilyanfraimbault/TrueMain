//! Cutting a range of a recording into a clip of its own: the editor's
//! "Save" (`clip_save`) and, once a game's video is closed, the moments the
//! player marked with the mark key — each the length chosen before
//! the press, saved like a clip cut by hand, so the disk budget never
//! deletes it.

use std::path::Path;
use std::time::{SystemTime, UNIX_EPOCH};

use capture_helper::media;
use game_recording::{AutoClip, ClipMeta, RecordingDir, RecordingMeta};

use super::Recorder;

/// The thumbnail of a clip is taken this far into it — past the lead-in.
const CLIP_THUMBNAIL_AT_MS: u64 = 3_000;
const THUMBNAIL_WIDTH: u32 = 640;
/// A clip shorter than this is a misclick.
const MIN_CLIP_MS: u64 = 1_000;

pub(super) fn now_ms() -> i64 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map(|d| d.as_millis() as i64)
        .unwrap_or_default()
}

/// Cut `start_ms..end_ms` of the recording in `dir` into its own file, with a
/// thumbnail; the new clip's id. `ready` is the automatic clip of that range,
/// when the player added one: it carries its plays, and its thumbnail is taken
/// at the play. Blocking: it runs the helper.
pub(super) fn cut_clip(
    recorder: &Recorder,
    helper: &Path,
    dir: &RecordingDir,
    recording: &RecordingMeta,
    range: (u64, u64),
    title: &str,
    ready: Option<&AutoClip>,
) -> Result<String, String> {
    let (start_ms, end_ms) = range;
    let end_ms = end_ms.min(recording.duration_ms.unwrap_or(u64::MAX));
    if end_ms < start_ms.saturating_add(MIN_CLIP_MS) {
        return Err("a clip lasts at least a second".to_string());
    }
    let mut meta = ClipMeta::cut_from(recording, &dir.id(), start_ms, end_ms, title, now_ms());
    meta.automatic = ready.map(|clip| clip.kinds.clone()).unwrap_or_default();
    let clip = recorder.clips().create(&meta).map_err(|e| e.to_string())?;
    match media::clip(
        helper,
        &dir.video_path(),
        &clip.video_path(),
        start_ms,
        end_ms,
    ) {
        Ok(duration_ms) => meta.duration_ms = duration_ms,
        Err(error) => {
            let _ = clip.delete();
            return Err(error.0);
        }
    }
    let at = match ready {
        // The play itself, inside the cut as it came out.
        Some(clip) => clip
            .moment_ms
            .saturating_sub(start_ms)
            .min(meta.duration_ms.saturating_sub(MIN_CLIP_MS / 2)),
        None => CLIP_THUMBNAIL_AT_MS.min(meta.duration_ms / 2),
    };
    if let Err(error) = media::thumbnail(
        helper,
        &clip.video_path(),
        &clip.thumbnail_path(),
        at,
        THUMBNAIL_WIDTH,
    ) {
        tracing::warn!(%error, "no thumbnail for the clip");
    }
    if let Err(error) = clip.write_meta(&meta) {
        let _ = clip.delete();
        return Err(error.to_string());
    }
    Ok(clip.id())
}

/// The clips of the moments the player marked in the game recorded in `dir`,
/// once its video is closed: each mark's window (`Mark::window`), titled with
/// the champion and the game clock at the press. A cut that fails costs that mark alone. The
/// number of clips saved. Blocking.
pub(super) fn cut_marks(recorder: &Recorder, helper: &Path, dir: &Path) -> usize {
    let dir = RecordingDir::new(dir.to_path_buf());
    let Ok(meta) = dir.read_meta() else {
        return 0;
    };
    let mut saved = 0;
    for mark in &meta.marks {
        let Some(range) = mark.window(meta.duration_ms) else {
            continue;
        };
        let title = mark.title(meta.anchor.as_ref(), meta.champion_name.as_deref());
        match cut_clip(recorder, helper, &dir, &meta, range, &title, None) {
            Ok(_) => saved += 1,
            Err(error) => {
                tracing::warn!(%error, video_ms = mark.video_ms, "a marked moment was not cut")
            }
        }
    }
    saved
}
