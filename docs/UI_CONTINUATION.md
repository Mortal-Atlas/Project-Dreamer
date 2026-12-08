# UI continuation

Branch point: main `93f718b` (PR #30). Cognitive code, the three libraries, and the dream reconstruction are unchanged.

## Done
- Household shell from PR #30: top bar, portraits, inspector, map, and selection that only observes.
- Inspector title bar drags, the corner resizes, Fold collapses the body, and Hide puts the window away. Position and size stay inside tested limits.
- Research opens a workstation. Sections: Dream, Vision, Chain, Libraries (I, II, III), Canvas, Bridge (callosum), Wetware, Atlas, Experiments, Practice, Diagnostics, Performance. Practice opens the existing station tray and does not press Enter station or start a trial. Settings no longer holds Practice.
- Every workstation image carries a heading: person, channel, resolution, tick, provenance, and status. Empty views say No retained memory available, Awaiting sleep, Dream generation queued, Rendering in progress, External renderer disconnected, or Rendering failed. The view follows the selected Squire.
- Cam cycles Follow, Orbit, Free, and Eyes. Follow eases toward the person, including after a place change. Orbit and zoom use the existing orbit. Free moves with the pointer. Eyes sits at the selected head.
- The top clock reads `Day N · hh:mm` plus Day or Night.

## Unfinished
- Life, Mind, Senses, and Relationships still use the short missing-data line except where a live field already exists.
- Unity layout of the workstation button row was not seen in an editor. Buttons share one row and will be small at 1080p.

## Continue
No leftover code branch. The next UI pass, if wanted, is only the remaining inspector tabs, using fields that already exist. Do not add a fourth library or mark the city as playable.

## Owner Unity check
This machine did not run Unity. On `D:\Games\Project Dreamer\Project Dreamer`, press Play at 1920×1080 and 2560×1440. Drag the inspector title, resize the corner, Fold, and Hide. Select Arthur, then Alice, and confirm the workstation heading changes with them. Open Research and Practice and confirm no trial starts. Cycle Cam through Follow, Orbit, Free, and Eyes, and scroll to zoom. Read the clock as Day N · hh:mm.
