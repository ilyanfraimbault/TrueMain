//! Hovering, locking and banning from the app — on the player's click,
//! and only then.
//!
//! The client exposes a champion select as a list of turns, each a list of
//! actions (a ban or a pick by one cell). This module finds the local player's
//! own actions in it and decides, before anything is written, which action a
//! click may write to and whether it may at all. The write itself is the
//! caller's (`LcuClient::hover_champion`, `LcuClient::lock_champion`), which
//! is called from a button and nowhere else: no timer, no phase change and no
//! "best pick" ever reaches it.

use serde::{Deserialize, Serialize};

use crate::model::{ChampSelectAction, ChampSelectSession};

/// The two kinds of action the app writes. Every other action type the client
/// lists (`ten_bans_reveal`, …) is not a turn of the player's and is ignored.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize, specta::Type)]
#[serde(rename_all = "lowercase")]
pub enum ActionKind {
    Pick,
    Ban,
}

impl ActionKind {
    pub fn parse(raw: &str) -> Option<Self> {
        match raw {
            "pick" => Some(Self::Pick),
            "ban" => Some(Self::Ban),
            _ => None,
        }
    }

    pub fn as_str(self) -> &'static str {
        match self {
            Self::Pick => "pick",
            Self::Ban => "ban",
        }
    }
}

/// The client's timer phase in which ranked players declare a pick intent
/// before the bans: no turn is open, but the future pick can be hovered for the
/// allies to see. The client lists the simultaneous bans as in progress already,
/// though it takes none before `BAN_PICK`.
pub const PLANNING: &str = "PLANNING";

/// One of the local player's actions, as the draft panel shows it.
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, specta::Type)]
#[serde(rename_all = "camelCase")]
pub struct DraftAction {
    pub id: i64,
    /// `"pick"` or `"ban"`.
    pub kind: String,
    /// The champion the client shows on it — hovered while in progress,
    /// committed once completed.
    pub champion_id: Option<i64>,
    pub in_progress: bool,
    pub completed: bool,
}

impl From<&ChampSelectAction> for DraftAction {
    fn from(action: &ChampSelectAction) -> Self {
        Self {
            id: action.id,
            kind: action.kind.clone(),
            champion_id: (action.champion_id != 0).then_some(action.champion_id),
            in_progress: action.is_in_progress,
            completed: action.completed,
        }
    }
}

/// What a click on the draft writes to, by the rule of `plan_hover` and
/// `plan_lock`.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Controls {
    pub click: Option<ActionKind>,
    pub hovered_pick: Option<i64>,
    pub can_lock: bool,
}

/// Where the player stands in the draft's turn order.
#[derive(Debug, Clone, Default, PartialEq, Eq)]
pub struct Turn {
    /// The action of ours the client has open right now.
    pub current: Option<DraftAction>,
    /// The first action of ours still to come.
    pub next: Option<DraftAction>,
    /// How many turns before `next` opens; zero when it is in the open turn.
    pub turns_until_next: Option<i64>,
}

/// Why a click wrote nothing, each told to the player in their own words
/// (`useChampSelectActions.ts`).
#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, specta::Type)]
#[serde(rename_all = "kebab-case")]
pub enum Refusal {
    /// No action of that kind is open for the local player.
    NotYourTurn,
    /// The client does not list the champion as pickable: not owned, disabled,
    /// or already taken.
    NotPickable,
    /// The session shows the champion already banned or picked.
    NotBannable,
    /// On a lock, the action does not carry the champion the player
    /// confirmed: the lock only ever commits what the client shows hovered.
    HoverMismatch,
    /// The client answered an error status to the write: the timer ran out
    /// between the read and the write, or the phase moved on.
    ClientRefused,
}

/// A kit's two summoner spells as `my-selection` takes them. Built
/// only from two distinct spells: the client would take a pair of the same
/// spell and leave the player to find out at load.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, specta::Type)]
#[serde(rename_all = "camelCase")]
pub struct SpellSelection {
    spell1_id: i64,
    spell2_id: i64,
}

