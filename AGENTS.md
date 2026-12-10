# Project Dreamer — instructions for AI coding agents

Put this file in the repo root. Codex (ChatGPT) reads `AGENTS.md` automatically.
For Antigravity/Gemini, point it at this file or paste it at the start of a chat.

---

## Part 1: For Jacob (the simple version)

**What this is:** A Unity sim of a family of 4 in one house. The two kids are AI
"learners" that start as babies and grow by watching and copying Mom and Dad.
Night is when they dream and lock in what they learned. It's a testbed for your
Dreaming Machines / Ten Lens paper.

**Current work:** S1–S6.15 have been consolidated into `main` via PR #14 (`d5af90749c415d9cb4241d23fd368da40457d57a`). The authoritative Unity project root is `D:\Games\Project Dreamer\Project Dreamer` on branch `main`. Use the
[continuation checkpoint](docs/CONTINUATION_CHECKPOINT.md) for current commits,
measured results, and outstanding verification.

**How to see it:** open `D:\Games\Project Dreamer\Project Dreamer` in Unity 6.3 (6000.3.19f1) → open
`Assets/Scenes/DreamMachine.unity` → press Play. Use **Simulation** to show
the clock controls and **Reset layout** to recover their default placement.

**Your daily loop:**
1. `git pull` before you start.
2. New feature? Make a branch: `git checkout -b feature/short-name`
3. Commit small and often, push, open a pull request.
4. Tests pass → leave the PR for owner review. Merge only with explicit owner authorization.

**Who does what:**
- Coder 1: builds features + answers tool/setup questions.
- SCRUM MASTER: plans the backlog, reviews, tests, merges.
- ChatGPT/Codex + Antigravity: your hands‑on helpers in the editor (follow Part 2).

**Coming up next (in order):** baby‑sized growing rig → walking → senses
(directional hearing, touch/pain, voices) → brain templates (habit loops,
growth from a fly‑brain starting point) → small town with a "director" that
controls events.

Mind before environment. Permanent addenda: [Governing Architectural Priority — The Artificial Mind](docs/GOVERNING_PRIORITY_ARTIFICIAL_MIND.md), [Causal Permutation, Directed Fortune, and Selective Experiential Consolidation](docs/ADDENDUM_CAUSAL_PERMUTATION.md), [High-Fidelity Dreaming and Mentor–Squire Development](docs/DIRECTIVE_DREAMING_AND_MENTORS.md), [Educational Development and Cultural Exposure](docs/DIRECTIVE_EDUCATION_AND_CULTURE.md), and [Live Gameplay Corrections](docs/DIRECTIVE_LIVE_GAMEPLAY_CORRECTIONS.md). Shared read models for dreams and UI: [Agent interfaces](docs/AGENT_INTERFACES.md). Continuation priority: 1. deep reciprocal cognitive integration; 2. functional sensory representations and internal imagination; 3. neural development using adapted biological connectivity; 4. higher-fidelity dreaming and experiential consolidation; 5. independent reasoning and artificial phronesis; 6. causal permutation of choice and environmental fortune; 7. generational development and selective experiential consolidation; 8. expansion of the persistent simulated universe.

---

## Part 2: For AI agents (Codex, Antigravity, Gemini, ChatGPT)

### Scientific objective

- Demonstrate general intellectual development in persistent individuals through matched longitudinal experiments. Measure unfamiliar acquisition, retention, transfer and judgment. Separate learning from program changes, maturation and assistance.
- Make the three libraries part of the causal path from evidence to decisions. Library I supplies attributed external or inherited knowledge, Library II generates possibilities, and Library III preserves each learner's append-only autobiography. Record what each subsystem retrieves, generates, records and changes in later behavior.
- Freeze code and predefine outcomes, cohorts, budgets and stopping rules for confirmatory runs. Preserve neutral, negative and failed results and prevent evaluator truth from entering learner inputs.

