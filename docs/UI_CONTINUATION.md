# UI continuation

Branch point: main after the unified household shell. Cognitive code, the three libraries, and the PR #29 dream reconstruction are unchanged.

## Done
- One theme (`UiTheme`) and a household shell: top bar (name, sim day and seconds, day/night, pause, 1x 2x 5x, location, Map, Research, Settings, Save), bottom portraits for Merlin, Marie, Arthur and Alice, and a right-hand inspector.
- The old corner button row is hidden. World name labels and the yard banner are cleared while the shell is up. Research still opens the existing hub. Settings still opens audio, the clock tray, and practice. Those do not start an experiment.
- Portrait or body click only changes the observed person. Tabs read live records. Hygiene, mood, intention, and destination say they are missing. The map lists home, street, store, and playground, and marks BattleSummoner city as not built.
- Follow camera looks at the selected person after the existing orbit pass.

## Unfinished
- The inspector is not dragged or resized. Tabs other than Overview, Memories, Dreams, and a short physical line are `No data yet`.
- First-person and free spectator cameras are not separate modes. Location changes do not animate a transition.
- Visual headings such as `Arthur — Left Eye — Live` are not on every camera. Black squares in the old hub are not all replaced.
- The research workstation is the existing hub, not a separate room of tools.

## Continue
Work on `cursor/unified-shell-76e2` history, then a branch `ui/continuation-inspector` for drag, resize, and the remaining tabs using only fields that already exist. Do not add a fourth library or mark the city as playable.

## Owner Unity check
This machine did not run Unity. On `D:\Games\Project Dreamer\Project Dreamer`, press Play and check 1920×1080 and 2560×1440: the world is visible, the top and bottom bars do not cover each other, selecting Arthur by portrait and by body only moves the ring, Research opens the hub without starting a run, and Save still writes.
