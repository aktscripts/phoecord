//! Standalone comparison with the previous queue at the 8,192-entry cap.
//! Build with rustc --edition 2024 -O scripts/bench_marks.rs
#[path = "../crates/phoecord-plugins/src/message_logger/mark_map.rs"]
mod mark_map;
use std::{
    collections::{HashMap, VecDeque},
    hint::black_box,
    time::Instant,
};

const CAP: usize = 8192;
const STEPS: u64 = 20000;

#[derive(Default)]
struct Original {
    items: HashMap<u64, u64>,
    order: VecDeque<u64>,
}
impl Original {
    fn set(&mut self, id: u64, value: u64) {
        if self.items.get(&id) == Some(&value) {
            return;
        }
        if self.items.insert(id, value).is_some() {
            self.order.retain(|&known| known != id);
        }
        self.order.push_back(id);
        while self.items.len() > CAP {
            if let Some(k) = self.order.pop_front() {
                self.items.remove(&k);
            }
        }
    }
}

fn measure(mut set: impl FnMut(u64, u64), fresh: bool) -> u128 {
    for i in 0..CAP as u64 {
        set(i, 0);
    }
    let start = Instant::now();
    for i in 1..=STEPS {
        let key = if fresh {
            CAP as u64 + i
        } else {
            i * 2143 % CAP as u64
        };
        set(black_box(key), i);
    }
    start.elapsed().as_micros()
}

fn main() {
    for fresh in [false, true] {
        let mut old = [0; 5];
        let mut new = [0; 5];
        for i in 0..5 {
            let mut before = Original::default();
            let mut after = mark_map::MarkMap::default();
            old[i] = measure(|k, v| before.set(k, v), fresh);
            new[i] = measure(
                |k, v| {
                    after.set(k, v, CAP);
                },
                fresh,
            );
            assert!(after.ids().eq(before.order.iter().copied()));
            assert!(after.iter().all(|(k, v)| before.items.get(&k) == Some(v)));
            assert_eq!(after.get(0), before.items.get(&0));
            after.remove(0);
            after.clear();
        }
        old.sort();
        new.sort();
        println!(
            "fresh={fresh} median {STEPS} operations in us, original {} local {}",
            old[2], new[2]
        );
    }
}
