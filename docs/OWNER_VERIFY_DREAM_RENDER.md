# Owner verification: dream render

Start from main after this pull request. The household project is `D:\Games\Project Dreamer\Project Dreamer`. ComfyUI stays on port 8197. The lightweight preset is 320x180, 8 fps, 17 frames.

## What the Dream page should show

Three labeled views, only on the Dream tab: RECALLED (a stored eye keyframe), IMAGINED (a short composite of those keyframes), and EXTERNAL (the LTX mp4, when a job has finished). If no eye keyframe was retained, the page says so and does not paint colored rectangles. `Archive render status: unavailable` together with `Dream missing: active-dream` means no progressive dream session was opened and no imagined frame was queued. HTTP 200 does not by itself start a job.

The long setup paragraph is not drawn across the world. The sleep caption stays a short line. Setup steps stay in this file. The hub body scrolls inside the panel.

## Why it used to stay unavailable

HTTP 200 on `/system_stats` only means the port answers. Sleep wrote a procedural episode and never submitted a workflow, so pending renders stayed 0. Cycling the preset changed a label and did not enqueue a job. Video status stays unavailable until a validated mp4 is archived.

## Sleep, auto-submit, and play

1. Start ComfyUI with the LTX checkpoint and the T5 encoder visible to `/models/checkpoints` and `/models/text_encoders`:
   `python main.py --listen 127.0.0.1 --port 8197 --disable-all-custom-nodes --cpu-vae --lowvram --reserve-vram 1.0`
2. Open `Assets/Scenes/DreamMachine.unity` and press Play.
3. Let a Squire sleep through a night. A grounded dream (perceived color patches plus a lived source record) is queued without a manual export.
4. Open **Research hub**, **Dream**. The status line moves through queued, submitted, progress percent, then complete, or failed with a reason and a retry count. Performance shows the pending count while the job is queued. The dream picture is hidden on other tabs.
5. Confirm the file under `%USERPROFILE%\AppData\LocalLow\<company>\<product>\dream-renders\<squire>\<episode>.mp4`. It is non-zero, decodable, and tied to that Squire and episode.
6. On the Dream page press Play, Pause, Replay, and drag the scrub bar.
7. Save, quit, Play again, and Continue. Replay the same file from the Dream page.

## Disconnect

Stop ComfyUI while a job is queued. The hub shows retry-wait and the retry count. The episode is not deleted. Start ComfyUI again. The queue continues. Nothing in the sim should crash.

## Test render

**Test render** is a diagnostic. It uses the same queue and the current Squire's grounded episode. It does not invent a successful video when perceived frames are missing.

A real LTX video was not generated on the agent machine. The automated test used a local mock that returned a 16-frame, 2-second H.264 mp4.
