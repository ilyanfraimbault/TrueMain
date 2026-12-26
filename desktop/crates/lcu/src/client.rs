//! REST access to the running client.

use serde::de::DeserializeOwned;

use crate::champ_select::{ActionPatch, SpellSelection};
use crate::credentials::Credentials;
use crate::detail::GameTimeline;
use crate::error::{Error, Result};
use crate::item_sets::{decode_item_sets, plan_item_set_import, players_set_uids, ItemSetDraft};
use crate::model::{
    ChampSelectSession, ChampionMastery, CurrentSummoner, GameflowPhase, GameflowSession,
};
use crate::record::{HistoryGame, MatchHistory, RankedStats, SummonerProfile};
use crate::runes::{plan_import, RuneImportPlan, RunePage, RunePageDraft};
use crate::tls;

/// An authenticated connection to one running client.
///
/// Tied to the port and token it was built with, so it dies with the client
/// that issued them — which is why reconnection rebuilds it rather than
/// refreshing it.
pub struct LcuClient {
    http: reqwest::Client,
    credentials: Credentials,
}

impl LcuClient {
    pub fn new(credentials: Credentials) -> Result<Self> {
        let http = reqwest::Client::builder()
            .use_preconfigured_tls(tls::client_config()?)
            // The client is on loopback; a request that takes this long means it
            // is wedged, and the app should say "not running" rather than hang.
            .timeout(std::time::Duration::from_secs(5))
            .build()?;

        Ok(Self { http, credentials })
    }

    /// Discover a running client and connect to it.
    pub async fn connect() -> Result<Self> {
        Self::new(crate::credentials::discover().await?)
    }

    pub fn credentials(&self) -> &Credentials {
        &self.credentials
    }

    async fn get_raw(&self, path: &str) -> Result<String> {
        let response = self
            .http
            .get(format!("{}{path}", self.credentials.base_url()))
            .header(
                reqwest::header::AUTHORIZATION,
                self.credentials.authorization_header(),
            )
            .send()
            .await?;

        let status = response.status();
        if status == reqwest::StatusCode::UNAUTHORIZED {
            return Err(Error::Unauthorized);
        }
        if !status.is_success() {
            return Err(Error::UnexpectedStatus {
                status: status.as_u16(),
                path: path.to_string(),
            });
        }

        Ok(response.text().await?)
    }

    async fn get_json<T: DeserializeOwned>(&self, path: &str) -> Result<T> {
        let body = self.get_raw(path).await?;
        serde_json::from_str(&body).map_err(|e| Error::Decode(e.to_string()))
    }

    /// Where the player is. Answers a bare JSON string, not an object.
    pub async fn gameflow_phase(&self) -> Result<GameflowPhase> {
        let body = self.get_raw("/lol-gameflow/v1/gameflow-phase").await?;
        Ok(GameflowPhase::from_client_value(&body))
    }

    /// The game the gameflow is about: its id and queue. `None` outside a
    /// game flow, which the client answers with a 404.
    pub async fn gameflow_session(&self) -> Result<Option<GameflowSession>> {
        match self.get_json("/lol-gameflow/v1/session").await {
            Ok(session) => Ok(Some(session)),
            Err(Error::UnexpectedStatus { status: 404, .. }) => Ok(None),
            Err(other) => Err(other),
        }
    }

    /// The current draft.
    ///
    /// Outside champ select the client answers 404, which is an answer and not
    /// a failure — hence `Option` rather than an error the caller has to
    /// pattern-match on a status code to interpret.
    pub async fn champ_select_session(&self) -> Result<Option<ChampSelectSession>> {
        match self.get_json("/lol-champ-select/v1/session").await {
            Ok(session) => Ok(Some(session)),
            Err(Error::UnexpectedStatus { status: 404, .. }) => Ok(None),
            Err(other) => Err(other),
        }
    }

    /// The player's game keybindings as the client keeps them: sections of
    /// `evtName → "[Ctrl][q],[F5]"`, parsed by the `keys` crate.
    pub async fn input_settings(&self) -> Result<String> {
        self.get_raw("/lol-game-settings/v1/input-settings").await
    }

