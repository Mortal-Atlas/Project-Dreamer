# Acceptance checklist

Researcher-facing. Authoritative project: `D:\Games\Project Dreamer\Project Dreamer`, Unity 6.3 (6000.3.19f1), scene `Assets/Scenes/DreamMachine.unity`. One household `WorldSimulation`. Lost-child stays **off** (`LostEpisode.Enabled` defaults false; owner override, still pending welfare review).

## Launch

1. Open the project in Unity 6.3. Open `Assets/Scenes/DreamMachine.unity`. Press Play.
2. If the life-choice overlay appears, choose **New Life**. That starts Day 1, tick 0. Do not rely on an old save.
3. Open **Life & experience** (top bar). **Simulation** sets the clock. **Reset layout** restores panel positions.
4. Leave speed at **1x** to watch the walk. **5x** or **10x** shortens wall-clock time. The sim day is **52 seconds** (awake until 36s, then night).

## Watch one ordinary outing

No button is required. **Outing** on the Life panel forces a trip if they are home, or cancels it if they are already out.

| Sim time | What you should see |
| --- | --- |
| 0–4s | Phase `Home` or `Deciding`. Destination `home`. |
| ~4–6s | Phase `Preparing`. Activity mentions dress, a care check, and a stroller (newborns cannot walk). |
| ~6s | Departure. Phase `Leaving` / `Traveling` / `AtLocation`. Destination `street`. Parents carry both children out the **south door** (bodies move to about z = −5). Mentor line appears (Ollama `qwen2.5` if localhost:11434 answers within a few ticks; otherwise the scripted line "I'm right here with you."). |
| ~14s | Destination `store`. Bodies shift toward the store marker (east of the door). |
| ~22s | Destination `playground`. |
| ~30s | Destination `home`. Phase `Returning`, then `Home`. Log line records the return and a learned outing value. |
| 36s (night) | Sleep consolidation writes `dream:outing:day1`. The Life panel shows `Dream replay · ...` for the focused child. |

That first departure is about **6 seconds** of simulated time after morning starts (well under one sim-hour; the whole day is 52 sim-seconds). At 1x, expect the door crossing a few seconds after New Life. At 5x–10x, a couple of wall-clock seconds if the frame budget keeps up.

Caregiving (discomfort, crying, hunger ≥ 0.82, energy ≤ 0.20) shows phase `Delayed`, a reason, and `cancelled departures i/2`. Each hold is at most **4s**. After **2** cancels the family leaves anyway. A low learned value (under 0.30) uses the same cap. The next morning's decision text includes that learned value.

Confirm in the panel:

- Destination, activity, and phase (deciding / preparing / leaving / traveling / at-location / returning / home).
- Delay or cancel reason when those happen.
- Outing log (last four lines).
- Mentor line.
- After return, Library III grew (`outing:street:day0`, `outing:store:day0`, `outing:playground:day0`, `outing:return:day0`).
- After night, the dream replay line.

Street, store, and playground are `LocationLoader` scene ids (`street`, `store`, `playground`). If those set scenes are not in the loaded house, the walk is still physical in the household yard and the panel names the place. Placeholder geometry is honest: missing set packs are not invented rooms.

## Lost child

Do not enable it. `docs/TOWN_EPISODES.md` still marks the script pending welfare review. The owner override keeps `LostEpisode.Enabled = false`.

## What this build does and does not claim

Integrated on the household sim and visible without a separate town demo:

- Family travel schedule (home → street → store → playground → home), stroller for infants, parent always present.
- Parent choice text from schedule, curiosity, learned outcome, and weather. Logged into each child's Library III.
- Bounded care delay, retry, and cancel cap. Researcher force / cancel on **Outing**.
- Mentor dialogue on the household tick, with scripted fallback when Ollama is down.
- Return memory, learned value, and a night dream note that replays the trip.

Already in the kernel or editor menus, not a new system in this pass (treat as partial if the household panel does not show them): artificial corpus callosum, shared mental canvas, experience buffer, symphonic streams, festival PlayMode host, full 3D linguistic atlas (editor window **Dream Machine → Linguistic Observatory**), Scene Director festival venue. Do not start `FestivalPlayModeCommissioning` as a second sim if you are judging the household outing.

Unity PlayMode was **not** run in the integration environment if the checklist's test log says the editor was missing. The PlayMode test `OrdinaryHouseholdLeavesTownAndReturnsWithAMemory` is in `RuntimeRecoveryPlayModeTests` for a local editor run.