impl SpellSelection {
    pub fn new(spell1_id: i64, spell2_id: i64) -> Option<Self> {
        (spell1_id > 0 && spell2_id > 0 && spell1_id != spell2_id).then_some(Self {
            spell1_id,
            spell2_id,
        })
    }
}

/// What a write to one of the player's actions carries, for the client and for
/// the draft simulator alike.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ActionPatch {
    champion_id: i64,
    #[serde(skip_serializing_if = "Option::is_none")]
    completed: Option<bool>,
}

impl ActionPatch {
    /// The champion shown on the action, not committed.
    pub fn hover(champion_id: i64) -> Self {
        Self {
            champion_id,
            completed: None,
        }
    }

    /// The champion committed: a pick locked in, or a ban made. It names the
    /// champion as the client's own button does: the client takes a completion
    /// without one for champion 0, answers a success and locks nothing.
    pub fn lock(champion_id: i64) -> Self {
        Self {
            champion_id,
            completed: Some(true),
        }
    }
}

fn is_turn(action: &ChampSelectAction) -> bool {
    ActionKind::parse(&action.kind).is_some()
}

impl ChampSelectSession {
    fn is_mine(&self, action: &ChampSelectAction) -> bool {
        action.actor_cell_id == self.local_player_cell_id
            && action.is_ally_action
            && is_turn(action)
    }

    /// The draft's turns that are bans or picks, in order, with their index in
    /// that order — a reveal step between the bans and the picks is not a turn.
    fn turns(&self) -> impl Iterator<Item = (usize, &Vec<ChampSelectAction>)> {
        self.actions
            .iter()
            .filter(|group| group.iter().any(is_turn))
            .enumerate()
    }

    fn my_actions(&self) -> impl Iterator<Item = (usize, &ChampSelectAction)> {
        self.turns().flat_map(move |(index, group)| {
            group
                .iter()
                .filter(move |action| self.is_mine(action))
                .map(move |action| (index, action))
        })
    }

    /// The client takes a write on `action` now.
    fn is_open(&self, action: &ChampSelectAction) -> bool {
        action.is_in_progress && !action.completed && self.timer.phase != PLANNING
    }

    /// The local player's open action of `kind`, if the client has one.
    fn open_action(&self, kind: ActionKind) -> Option<&ChampSelectAction> {
        self.my_actions()
            .map(|(_, action)| action)
            .find(|action| action.kind == kind.as_str() && self.is_open(action))
    }

    /// The pick a planning-phase intent is written to: our first pick still to
    /// come, while no turn is open yet.
    fn planned_pick(&self) -> Option<&ChampSelectAction> {
        if self.timer.phase != PLANNING {
            return None;
        }
        self.my_actions()
            .map(|(_, action)| action)
            .find(|action| action.kind == ActionKind::Pick.as_str() && !action.completed)
    }

    /// What the draft's controls may write right now.
    pub fn controls(&self) -> Controls {
        let open_pick = self.open_action(ActionKind::Pick);
        let target_pick = open_pick.or_else(|| self.planned_pick());
        let click = if open_pick.is_some() {
            Some(ActionKind::Pick)
        } else if self.open_action(ActionKind::Ban).is_some() {
            Some(ActionKind::Ban)
        } else {
            target_pick.map(|_| ActionKind::Pick)
        };
        let hovered_pick = target_pick
            .map(|action| action.champion_id)
            .filter(|&champion| champion != 0);
        Controls {
            click,
            hovered_pick,
            can_lock: open_pick.is_some() && hovered_pick.is_some(),
        }
    }

    pub fn turn(&self) -> Turn {
        let current = self
            .my_actions()
            .map(|(_, action)| action)
            .find(|action| self.is_open(action));
        let next = self
            .my_actions()
            .find(|(_, action)| !self.is_open(action) && !action.completed);
        // The turn the draft is on: the one in progress, else the first not
        // done (the planning phase opens none).
        let open = self
            .turns()
            .find(|(_, group)| {
                group
                    .iter()
                    .any(|action| is_turn(action) && action.is_in_progress)
            })
            .or_else(|| {
                self.turns().find(|(_, group)| {
                    group
                        .iter()
                        .any(|action| is_turn(action) && !action.completed)
                })
            })
            .map(|(index, _)| index);

        Turn {
            current: current.map(DraftAction::from),
            next: next.map(|(_, action)| DraftAction {
                in_progress: false,
                ..DraftAction::from(action)
            }),
            turns_until_next: next
                .zip(open)
                .map(|((index, _), open)| index.saturating_sub(open) as i64),
        }
    }