    /// The player's game settings as the client keeps them: sections of
    /// typed values (`HUD.GlobalScale`, `HUD.MirroredScoreboard`…), parsed
    /// by `shell_state::scoreboard`.
    pub async fn game_settings(&self) -> Result<String> {
        self.get_raw("/lol-game-settings/v1/game-settings").await
    }

    /// Who is logged in. This is how the app knows whose dashboard to open,
    /// with no input from the player.
    pub async fn current_summoner(&self) -> Result<CurrentSummoner> {
        self.get_json("/lol-summoner/v1/current-summoner").await
    }

    /// The logged-in player's mastery on every champion they have played, in
    /// no particular order. What the draft ranks the player's own pool from.
    pub async fn champion_mastery(&self) -> Result<Vec<ChampionMastery>> {
        self.get_json("/lol-champion-mastery/v1/local-player/champion-mastery")
            .await
    }
}

/// The player's own record, for the dashboard (`record`). Read on demand, not
/// followed: none of it changes while the player sits in the client, only when
/// a game ends.
impl LcuClient {
    pub async fn ranked_stats(&self) -> Result<RankedStats> {
        self.get_json("/lol-ranked/v1/current-ranked-stats").await
    }

    pub async fn summoner_profile(&self) -> Result<SummonerProfile> {
        self.get_json("/lol-summoner/v1/current-summoner/summoner-profile")
            .await
    }

    /// `count` of the player's games, newest first, skipping the latest
    /// `begin`. The client pages its history with an inclusive end index.
    pub async fn match_history(&self, begin: usize, count: usize) -> Result<MatchHistory> {
        let end = (begin + count).saturating_sub(1);
        self.get_json(&format!(
            "/lol-match-history/v1/products/lol/current-summoner/matches?begIndex={begin}&endIndex={end}"
        ))
        .await
    }

    /// `count` of another player's games, newest first — read by the client
    /// under the player's own session, never on TrueMain's Riot key.
    pub async fn match_history_of(&self, puuid: &str, count: usize) -> Result<MatchHistory> {
        self.match_history_page_of(puuid, 0, count).await
    }

    /// `count` of another player's games, skipping their latest `begin` — how
    /// the Game page looks further back for their games on a champion.
    pub async fn match_history_page_of(
        &self,
        puuid: &str,
        begin: usize,
        count: usize,
    ) -> Result<MatchHistory> {
        let end = (begin + count).saturating_sub(1);
        self.get_json(&format!(
            "/lol-match-history/v1/products/lol/{puuid}/matches?begIndex={begin}&endIndex={end}"
        ))
        .await
    }

    /// Any player's Riot ID, by puuid: the gameflow session lists the game's
    /// players without their names.
    pub async fn summoner_by_puuid(&self, puuid: &str) -> Result<CurrentSummoner> {
        self.get_json(&format!("/lol-summoner/v2/summoners/puuid/{puuid}"))
            .await
    }

    /// Another player's ranked standing, read by the client like their
    /// history.
    pub async fn ranked_stats_of(&self, puuid: &str) -> Result<RankedStats> {
        self.get_json(&format!("/lol-ranked/v1/ranked-stats/{puuid}"))
            .await
    }

    /// One game's full scoreboard — all ten participants, which the history
    /// list leaves out.
    pub async fn game(&self, game_id: i64) -> Result<HistoryGame> {
        self.get_json(&format!("/lol-match-history/v1/games/{game_id}"))
            .await
    }

    /// One game's timeline — a frame a minute, with its item and skill events.
    pub async fn game_timeline(&self, game_id: i64) -> Result<GameTimeline> {
        self.get_json(&format!("/lol-match-history/v1/game-timelines/{game_id}"))
            .await
    }
}

/// The write path: pushing a rune page or an item set into the client.
impl LcuClient {
    /// How many pages the client lets a player keep. Read from the client when
    /// it answers, since Riot has raised this before and a hard-coded ceiling
    /// would start refusing imports on a list that still has room.
    async fn owned_page_limit(&self) -> usize {
        #[derive(serde::Deserialize)]
        #[serde(rename_all = "camelCase")]
        struct Inventory {
            owned_page_count: Option<usize>,
        }

        self.get_json::<Inventory>("/lol-perks/v1/inventory")
            .await
            .ok()
            .and_then(|inventory| inventory.owned_page_count)
            .unwrap_or(2)
    }

