//! Run both local plugins on synthetic events with only the real core API linked.
#[path = "../../phoecord-plugins/src/friends_since.rs"]
mod friends_since;
#[path = "../../phoecord-plugins/src/game_activity_toggle.rs"]
mod game_activity_toggle;
use phoecord_core::{Event, Host, Plugin, UiEvent, Val, Verdict};
use serde_json::json;
#[derive(Default)]
struct Mock {
    id: u64,
    notice: String,
    saved: Option<Val>,
}
impl Host for Mock {
    fn self_id(&self) -> Option<u64> {
        Some(self.id)
    }
    fn setting(&self, key: &str) -> Option<Val> {
        assert_eq!(key, "hideGames");
        self.saved.clone()
    }
    fn set_setting(&mut self, key: &str, v: Val) -> Result<(), String> {
        assert_eq!(key, "hideGames");
        self.saved = Some(v);
        Ok(())
    }
    fn notify(&mut self, _: &str, body: &str) {
        self.notice = body.into()
    }
    fn kv_get(&self, _: &str) -> Option<Val> {
        panic!()
    }
    fn kv_set(&mut self, _: &str, _: Val) {
        panic!()
    }
    fn log(&mut self, _: &str) {
        panic!()
    }
    fn emit_send(&mut self, _: i64, _: Val) {
        panic!()
    }
    fn guild_emojis(&self, _: u64) -> Vec<u64> {
        vec![]
    }
    fn channel_guild(&self, _: u64) -> Option<u64> {
        None
    }
}
impl Mock {
    fn run(&mut self, p: &dyn Plugin, e: Event<'_>) -> Verdict {
        assert!(p.wants(&e.kind()));
        p.on_event(self, e)
    }
    fn dispatch(&mut self, p: &dyn Plugin, name: &str, d: serde_json::Value) {
        let mut payload = Val::from_json(json!({"d":d}));
        let old = payload.clone();
        let mut extra = vec![];
        self.run(
            p,
            Event::Dispatch {
                name,
                payload: &mut payload,
                extra: &mut extra,
            },
        );
        assert_eq!(old, payload);
        assert!(extra.is_empty());
    }
    fn date(&mut self, p: &dyn Plugin, user_id: u64) -> &str {
        self.notice.clear();
        self.run(
            p,
            Event::Ui(UiEvent::UserMenuAction {
                user_id,
                entry: "friends_since_date",
                channel_id: None,
                guild_id: None,
            }),
        );
        &self.notice
    }
}
#[test]
fn friendship_events_and_account_switch() {
    let p = &friends_since::FriendsSince::default();
    let mut h = Mock {
        id: 11,
        ..Mock::default()
    };
    let missing = "friend-date-unavailable";
    h.dispatch(p,"READY",json!({"user":{"id":"11"},"relationships":[{"id":"42","type":1,"since":"2026-12-05T20:28:12Z"},{"id":"43","type":2,"since":"2026-12-05"},{"id":"44","type":1}]}));
    assert_eq!(h.date(p, 42), "2026-12-05");
    for user in [43, 44, 45] {
        assert_eq!(h.date(p, user), missing);
    }
    h.id = 12;
    assert_eq!(h.date(p, 42), missing);
    h.id = 11;
    h.dispatch(p, "RELATIONSHIP_REMOVE", json!({"id":"42"}));
    assert_eq!(h.date(p, 42), missing);
    h.dispatch(
        p,
        "RELATIONSHIP_ADD",
        json!({"user":{"id":"42"},"type":1,"since":"2026-12-09"}),
    );
    assert_eq!(h.date(p, 42), "2026-12-09");
    h.dispatch(p, "READY", json!({}));
    assert_eq!(h.date(p, 42), missing);
}
#[test]
fn game_button_changes_only_playing_and_remembers_choice() {
    let p = &game_activity_toggle::GameActivityToggle::default();
    let mut h = Mock::default();
    let click = || {
        Event::Ui(UiEvent::ChatBarAction {
            entry: "toggle_game_visibility",
        })
    };
    let d = json!({"activities":[{"type":0},{"type":2},{"type":4}],"status":"idle","afk":true});
    let expected = json!({"activities":[{"type":2},{"type":4}],"status":"idle","afk":true});
    let mut v = Val::from_json(json!({"op":3,"d":d}));
    let before = v.clone();
    assert!(matches!(
        h.run(
            p,
            Event::Send {
                op: 3,
                payload: &mut v
            }
        ),
        Verdict::Pass
    ));
    assert_eq!(before, v);
    h.run(p, click());
    assert_eq!(h.saved, Some(Val::Bool(true)));
    assert!(matches!(
        h.run(
            p,
            Event::Send {
                op: 3,
                payload: &mut v
            }
        ),
        Verdict::Changed
    ));
    assert_eq!(v.to_json()["d"], expected);
    let mut start = Val::from_json(json!({"op":2,"d":{"presence":d,"other":5}}));
    h.run(
        &game_activity_toggle::GameActivityToggle::default(),
        Event::Send {
            op: 2,
            payload: &mut start,
        },
    );
    assert_eq!(
        start.to_json(),
        json!({"op":2,"d":{"presence":expected,"other":5}})
    );
    h.run(p, click());
    assert_eq!(h.saved, Some(Val::Bool(false)));
    let mut again = before.clone();
    h.run(
        p,
        Event::Send {
            op: 3,
            payload: &mut again,
        },
    );
    assert_eq!(before, again);
}
