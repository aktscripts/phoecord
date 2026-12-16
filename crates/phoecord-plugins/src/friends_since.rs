//! Show only dates Discord supplied for current friends. No API requests or disk storage.
use phoecord_core::{
    Event, EventKind, Host, Manifest, MenuEntry, MenuKind, Plugin, UiEvent, Val, Verdict,
};
use std::collections::HashMap;
use std::sync::Mutex;

const ENTRY: &str = "friends_since_date";
#[derive(Default)]
struct Dates {
    owner: Option<u64>,
    by_friend: HashMap<u64, String>,
}

// Keep the calendar date as supplied. Never guess from an account creation date.
fn calendar_day(raw: &str) -> Option<&str> {
    let date = raw.get(..10)?;
    if !date.bytes().enumerate().all(|(i, b)| {
        if i == 4 || i == 7 {
            b == b'-'
        } else {
            b.is_ascii_digit()
        }
    }) || (raw.len() > 10 && raw.as_bytes()[10] != b'T')
    {
        return None;
    }
    let year: u32 = date[..4].parse().ok()?;
    let month: usize = date[5..7].parse().ok()?;
    let day: u8 = date[8..].parse().ok()?;
    let leap = year.is_multiple_of(4) && (!year.is_multiple_of(100) || year.is_multiple_of(400));
    let max = [
        0,
        31,
        if leap { 29 } else { 28 },
        31,
        30,
        31,
        30,
        31,
        31,
        30,
        31,
        30,
        31,
    ];
    (year >= 2015 && day > 0 && day <= *max.get(month)?).then_some(date)
}

impl Dates {
    fn update(&mut self, row: &Val, removed: bool) {
        let Some(id) = row.id_at(&["id"]).or_else(|| row.id_at(&["user", "id"])) else {
            return;
        };
        let kind = row.get("type").and_then(Val::as_i64);
        if removed || kind.is_some_and(|k| k != 1) {
            self.by_friend.remove(&id);
        } else if kind == Some(1)
            && let Some(since) = row.str_at(&["since"]).and_then(calendar_day)
        {
            self.by_friend.insert(id, since.to_owned());
        }
    }
}

pub struct FriendsSince {
    manifest: Manifest,
    dates: Mutex<Dates>,
}

impl Default for FriendsSince {
    fn default() -> Self {
        let mut m = Manifest::new(
            "friends_since",
            "FriendsSince",
            env!("CARGO_PKG_VERSION"),
            "Right-click a user to see the friendship date supplied by Discord.",
        );
        m.vencord = Some("FriendsSince".into());
        m.authors = vec!["aktscripts".into()];
        m.menu = vec![
            MenuEntry::new(ENTRY, "menu-friends-since")
                .with_icon("Clock")
                .in_menu(MenuKind::User),
        ];
        Self {
            manifest: m,
            dates: Mutex::default(),
        }
    }
}
impl Plugin for FriendsSince {
    fn manifest(&self) -> &Manifest {
        &self.manifest
    }
    fn wants_gateway(&self) -> bool {
        true
    }
    fn wants(&self, event: &EventKind) -> bool {
        match event {
            EventKind::Dispatch { name } => matches!(
                *name,
                "READY" | "RELATIONSHIP_ADD" | "RELATIONSHIP_UPDATE" | "RELATIONSHIP_REMOVE"
            ),
            EventKind::Ui { name } => *name == "user_menu_action",
            _ => false,
        }
    }
    fn on_event(&self, host: &mut dyn Host, event: Event<'_>) -> Verdict {
        let owner = host.self_id();
        let mut state = self
            .dates
            .lock()
            .unwrap_or_else(std::sync::PoisonError::into_inner);
        match event {
            Event::Dispatch {
                name: "READY",
                payload,
                ..
            } => {
                *state = Dates::default();
                state.owner = payload.id_at(&["d", "user", "id"]).or(owner);
                if let Some(rows) = payload.at(&["d", "relationships"]) {
                    for row in rows.as_list() {
                        state.update(row, false);
                    }
                }
            }
            Event::Dispatch { name, payload, .. } if owner.is_some() && owner == state.owner => {
                if let Some(row) = payload.get("d") {
                    state.update(row, name == "RELATIONSHIP_REMOVE");
                }
            }
            Event::Ui(UiEvent::UserMenuAction {
                entry: ENTRY,
                user_id,
                ..
            }) => {
                let date = state
                    .by_friend
                    .get(&user_id)
                    .filter(|_| owner.is_some() && owner == state.owner)
                    .cloned();
                drop(state);
                let title = host.t("menu-friends-since", &[]);
                let body = date.unwrap_or_else(|| host.t("friend-date-unavailable", &[]));
                host.notify(&title, &body);
            }
            _ => {}
        }
        Verdict::Pass
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn dates_are_real_and_bounded() {
        assert_eq!(calendar_day("2024-02-29T12:34:56Z"), Some("2024-02-29"));
        for s in [
            "",
            "2023-02-29",
            "2024-09-31",
            "2024-13-01",
            "2024-01-00",
            "💬2026-01-01",
        ] {
            assert!(calendar_day(s).is_none());
        }
    }
}
