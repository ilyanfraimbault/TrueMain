//! The commands the webviews call to read and change the overlay: its
//! settings, the triggers' checks, the client's binds and HUD, the preview
//! and each panel's measured size.

use std::sync::atomic::Ordering;
use std::time::Instant;

use shell_state::keys::GameBinds;
use shell_state::overlay::{OverlayPanel, OverlaySettings, PanelTrigger};
use tauri::{AppHandle, Manager, State};

use super::{
    apply, read_hud, rebuild, Overlay, OverlayView, OverlayViewChanged, SharedOverlay,
    TriggerCheck, CONFIRMATION_SLUG,
};
use crate::client::SharedClient;
use crate::contract::CommandError;
use crate::recording::SharedRecorder;

fn publish(app: &AppHandle, overlay: &Overlay) -> OverlayView {
    let view = overlay.view();
    crate::contract::emit(app, OverlayViewChanged(view.clone()));
    rebuild(app);
    view
}

#[tauri::command]
#[specta::specta]
pub fn overlay_view(overlay: State<'_, SharedOverlay>) -> OverlayView {
    overlay.view()
}

/// The mark key's chord, which no panel may have.
fn mark_key(app: &AppHandle) -> Option<shell_state::keys::Chord> {
    app.try_state::<SharedRecorder>()?.settings().mark_key
}

/// Replace the settings. Read leniently, like the file: a value out of range
/// falls back alone — a panel on the mark key's chord too — and the answer is
/// what was kept.
#[tauri::command]
#[specta::specta]
pub fn set_overlay_settings(
    app: AppHandle,
    overlay: State<'_, SharedOverlay>,
    settings: crate::contract::Loose<OverlaySettings>,
) -> Result<OverlayView, CommandError> {
    let settings = OverlaySettings::from_app(&settings.json());
    let settings = match mark_key(&app) {
        Some(chord) => settings.freeing(&chord),
        None => settings,
    };
    overlay.replace_settings(settings)?;
    Ok(publish(&app, &overlay))
}

/// Whether `trigger` can be `panel`'s, and how its chord reads, before the
/// page saves it: the page shows the refusal by the field that recorded it.
#[tauri::command]
#[specta::specta]
pub fn overlay_check_trigger(
    app: AppHandle,
    overlay: State<'_, SharedOverlay>,
    panel: OverlayPanel,
    trigger: crate::contract::Loose<PanelTrigger>,
) -> Result<TriggerCheck, CommandError> {
    let trigger: PanelTrigger =
        serde_json::from_value(trigger.into_value()).map_err(|_| "a key this app does not know")?;
    let refusal = overlay
        .settings()
        .refusal_beside(panel, &trigger, mark_key(&app));
    Ok(TriggerCheck {
        refusal,
        chord: trigger.chord().map(|chord| overlay.chord_view(&chord)),
    })
}

/// Read the player's League keybindings from the client, for the chords'
/// warnings, and their HUD settings, for the plates the Overlay page draws.
/// Without a client, or with an answer this build cannot read, Riot's defaults
/// stay.
#[tauri::command]
#[specta::specta]
pub async fn overlay_read_binds(
    app: AppHandle,
    overlay: State<'_, SharedOverlay>,
    client: State<'_, SharedClient>,
) -> Result<OverlayView, CommandError> {
    read_hud(&overlay, &client).await;
    if let Some(client) = client.current() {
        match client.input_settings().await {
            Ok(body) => match GameBinds::from_input_settings(&body) {
                Some(binds) => *overlay.binds.lock().expect("overlay binds poisoned") = binds,
                None => tracing::warn!("the client's input settings are not in a known shape"),
            },
            Err(error) => tracing::debug!(%error, "no input settings from the client"),
        }
    }
    Ok(publish(&app, &overlay))
}

/// Show the panels on screen to place them, or stop. Ending the preview saves
/// where they were dragged.
#[tauri::command]
#[specta::specta]
pub fn overlay_preview(
    app: AppHandle,
    overlay: State<'_, SharedOverlay>,
    on: bool,
) -> Result<OverlayView, CommandError> {
    let was = overlay.preview.swap(on, Ordering::SeqCst);
    if was && !on {
        overlay.replace_settings(overlay.settings())?;
    }
    Ok(publish(&app, &overlay))
}

/// A panel page's measured size, in points. Its window takes it, so the
/// panel never covers more of the game than its content.
#[tauri::command]
#[specta::specta]
pub fn overlay_fit(
    app: AppHandle,
    overlay: State<'_, SharedOverlay>,
    panel: String,
    width: f64,
    height: f64,
) {
    if !(width.is_finite() && height.is_finite()) || width < 1.0 || height < 1.0 {
        return;
    }
    if panel == CONFIRMATION_SLUG {
        *overlay
            .confirmation_size
            .lock()
            .expect("overlay confirmation poisoned") = (width.ceil(), height.ceil());
        apply(&app);
        return;
    }
    let Some(panel) = OverlayPanel::from_slug(&panel) else {
        return;
    };
    overlay
        .sizes
        .lock()
        .expect("overlay sizes poisoned")
        .insert(panel, (width.ceil(), height.ceil()));
    apply(&app);
}

/// What the confirmation's page shows when it opens: the text of the press
/// that built its window, emitted before the page listened.
#[tauri::command]
#[specta::specta]
pub fn overlay_confirmation(overlay: State<'_, SharedOverlay>) -> Option<String> {
    overlay.confirmation(Instant::now())
}
