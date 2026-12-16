//! A position in the queue lets us invalidate a mark without scanning other IDs.
//! Trim empty slots at the front and compact in bulk to bound memory under churn.
use std::collections::{HashMap, VecDeque};

#[derive(Default)]
pub(super) struct MarkMap<T> {
    items: HashMap<u64, (usize, T)>,
    order: VecDeque<Option<u64>>,
    base: usize,
}

impl<T: PartialEq> MarkMap<T> {
    pub(super) fn get(&self, id: u64) -> Option<&T> {
        self.items.get(&id).map(|(_, mark)| mark)
    }

    pub(super) fn ids(&self) -> impl Iterator<Item = u64> + '_ {
        self.order.iter().flatten().copied()
    }

    pub(super) fn iter(&self) -> impl Iterator<Item = (u64, &T)> {
        self.items.iter().map(|(&id, (_, value))| (id, value))
    }

    pub(super) fn remove(&mut self, id: u64) -> Option<T> {
        let (pos, mark) = self.items.remove(&id)?;
        self.order[pos.wrapping_sub(self.base)] = None;
        self.trim();
        Some(mark)
    }

    pub(super) fn set(&mut self, id: u64, mark: T, cap: usize) -> bool {
        use std::collections::hash_map::Entry;
        let pos = self.base.wrapping_add(self.order.len());
        match self.items.entry(id) {
            Entry::Occupied(mut e) => {
                if e.get().1 == mark {
                    return false;
                }
                let (old, _) = e.insert((pos, mark));
                self.order[old.wrapping_sub(self.base)] = None;
            }
            Entry::Vacant(e) => {
                e.insert((pos, mark));
            }
        }
        self.order.push_back(Some(id));
        while self.items.len() > cap {
            if let Some(oldest) = self.order.pop_front().expect("one slot per live mark") {
                self.items.remove(&oldest);
            }
            self.base = self.base.wrapping_add(1);
        }
        self.trim();
        true
    }

    fn trim(&mut self) {
        while self.order.front() == Some(&None) {
            self.order.pop_front();
            self.base = self.base.wrapping_add(1);
        }
        // Leave room for bursts of edits without growing past twice the live size.
        if self.order.len() > 2 * self.items.len().max(32) {
            self.order.retain(Option::is_some);
            self.base = 0;
            for (pos, id) in self.order.iter().flatten().enumerate() {
                self.items.get_mut(id).expect("live mark").0 = pos;
            }
        }
    }

    pub(super) fn clear(&mut self) {
        self.items.clear();
        self.order.clear();
        self.base = 0;
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn same_value_keeps_order_changed_value_moves_to_back() {
        let mut m = MarkMap::default();
        m.set(7, 1, 2);
        m.set(8, 2, 2);
        assert!(!m.set(7, 1, 2));
        assert_eq!(m.ids().collect::<Vec<_>>(), [7, 8]);
        assert!(m.set(7, 3, 2));
        assert_eq!(m.ids().collect::<Vec<_>>(), [8, 7]);
        m.set(9, 4, 2);
        assert_eq!(m.get(8), None);
        assert_eq!(m.remove(7), Some(3));
        assert_eq!(m.remove(7), None);
        assert_eq!(m.ids().collect::<Vec<_>>(), [9]);
        m.clear();
        assert_eq!(m.iter().count(), 0);
    }

    #[test]
    fn mixed_operations_match_original_order_and_eviction() {
        let mut m = MarkMap::default();
        let mut reference = Vec::new();
        let mut seed = 71_u64;
        for _ in 0..20000 {
            seed = seed.wrapping_mul(6364136223846793005).wrapping_add(1);
            let id = seed >> 58;
            let value = seed % 5;
            let cap = (seed >> 8) as usize % 65;
            let old = reference.iter().position(|&(k, _)| k == id);
            if seed % 7 == 0 {
                assert_eq!(m.remove(id), old.map(|i| reference.remove(i).1));
            } else {
                let changed = old.is_none_or(|i| reference[i].1 != value);
                if changed {
                    if let Some(i) = old {
                        reference.remove(i);
                    }
                    reference.push((id, value));
                    reference.drain(..reference.len().saturating_sub(cap));
                }
                assert_eq!(m.set(id, value, cap), changed);
            }
            assert!(
                m.ids()
                    .map(|k| (k, *m.get(k).unwrap()))
                    .eq(reference.iter().copied())
            );
            assert_eq!(m.iter().count(), reference.len());
        }
    }

    #[test]
    fn a_hot_key_does_not_grow_the_queue_or_disturb_older_marks() {
        let mut m = MarkMap {
            base: usize::MAX - 2,
            ..MarkMap::default()
        };
        m.set(0, 1, 2);
        for value in 0..10000 {
            m.set(1, value, 2);
            assert!(m.order.len() <= 64);
            assert!(m.ids().eq([0, 1]));
        }
        m.set(2, 3, 2);
        assert!(m.ids().eq([1, 2]));
        assert_eq!(m.remove(1), Some(9999));
    }
}
