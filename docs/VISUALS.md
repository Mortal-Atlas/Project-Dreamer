# VISUALS.md — Look & Performance Spec (Project-Dreamer, Unity URP)

Goal: a warm, detailed anime look that holds frame rate on mid-range PC (target 60 fps @1080p) and stays usable on Android (target 30 fps).

## 1. Render pipeline (URP asset + renderer)
- Color space: Linear.
- Shadows: Soft shadows ON, 2 cascades, distance 40 m (PC) / 20 m (Android), 2048 map (PC) / 1024 (Android).
- Renderer features: SSAO (PC only; Android off), Decals off unless needed.
- SRP Batcher ON. GPU instancing ON for repeated props.
- MSAA 4x (PC) / 2x or FXAA (Android). Render scale 1.0 (PC) / 0.85 (Android).

## 2. Post-processing (one global Volume per scene)
- Tonemapping ACES, Bloom intensity ~0.3 threshold ~1.1, light Color Adjustments, Vignette ~0.2.
- Same profile across all locations so the world reads as one style.

## 3. Lighting
- One warm directional "sun" (key), cool skybox ambient, one reflection probe per area.
- Bake static lighting per scene; moving characters use Light Probes or Adaptive Probe Volumes.
- Seasons/holidays: APV lighting scenarios per season, not new scenes.
- Realtime additional lights: max 4 per object (PC), 2 (Android).

## 4. Characters (VRoid / VRM)
- Import with UniVRM 1.x; use URP MToon (shade color, rim light, thin outline).
- VRoid export: reduce polys, atlas textures, ≤ 8 materials, remove skin hidden under clothing.
- Face: drive A/I/U/E/O blendshapes + jaw from MouthState; smooth over ~3 frames; update only on-screen, near-camera faces.
- Animator Culling Mode: Cull Update Transforms (off-screen = no pose work).

## 5. Spring bones (hair & cloth)
- Starting values: Hair stiffness 0.8, drag 0.45, gravity 0.15. Cloth stiffness 1.2, drag 0.55, gravity 0.25. Tune per model.
- Colliders on head, neck, chest, upper arms, thighs; reuse the body capsules.
- Scale collider radius and gravity with body size (baby to adult).
- Disable spring bones beyond ~15 m from camera.

## 6. Body self-collision
- Capsule per segment, scaled with growth; ignore collisions only between directly joined segments.
- Human joint limits on every joint. No mesh colliders on characters.

## 7. Environments
- One scene per place (home, town chunks, store, mall, school, woods, beach, party), loaded additively in the background; keep current + next only.
- Town split into street-sized chunks; LODs on buildings; bake occlusion culling and navmesh per scene.
- Textures 1K–2K (no 4K/8K). Poly Haven textures on big surfaces (ground, roads, walls) so low-poly Kenney/Quaternius props sit well next to VRoid characters; give props the same toon shading/outline.
- Seasonal decorations as add-on prefab sets; one global shader value for leaf color and snow cover.

## 8. Crowds, audio, AI budgets
- Visitor pool: reuse a few character bases with outfit swaps.
- Full mentor brain only when near a squire or on screen; slower tick elsewhere.
- Live voice rendering (OnAudioFilterRead) for nearest 8 agents only.
- Local LLM (Ollama/Qwen): one model loaded, requests queued off the main thread; drop to 1.5B if fps falls while a mentor talks (7B ≈ 5 GB VRAM).
- Training videos: convert to pose data offline; never decode video in the sim.

## 9. Pass checks
Not run here. Unity 6.3 was not opened in the agent environment, so none of these boxes are checked.

How to run the frame check on your PC:

1. Open this project in Unity 6.3.
2. Choose **Dream Machine → Run Section 9 Frame Check**.
3. Wait until Play stops by itself. The Game view is the family scene plus three visitor rigs.
4. Read the console line that starts with `SECTION9`. It lists average frame time, the 95th percentile, draw calls, batches, and memory, then pass or fail. Pass needs the 95th percentile at or under the frame budget and draw calls at or under the cap.
5. The same row is written to `Logs/section9-frame.csv`. That folder stays off git. The console prints the full path.
6. In the editor this uses the PC budget (16.6 ms, 500 draw calls). An Android player build uses 33 ms and 200 draw calls. This menu does not make that build.
7. Leave the boxes below unchecked until you have read a run you trust.

- [ ] Profiler: ≤ 16.6 ms frame on PC test scene with family of 4 + 3 visitors; ≤ 33 ms on Android.
- [ ] Draw calls ≤ 500 (PC) / 200 (Android) in the town scene.
- [ ] Zero limb overlaps in the crawl/walk/fall test at newborn and adult size. The kernel rejects capsule overlap. The editor view of that test was not opened.