    pub async fn rune_pages(&self) -> Result<Vec<RunePage>> {
        self.get_json("/lol-perks/v1/pages").await
    }

    /// Push a rune page and select it.
    ///
    /// Call this from an explicit user action only. Like the item set and the
    /// champion select writes, the distance between doing it on a click and
    /// doing it on a pick is the distance between a tool and a policy
    /// violation.
    ///
    /// Reuses the page this app owns when one exists, so a player does not end
    /// a session with one TrueMain page per game. When the list is full and
    /// none of it is ours, this fails with [`Error::NoRunePageSlot`] rather
    /// than freeing a slot by deleting a page the player made.
    pub async fn import_rune_page(&self, draft: &RunePageDraft) -> Result<i64> {
        let pages = self.rune_pages().await?;
        match plan_import(&pages, self.owned_page_limit().await) {
            RuneImportPlan::NoSlotAvailable => return Err(Error::NoRunePageSlot),
            RuneImportPlan::ReplaceOwn { page_id } => {
                self.delete(&format!("/lol-perks/v1/pages/{page_id}"))
                    .await?;
            }
            RuneImportPlan::Create => {}
        }

        let created: RunePage = self.post_json("/lol-perks/v1/pages", draft).await?;
        self.put_json("/lol-perks/v1/currentpage", &created.id)
            .await?;
        Ok(created.id)
    }
}

/// The write path, continued: the item set.
impl LcuClient {
    /// The account's item-set document and its list of sets, read raw. Any
    /// failure — the request or the decoding — is
    /// [`Error::ItemSetsUnreadable`], so no caller can mistake it for an empty
    /// list and write that back.
    pub async fn item_sets(
        &self,
        summoner_id: i64,
    ) -> Result<(serde_json::Value, Vec<serde_json::Value>)> {
        self.get_raw(&item_sets_path(summoner_id))
            .await
            .and_then(|body| decode_item_sets(&body))
            .map_err(|error| Error::ItemSetsUnreadable(error.to_string()))
    }

    /// Write `draft` as the one item set this app owns.
    ///
    /// Call this from an explicit user action only, like
    /// [`Self::import_rune_page`]: an import on click is a tool, an import on a
    /// pick is an automation acting on the player's behalf.
    ///
    /// The client only takes the account's whole list, so this reads it right
    /// before writing, rewrites our set in place (`plan_item_set_import`), and
    /// reads it again after: a list whose player sets no longer match is
    /// [`Error::PlayerItemSetsChanged`]. A list that could not be read is
    /// [`Error::ItemSetsUnreadable`], and nothing is written.
    pub async fn import_item_set(&self, draft: &ItemSetDraft) -> Result<()> {
        // Narrow on purpose: the summoner id is read here, at import time, and
        // kept out of `CurrentSummoner`, whose readings tapes record.
        #[derive(serde::Deserialize)]
        #[serde(rename_all = "camelCase")]
        struct Summoner {
            summoner_id: i64,
        }

        let summoner_id = self
            .get_json::<Summoner>("/lol-summoner/v1/current-summoner")
            .await
            .map_err(|error| Error::ItemSetsUnreadable(error.to_string()))?
            .summoner_id;
        let (mut document, existing) = self.item_sets(summoner_id).await?;

        let planned = plan_item_set_import(&existing, draft, &uuid::Uuid::new_v4().to_string());
        let expected = players_set_uids(&existing);
        document["itemSets"] = serde_json::Value::Array(planned);
        self.put_json(&item_sets_path(summoner_id), &document)
            .await?;

        match self.item_sets(summoner_id).await {
            Ok((_, written)) if players_set_uids(&written) != expected => {
                tracing::warn!(
                    before = expected.len(),
                    after = players_set_uids(&written).len(),
                    "the player's item sets changed across an import"
                );
                Err(Error::PlayerItemSetsChanged)
            }
            Ok(_) => Ok(()),
            // The write went through; a re-read that fails proves nothing
            // either way, so it is logged rather than reported as a loss.
            Err(error) => {
                tracing::warn!(%error, "could not re-read the item sets after an import");
                Ok(())
            }
        }
    }
}

