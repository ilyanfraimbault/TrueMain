//! What the usage counts record beyond page views: the features, each sent
//! under a key the API's catalog lists.

/// What the app did for the player, beyond showing a page.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Feature {
    /// A champion select the app followed.
    ChampSelect,
    /// A game the app followed live.
    LiveGame,
    /// A game in which the overlay was drawn over League — once per game.
    OverlayShown,
    /// A game the app recorded.
    GameRecorded,
    /// A clip cut from a recording and saved, from the recap.
    ClipSaved,
    /// A full game the player chose to keep, exempt from the storage budget.
    GameKept,
    /// A full game the player deleted by hand.
    RecordingDeleted,
    /// A page of the site opened in the browser.
    SiteOpened,
    /// A pick hovered from the draft screen, on the player's click.
    ChampSelectHover,
    /// A pick locked in from the draft screen.
    ChampSelectLock,
    /// A ban made from the draft screen.
    ChampSelectBan,
    /// YouTube's upload page opened from a clip's publish dialog.
    YoutubeUploadOpened,
    /// A clip given the link of the YouTube video it was published as.
    ClipPublished,
    /// A published clip's video deleted from disk, the clip kept.
    ClipVideoDeleted,
}

impl Feature {
    pub(super) fn key(self) -> &'static str {
        match self {
            Feature::ChampSelect => "champSelect",
            Feature::LiveGame => "liveGame",
            Feature::OverlayShown => "overlayShown",
            Feature::GameRecorded => "gameRecorded",
            Feature::ClipSaved => "clipSaved",
            Feature::GameKept => "gameKept",
            Feature::RecordingDeleted => "recordingDeleted",
            Feature::SiteOpened => "siteOpened",
            Feature::ChampSelectHover => "champSelectHover",
            Feature::ChampSelectLock => "champSelectLock",
            Feature::ChampSelectBan => "champSelectBan",
            Feature::YoutubeUploadOpened => "youtubeUploadOpened",
            Feature::ClipPublished => "clipPublished",
            Feature::ClipVideoDeleted => "clipVideoDeleted",
        }
    }
}
