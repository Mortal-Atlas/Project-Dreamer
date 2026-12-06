# Location sets

Open `Assets/Scenes/Sets/street.unity` in Unity 6.3 and press Play.

You start on the street. Walk with W A S D. Q and E turn you, or hold the right mouse button and move the mouse. Walk into a doorway. The next place loads behind the door, the view fades through white, and the street unloads. Each other set has a door back.

Street, store, and playground use CC0 models (Kenney, and one AI-generated playground pack) drawn with the toon shader. School, bus, beach, alley, and mall are grey boxes with floors, walls, doors, and spawn points. The bus is a yellow cabin, not the Quaternius bus. Home is only a door on the street. That room is built elsewhere, so walking into the home door logs a line and stays on the street.

Empty markers, ready for later art: `ArtSlot_Balloons`, `ArtSlot_Banners`, `ArtSlot_PartyHats` on the street, `ArtSlot_TrashBags` in the alley, `ArtSlot_Atrium` in the mall.

The floor colliders are walkable. Navmesh and occlusion are not baked here, because Unity was not opened. In the editor you can bake a NavMesh on the floor and occlusion on the static walls. Lighting is a warm sun plus a realtime reflection probe, with ACES, a light bloom, and a vignette.
