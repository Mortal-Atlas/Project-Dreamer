# Memory budget

Each person has a byte budget. The world has one too. The numbers default to 50 MB per mind and 100 GB for the world, and both can be changed. Nothing in the night step allocates. An 80-year run steps once per simulated day, not once per 0.05 s frame.

## What is stored

Library I and Library II are fixed tables of priors and hypotheses. They are filled at birth and do not gain slots as the person ages.

Library III stores events: who, what, tick, and a feeling. It does not store raw sensory frames. A night writes a new gist entry for the day. It does not rewrite an old event's who, what, or tick. Details that are not protected lose importance each night. Emotional, first-time, repeated, and recalled events are protected. A pin, such as a stove burn or a parent's face, never fades.

If the event table is full, the oldest unprotected events are released only after a new summary gist has been written. The household's older string-based Library III is unchanged and is not this table.

Habits use the existing `HabitLoop`. When the active list is full, the weakest habit is replaced. The replaced one is kept as a faint dormant copy. High stress can bring that copy back. Low stress cannot.

The hidden true log is a fixed list. When it is full, the oldest entries fold into a checkpoint. When the checkpoint list is full, the oldest checkpoint is replaced.

Books are stored once on the world. A mind holds a book id and its own note code.

Sleep also calls `RegionCircuit.Prune` so weak synapses drop only at night, same as the brain-template rule.

`MemoryBudgetReadout` copies the usage numbers for a future console. It does not draw them.

## Memory Replay (user-facing)

Jacob needs to read, listen to, revisit, and see any squire's old memories without hunting through tables. Library III does not keep raw pictures or sound. A replay is a reconstruction. `MemoryReplayIndex` is read-only. It picks the checkpoint at or before the event, then the event span from that checkpoint to the memory. A later sim run can play that span again from the same records, so the scene comes back the same way. Voices are not stored. They would be spoken again from the utterance and mouth events that belong to those ticks. A gist, or a detail that has faded, is marked hazy and should be shown as a summary only. A pin is marked full. The request also carries the hidden true-log code for that tick when one is still in the log, so Jacob can see what the squire remembers next to what actually happened.

The index can list a squire by day, search a who or what code, and filter by person, place, holiday, feeling, pin, and library I, II, or III. Bookmarks belong to Jacob. They are not written into the mind. `MemoryReplayView` is a large timeline with Read, Listen, Revisit, and See buttons and filter chips. The buttons only record which one was pressed. Mouse and touch both hit those buttons. Nothing in a search changes the mind's bytes or content hash.

## Tests

`MemoryBudgetTests` runs a family of four for 80 years of 360 days. After every day it checks each mind and the world against the caps. The two pins are still present with their original ticks. Library I is the same size at the end as at the start. One shared book stays one book. A second test fills the habit list, parks the weakest, and brings it back only under high stress.

## Gaps

The household tick does not call this world. The 50 MB cap is an accounting limit; the tables themselves are small fixed arrays, so a mind never tries to store 50 MB of events. Checkpoint replacement drops the oldest folded truth. Dormant habits are few and can themselves be overwritten when that list is full. The readout is not on the screen. Replay does not resimulate the house yet, and it does not play audio. A faded memory is only a flag. The view is not in the scene. Place and holiday are fields on a record. Older records leave them at zero. The true code is shown only while that tick is still in the bounded log.
