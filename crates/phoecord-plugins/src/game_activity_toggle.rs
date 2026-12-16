//! Local visibility switch for Playing activities. Never cache or replay a presence.
//! The switch applies when Discord next publishes presence from this client.
use phoecord_core::{
    Event, EventKind, Host, Manifest, MenuEntry, MenuKind, Plugin, UiEvent, Val, Verdict,
};
use std::sync::Mutex;
const ENTRY: &str = "toggle_game_visibility";

pub struct GameActivityToggle {
    manifest: Manifest,
    hidden: Mutex<Option<bool>>,
}

impl Default for GameActivityToggle {
    fn default() -> Self {
        let mut m = Manifest::new(
            "game_activity_toggle",
            "GameActivityToggle",
            env!("CARGO_PKG_VERSION"),
            "Toggle Playing activities in this client's next presence update. Discord privacy settings still apply.",
        );
        m.vencord = Some("GameActivityToggle".into());
        m.authors = vec!["aktscripts".into()];
        m.menu = vec![
            MenuEntry::new(ENTRY, "game-activity-button")
                .with_icon("ScreenStream")
                .in_menu(MenuKind::ChatBar),
        ];
        Self {
            manifest: m,
            hidden: Mutex::default(),
        }
    }
}

fn hide_playing(presence: &mut Val) -> bool {
    let Some(activities) = presence.get_mut("activities").and_then(Val::as_list_mut) else {
        return false;
    };
    let before = activities.len();
    activities.retain(|a| a.get("type").and_then(Val::as_i64) != Some(0));
    before != activities.len()
}

impl Plugin for GameActivityToggle {
    fn manifest(&self) -> &Manifest {
        &self.manifest
    }
    fn wants_gateway(&self) -> bool {
        true
    }
    fn wants(&self, event: &EventKind) -> bool {
        matches!(event, EventKind::Send { op: 2 | 3 })
            || matches!(event,EventKind::Ui{name} if *name=="chat_bar_action")
    }
    fn on_event(&self, host: &mut dyn Host, event: Event<'_>) -> Verdict {
        let mut state = self
            .hidden
            .lock()
            .unwrap_or_else(std::sync::PoisonError::into_inner);
        let hidden = state.get_or_insert_with(|| {
            host.setting("hideGames")
                .and_then(|v| v.as_bool())
                .unwrap_or(false)
        });
        match event {
            Event::Ui(UiEvent::ChatBarAction { entry: ENTRY }) => {
                *hidden = !*hidden;
                let hide = *hidden;
                drop(state);
                let saved = host.set_setting("hideGames", Val::Bool(hide)).is_ok();
                let title = host.t("game-activity-button", &[]);
                let mut body = host.t(
                    if hide {
                        "game-activity-hidden"
                    } else {
                        "game-activity-normal"
                    },
                    &[],
                );
                if !saved {
                    body.push(' ');
                    body.push_str(&host.t("game-activity-session", &[]));
                }
                host.notify(&title, &body);
            }
            Event::Send { op, payload } if *hidden => {
                drop(state);
                let Some(data) = payload.get_mut("d") else {
                    return Verdict::Pass;
                };
                let presence = match op {
                    2 => data.get_mut("presence"),
                    3 => Some(data),
                    _ => None,
                };
                if presence.is_some_and(hide_playing) {
                    return Verdict::Changed;
                }
            }
            _ => {}
        }
        Verdict::Pass
    }
}