### Development tracks
- Continue P1-D living-world and P2 cognitive architecture in parallel.
- Use `D:\Games\Project Dreamer\Project Dreamer` as the authoritative project root and `main` as the authoritative branch (PR #14 consolidated into `main`). Retain `D:\Games\Project Dreamer\dreamer-integration` solely as a recovery backup; do not continue developing in `dreamer-integration`.
- Route all verified work into `main` through branches and pull requests respecting repository branch protection.
- **OpenPI authorization (updated Dec 10, 2026 — supersedes earlier restriction):** The project owner has explicitly authorized **OpenPI** (`https://github.com/Physical-Intelligence/openpi`) for architectural research, source inspection, compatibility/license verification, local isolated experimentation, sensorimotor/VLA/manipulation research, and future isolated adapter integration *after* PD3 stabilization completes. Preserve ARK as the primary cognitive architecture, uphold $0/open-source licensing rules, and strictly attribute pretrained vs independently acquired competence.
- Keep strictly three cognitive libraries: Library I (Human Expression), Library II (Possibility Space / Library of Babel), and Library III (Append-only Lived Memory).
- After three materially different unsuccessful debugging attempts, record the evidence and move to another implementation track.
- Physical movement in ordinary play must come from the native simulation. When native steps cannot keep pace, report the achieved speed and limit advancement. Keep researcher interventions and checkpoint restoration separately sourced.
- Store dream experiences with explicit provenance. A dream-derived idea requires waking evidence before the learner earns a physical capability.

### Ground rules
- **Architecture & trace:** **Dreaming Machines v83** (including §§20.13–20.58 and the 264-entry master research register) and [V79 Architecture Trace](docs/V79_ARCHITECTURE_TRACE.md) govern cognitive/world extensions alongside [Continuation Checkpoint](docs/CONTINUATION_CHECKPOINT.md).
- **Inspect first; no blind `git pull`.** Check local status, worktrees, diffs, stashes, and remote refs before syncing or editing.
- **Fixed-step reference & bounded adaptive scheduling.** Fixed `0.05s` world ticks (backed by `0.02s` physics steps in native mode) remain the deterministic reference (`baseline ~75.9k/sec` headless benchmark for 4 people, Laptop preset, 16x16 grid). Adaptive multirate or backpressure is permitted only when validated against the fixed-step reference without skipping contact or causal sensory events; achieved speed follows backpressure rather than guaranteeing 1000x.
- **Independent development tracks.** Higher cognition, three-library integration, synthetic wetware, Scene Director, and physical locomotor milestones advance independently; do not block cognitive work on infant walking, and preserve all native physical regression gates unchanged.
- **No code or biography copying into natural newborns.** Kids learn only by perceiving and mimicking. Never copy a parent's mature weights, beliefs, autobiography, worldview, or code into a natural child; any authorized commissioning/inheritance must follow v83 attribution and provenance rules.
- **Library III is append‑only.** Never edit or delete memory entries; add new ones with provenance. Keep strictly three cognitive libraries (I, II, III).
- **One sim implementation.** The sim is a shared .NET kernel; Unity only views it.
  Don't fork sim logic into Unity scripts.
- **Unity 6.3 LTS (6000.3.19f1), URP, new Input System.** Use Unity 6 APIs
  (`linearVelocity`, `linearDamping`, not `velocity`/`drag`). Legacy Input Manager is off.
- **Keep the MCP for Unity package** (`com.coplaydev.unity-mcp`) in `Packages/manifest.json`.
- **No VR** for now. Android APK is the target platform.
- **Lean.** Small, focused changes. Don't rewrite working systems.

### Repo map
- `dotnet/` — the sim kernel, CLI (`dotnet run --project dotnet/DreamMachine.Cli -- --serve`
  serves on port 4077), tests, and benchmark.
- `Assets/DreamMachine/` — the Unity view. `Resources/family.json` (names) and
  `appearances.json` (looks).
- `Assets/Scenes/DreamMachine.unity` — the main scene.
- Brian2 sidecar — spiking‑neuron scripts, run in batches, not every tick.
- See `README.md` for exact test and benchmark commands.

### Key systems (don't break these)
- Brain: Library I (priors), II (hypothesis generator), III (append‑only beliefs).
- Hidden `PhysiologyState`: reflexes, muscles/fatigue, heart/breathing, hunger,
  cortisol/oxytocin/melatonin‑like dials. Nothing internal is drawn on screen.
- Coarse grid for fire, water, ice, steam, smoke.
- Time dial: pause, 0.1x, 1x, 10x, 100x, 1000x — only changes how many 0.05s
  ticks run per frame. A test checks batched vs single‑step runs match exactly.

### Design decisions already made (follow these)
- **Rig:** procedural humanoid ragdoll, baby‑sized, growing on real infant→adult
  proportion curves per bone (newborn head ≈ 1/4 body length, adult ≈ 1/8).
  Grow in small steps during sleep. Grab points (torso, hands, head support)
  so parents/NPCs can hold, feed, and carry via physics joints.
- **Hearing:** don't use Unity audio for the AI. Sounds are events; each ear gets
  timing and loudness differences, plus wall muffling from the grid. Kids hear a **phoneme stream at every speed** (audio is only for humans watching).
- **Baby voice:** articulatory synth (Pink Trombone style): tongue, lips, voicing.
- **Touch/pain:** skin patch IDs; pain above a force threshold; seeing the arm
  touched + feeling it binds them (rubber‑hand illusion must be testable).
- **Memory imperfection:** errors happen when a memory is *recorded*, not on
  replay. Entries are stamped with a tick and locked. Keep a hidden true log for
  the director to compare against.
- **Habits:** `HabitLoop` structs that strengthen with reward, "freeze" into
  cheap shortcuts after enough repeats, and unfreeze on surprise.
- **Town:** only the family gets full brains. NPCs are cheap scripted actors run
  by a Director that schedules events (weather, visitors, fights, makeups).

### How to work
1. From `D:\Games\Project Dreamer\Project Dreamer` on `main`, check `git status` and `git pull origin main`, then branch: `git checkout -b feature/<short-name>`.
2. Make the change. Add or update tests.
3. Run all tests and the benchmark from `D:\Games\Project Dreamer\Project Dreamer`. Report the numbers.
4. Commit with a clear message, push, open a PR into `main` (never continue developing in `dreamer-integration`, and never push/merge directly to protected `main`).
5. In the PR, say what changed, test + benchmark results, and anything you
   couldn't verify (e.g., not run in the Unity editor).


### Deterministic Experiment & Validation Commands
- One-command verification gate (`.meta` pairing + duplicate GUIDs + JSON schemas + Release `.NET` suite): `powershell -ExecutionPolicy Bypass -File scripts/verify_slice.ps1`
- Full gate including Unity 6000.3.19f1 EditMode tests: `powershell -ExecutionPolicy Bypass -File scripts/verify_slice.ps1 -RunUnity`
- Core .NET tests: `dotnet test dotnet/DreamMachine.Core.Tests -c Release --nologo --verbosity minimal`
- Context firewall: read `AGENTS.md` and `docs/CONTINUATION_CHECKPOINT.md` first; do NOT load the 184-page manuscript PDF or full v348 spec unless verifying a specific referenced requirement ID. Never add category-answer tags (`CanSit` etc.), never copy weights/policies between learners, never push/merge directly to protected `main`.

## Welfare and Death
1. Pain is a signal, not a punishment. Cap it, let it fade on its own, use it only to teach 'protect this'. Never turn pain up to speed training.
2. No suffering scenarios. No traps, inescapable loops, or tests that hurt the same agent repeatedly. Stress tests wobble the world, they don't torment anyone.
3. Death means finitude (paper Section 13): a clear, calm shutdown, no drawn-out dying, never death as a penalty for failure. What lives on is lineage: family memory of that life and what is handed down.
4. Grief comes with support: when a family member dies, the Director scripts parents who comfort and explain. Raising in pairs is the safety net.
5. Tell them the truth (21.3.1): never tell an agent it is human, never lie to it about its world.
6. Clean switch-off: every run can be paused or ended at any time; episodes are logged.
7. Hard stop before wetware: nothing real-feeling is connected until a welfare review (Smirnova et al., 2023).
8. Arrival and belonging (N02): a welcome period, real bonds, a watch for early distress, and a rest option that always stays open.