/// The write path into champion select: hover, lock, ban — each on the
/// player's click only, like the rune import above.
impl LcuClient {
    /// Champions the client lets the player pick right now: owned or free,
    /// enabled, not taken. Read before writing, so the client's rule is the
    /// app's rule.
    pub async fn pickable_champions(&self) -> Result<Vec<i64>> {
        self.get_json("/lol-champ-select/v1/pickable-champion-ids")
            .await
    }

    /// Champions the client lets the player ban right now.
    pub async fn bannable_champions(&self) -> Result<Vec<i64>> {
        self.get_json("/lol-champ-select/v1/bannable-champion-ids")
            .await
    }

    /// Set the champion on one of the player's actions without completing it:
    /// a hovered pick (what the allies see as the intent) or a hovered ban.
    ///
    /// Call this from an explicit user action only — never on a timer, a phase
    /// change or a suggestion's rank. The app supports the player's decision;
    /// it never makes it.
    pub async fn hover_champion(&self, action_id: i64, champion_id: i64) -> Result<()> {
        self.patch_action(action_id, ActionPatch::hover(champion_id))
            .await
    }

    /// Lock in (or ban) `champion_id` on one of the player's actions, in one
    /// write, as the client's own button does. The caller has checked that the
    /// client already shows it hovered there (`ChampSelectSession::plan_lock`).
    ///
    /// Call this from an explicit user action only, like `hover_champion`.
    pub async fn lock_champion(&self, action_id: i64, champion_id: i64) -> Result<()> {
        self.patch_action(action_id, ActionPatch::lock(champion_id))
            .await
    }

    async fn patch_action(&self, action_id: i64, patch: ActionPatch) -> Result<()> {
        self.send(
            reqwest::Method::PATCH,
            &format!("/lol-champ-select/v1/session/actions/{action_id}"),
            Some(&patch),
        )
        .await?;
        Ok(())
    }
}

/// The write path, continued: a kit's summoner spells.
impl LcuClient {
    /// Set the player's two summoner spells in champion select.
    ///
    /// Call this from an explicit user action only, like the rune and item set
    /// imports: the spells are part of champion select's own state, which the
    /// app writes on a click and never on a pick, a lock or a timer.
    pub async fn set_summoner_spells(&self, selection: &SpellSelection) -> Result<()> {
        self.send(
            reqwest::Method::PATCH,
            "/lol-champ-select/v1/session/my-selection",
            Some(selection),
        )
        .await?;
        Ok(())
    }
}

impl LcuClient {
    async fn send<B: serde::Serialize>(
        &self,
        method: reqwest::Method,
        path: &str,
        body: Option<&B>,
    ) -> Result<String> {
        let mut request = self
            .http
            .request(method, format!("{}{path}", self.credentials.base_url()))
            .header(
                reqwest::header::AUTHORIZATION,
                self.credentials.authorization_header(),
            );
        if let Some(body) = body {
            request = request.json(body);
        }

        let response = request.send().await?;
        let status = response.status();
        if status == reqwest::StatusCode::UNAUTHORIZED {
            return Err(Error::Unauthorized);
        }
        if !status.is_success() {
            return Err(Error::UnexpectedStatus {
                status: status.as_u16(),
                path: path.to_string(),
            });
        }

        Ok(response.text().await?)
    }

    async fn post_json<B: serde::Serialize, T: DeserializeOwned>(
        &self,
        path: &str,
        body: &B,
    ) -> Result<T> {
        let text = self.send(reqwest::Method::POST, path, Some(body)).await?;
        serde_json::from_str(&text).map_err(|e| Error::Decode(e.to_string()))
    }

    async fn put_json<B: serde::Serialize>(&self, path: &str, body: &B) -> Result<()> {
        self.send(reqwest::Method::PUT, path, Some(body)).await?;
        Ok(())
    }

    async fn delete(&self, path: &str) -> Result<()> {
        self.send::<()>(reqwest::Method::DELETE, path, None).await?;
        Ok(())
    }
}

fn item_sets_path(summoner_id: i64) -> String {
    format!("/lol-item-sets/v1/item-sets/{summoner_id}/sets")
}
