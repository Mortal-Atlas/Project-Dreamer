# Town episodes

**Pending welfare review.** `LostEpisode.Enabled` defaults to off. Do not turn it on until the Psychology Professor signs this script.

## Location loading

`LocationLoader` follows an `Outing`. While travel ticks remain, the next location is preloaded and the current one stays loaded. On arrival the previous location is unloaded. If `MediaCache` has no geometry for that scene name, `UsingPlaceholder` is set and `LocationSceneLoader` builds a plane and a cube. `Assets/ThirdParty` stays git-ignored. A holiday decoration id is an optional overlay, not a new scene.

Scenes used here, besides the existing home scene which this change does not edit:

| Place | Scene name |
| --- | --- |
| Home | `home` (door only; the room scene stays `DreamMachine`) |
| Street / stroller route | `street` |
| Store | `store` |
| Playground / woods edge | `playground` |
| School, bus, beach, alley, mall | same scene id, already in Editor Build Settings |

`Follow` preloads that set id while travel ticks remain and calls `GoTo(setId, spawn, blend)` on arrival. `GoTo` runs the door blend hand-off and `AmbienceHook.Notify`. The audio branch can point that hook at `AmbienceDirector.TransitionTo`. That type is not in this branch.

## Lost child

This is an accidental crowd separation. The parent does not hide or test the child. It can happen only to a squire who can already walk and talk (`TownContract.WalkStage`). Infants and crawlers never enter it. It can happen once per child. Jacob can set `Enabled` false. `preview: true` runs the beats without using up that once.

The hard cap is 3600 ticks, three sim minutes at 0.05 s. If distress reaches 0.55 before it settles, the parent is reunited on that tick.

The parent is always visible to the director and never farther than 6 metres. The script keeps them at 3 metres until reunion, then 0.5 metres. The helper is a uniformed store worker (or a parent who has their own children). The helper stays where they found the child, calls and looks for the parent, and never touches or leads the child. There is no dangerous stranger.

### Beats and lines

1. **Separated.** Crowd passes between parent and child. Parent: "I'm right here." Child may feel a short scare. Distress starts at 0.35 and is capped at 1.
2. **Helper.** Store worker kneels to the child's height and stays put. Worker: "You're safe. We'll look for your parent together." Worker does not take the child's hand and does not walk them anywhere.
3. **Reunion.** Parent reaches the child and hugs. Parent: "I see you. I'm here." No scolding.
4. **Explain.** Parent: "If we get split up, stay put and ask a helper." Distress fades by half each later step until it is under 0.2.
5. **Log.** The episode is an emotional pinned memory (`what` 4101) unless this was only a preview.

## Asset notes

The Quaternius house interior pack is listed as CC0 but still needs its License.txt checked before use. VRoid AvatarSample A, B, and C must not feed the offspring blender. Only the CC0 beta samples, or Jacob's own models, may be used as a blend base.