    /// The action a hover of `champion` writes to, given the champions the
    /// client lists as pickable (`None`: unknown). A ban takes no list: the
    /// client's bannable one does not say what can be banned — it holds banned
    /// champions, or a lone `-1` — so its answer to the write decides.
    pub fn plan_hover(
        &self,
        kind: ActionKind,
        champion: i64,
        pickable: Option<&[i64]>,
    ) -> Result<i64, Refusal> {
        let action = self
            .open_action(kind)
            .or_else(|| {
                (kind == ActionKind::Pick)
                    .then(|| self.planned_pick())
                    .flatten()
            })
            .ok_or(Refusal::NotYourTurn)?;
        self.check_allowed(kind, champion, pickable)?;
        Ok(action.id)
    }

    /// The action a lock of `champion` completes. Only an open action — a
    /// planning-phase intent cannot be locked — and only when the client
    /// already shows `champion` hovered on it.
    pub fn plan_lock(
        &self,
        kind: ActionKind,
        champion: i64,
        pickable: Option<&[i64]>,
    ) -> Result<i64, Refusal> {
        let action = self.open_action(kind).ok_or(Refusal::NotYourTurn)?;
        self.check_allowed(kind, champion, pickable)?;
        if action.champion_id != champion {
            return Err(Refusal::HoverMismatch);
        }
        Ok(action.id)
    }

    fn check_allowed(
        &self,
        kind: ActionKind,
        champion: i64,
        pickable: Option<&[i64]>,
    ) -> Result<(), Refusal> {
        match kind {
            _ if champion <= 0 => Err(refused(kind)),
            ActionKind::Pick if pickable.is_some_and(|listed| !listed.contains(&champion)) => {
                Err(refused(kind))
            }
            ActionKind::Ban if self.is_taken(champion) => Err(refused(kind)),
            _ => Ok(()),
        }
    }

    /// Already banned or locked in, on either side.
    fn is_taken(&self, champion: i64) -> bool {
        self.actions
            .iter()
            .flatten()
            .any(|action| action.completed && action.champion_id == champion)
    }
}

fn refused(kind: ActionKind) -> Refusal {
    match kind {
        ActionKind::Pick => Refusal::NotPickable,
        ActionKind::Ban => Refusal::NotBannable,
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::model::ChampSelectTimer;

    fn action(
        id: i64,
        cell: i64,
        kind: &str,
        champion: i64,
        in_progress: bool,
        completed: bool,
    ) -> ChampSelectAction {
        ChampSelectAction {
            id,
            actor_cell_id: cell,
            champion_id: champion,
            completed,
            is_ally_action: cell < 5,
            is_in_progress: in_progress,
            kind: kind.into(),
        }
    }

    /// A ranked draft as the client lists it: one turn of ten simultaneous
    /// bans, the reveal, then the picks one or two at a time. We are cell 2.
    fn ranked(bans_open: bool, phase: &str) -> ChampSelectSession {
        let bans = (0..10)
            .map(|cell| action(cell + 1, cell, "ban", 0, bans_open, false))
            .collect();
        ChampSelectSession {
            local_player_cell_id: 2,
            actions: vec![
                bans,
                vec![action(11, -1, "ten_bans_reveal", 0, false, false)],
                vec![action(12, 0, "pick", 0, false, false)],
                vec![
                    action(13, 5, "pick", 0, false, false),
                    action(14, 6, "pick", 0, false, false),
                ],
                vec![
                    action(15, 1, "pick", 0, false, false),
                    action(16, 2, "pick", 0, false, false),
                ],
            ],
            timer: ChampSelectTimer {
                phase: phase.into(),
                ..Default::default()
            },
            ..Default::default()
        }
    }

    #[test]
    fn a_spell_selection_needs_two_different_spells() {
        let pair = SpellSelection::new(4, 14).expect("Flash and Ignite");
        assert_eq!(
            serde_json::to_value(pair).unwrap(),
            serde_json::json!({ "spell1Id": 4, "spell2Id": 14 })
        );
        assert!(SpellSelection::new(4, 4).is_none());
        assert!(SpellSelection::new(0, 14).is_none());
    }

    #[test]
    fn finds_our_ban_in_the_simultaneous_ban_turn() {
        let session = ranked(true, "BAN_PICK");
        assert_eq!(session.plan_hover(ActionKind::Ban, 157, None), Ok(3));
        let turn = session.turn();
        assert_eq!(turn.current.map(|action| action.id), Some(3));
        assert_eq!(turn.next.map(|action| action.id), Some(16));
        assert_eq!(turn.turns_until_next, Some(3), "the reveal is not a turn");
    }

    #[test]
    fn an_action_of_another_cell_or_the_enemy_is_never_ours() {
        let mut session = ranked(false, "BAN_PICK");
        // The enemy's cell 2-equivalent and an ally's pick are open; ours is not.
        session.actions[4][0].is_in_progress = true;
        session.actions.push(vec![ChampSelectAction {
            actor_cell_id: 2,
            is_ally_action: false,
            is_in_progress: true,
            ..action(20, 2, "pick", 0, true, false)
        }]);
        assert_eq!(
            session.plan_hover(ActionKind::Pick, 103, Some(&[103])),
            Err(Refusal::NotYourTurn)
        );
    }

    #[test]
    fn a_pick_is_refused_during_our_ban_and_a_ban_during_our_pick() {
        let banning = ranked(true, "BAN_PICK");
        assert_eq!(
            banning.plan_hover(ActionKind::Pick, 103, Some(&[103])),
            Err(Refusal::NotYourTurn)
        );

        let mut picking = ranked(false, "BAN_PICK");
        for ban in &mut picking.actions[0] {
            ban.completed = true;
        }
        picking.actions[4][1].is_in_progress = true;
        assert_eq!(
            picking.plan_hover(ActionKind::Pick, 103, Some(&[103])),
            Ok(16)
        );
        assert_eq!(
            picking.plan_hover(ActionKind::Ban, 157, None),
            Err(Refusal::NotYourTurn)
        );
        assert_eq!(
            picking.turn().turns_until_next,
            None,
            "no action of ours is left to come"
        );
    }

    #[test]
    fn a_completed_action_is_not_open_any_more() {
        let mut session = ranked(true, "BAN_PICK");
        session.actions[0][2].completed = true;
        assert_eq!(
            session.plan_hover(ActionKind::Ban, 157, None),
            Err(Refusal::NotYourTurn)
        );
    }

    #[test]
    fn the_planning_phase_hovers_our_future_pick_but_never_locks_it() {
        let session = ranked(true, PLANNING);
        assert_eq!(
            session.plan_hover(ActionKind::Pick, 103, Some(&[103])),
            Ok(16)
        );
        assert_eq!(
            session.plan_lock(ActionKind::Pick, 103, Some(&[103])),
            Err(Refusal::NotYourTurn)
        );
        assert_eq!(
            session.plan_hover(ActionKind::Ban, 157, None),
            Err(Refusal::NotYourTurn)
        );
        let turn = session.turn();
        assert_eq!(turn.current, None, "planning opens no turn");
        assert_eq!(
            turn.next.map(|action| action.id),
            Some(3),
            "our ban comes first"
        );
        assert_eq!(turn.turns_until_next, Some(0));

        let outside = ranked(false, "BAN_PICK");
        assert_eq!(
            outside.plan_hover(ActionKind::Pick, 103, Some(&[103])),
            Err(Refusal::NotYourTurn)
        );
    }

    #[test]
    fn the_controls_follow_the_write_rule() {
        let banning = ranked(true, "BAN_PICK");
        assert_eq!(
            banning.controls(),
            Controls {
                click: Some(ActionKind::Ban),
                hovered_pick: None,
                can_lock: false
            }
        );

        let mut planning = ranked(true, PLANNING);
        assert_eq!(
            planning.controls().click,
            Some(ActionKind::Pick),
            "planning declares the pick even with our ban still to come"
        );
        planning.actions[4][1].champion_id = 103;
        assert_eq!(planning.controls().hovered_pick, Some(103));
        assert!(!planning.controls().can_lock, "an intent is never locked");
        let state = planning.draft_state();
        assert_eq!(state.my_action, None, "the listed ban is not open yet");
        assert_eq!(
            state.my_next_action.map(|next| (next.id, next.in_progress)),
            Some((3, false))
        );

        let mut picking = ranked(false, "BAN_PICK");
        picking.actions[4][1].is_in_progress = true;
        assert!(!picking.controls().can_lock, "nothing hovered yet");
        picking.actions[4][1].champion_id = 103;
        assert_eq!(
            picking.controls(),
            Controls {
                click: Some(ActionKind::Pick),
                hovered_pick: Some(103),
                can_lock: true
            }
        );

        assert_eq!(ranked(false, "BAN_PICK").controls().click, None);
    }

    #[test]
    fn a_ban_is_refused_only_for_a_champion_already_taken() {
        let mut banning = ranked(true, "BAN_PICK");
        assert_eq!(banning.plan_hover(ActionKind::Ban, 157, None), Ok(3));
        assert_eq!(
            banning.plan_hover(ActionKind::Ban, 157, Some(&[-1])),
            Ok(3),
            "no list gates a ban"
        );
        assert_eq!(
            banning.plan_hover(ActionKind::Ban, 0, None),
            Err(Refusal::NotBannable)
        );
        banning.actions[0][3].champion_id = 157;
        assert_eq!(
            banning.plan_hover(ActionKind::Ban, 157, None),
            Ok(3),
            "an ally only hovers it"
        );
        banning.actions[0][3].completed = true;
        assert_eq!(
            banning.plan_hover(ActionKind::Ban, 157, None),
            Err(Refusal::NotBannable)
        );
    }

    #[test]
    fn a_pick_the_client_does_not_list_is_refused_and_an_unknown_list_is_not() {
        let planning = ranked(true, PLANNING);
        assert_eq!(
            planning.plan_hover(ActionKind::Pick, 103, Some(&[1, 2])),
            Err(Refusal::NotPickable)
        );
        assert_eq!(
            planning.plan_hover(ActionKind::Pick, 0, Some(&[0])),
            Err(Refusal::NotPickable)
        );
        assert_eq!(planning.plan_hover(ActionKind::Pick, 103, None), Ok(16));
    }

    #[test]
    fn a_lock_commits_only_the_champion_the_client_shows_hovered() {
        let mut session = ranked(true, "BAN_PICK");
        session.actions[0][2].champion_id = 157;
        assert_eq!(session.plan_lock(ActionKind::Ban, 157, None), Ok(3));
        assert_eq!(
            session.plan_lock(ActionKind::Ban, 238, None),
            Err(Refusal::HoverMismatch)
        );

        session.actions[0][2].champion_id = 0;
        assert_eq!(
            session.plan_lock(ActionKind::Ban, 157, None),
            Err(Refusal::HoverMismatch)
        );
    }

    #[test]
    fn a_lock_names_its_champion_and_a_hover_commits_nothing() {
        assert_eq!(
            serde_json::to_value(ActionPatch::lock(777)).unwrap(),
            serde_json::json!({ "championId": 777, "completed": true })
        );
        assert_eq!(
            serde_json::to_value(ActionPatch::hover(777)).unwrap(),
            serde_json::json!({ "championId": 777 })
        );
    }

    #[test]
    fn only_bans_and_picks_are_actions_the_app_writes() {
        assert_eq!(ActionKind::parse("pick"), Some(ActionKind::Pick));
        assert_eq!(ActionKind::parse("ban"), Some(ActionKind::Ban));
        assert_eq!(ActionKind::parse("ten_bans_reveal"), None);
    }
}
