# Local nightly dream generation

Launch Unity or the desktop player with `-dreamer-night-spool <directory>` to enable the optional local worker. At the household's night transition, Dreamer publishes one snapshot for the eligible learners after reconstructing their procedural dream imagery. The request binds the episode, learner IDs, and snapshot SHA-256. A repeated episode cannot enqueue the same request twice. The spool retains at most four published night requests. Archive finished folders outside the spool to free space.

Build the Release CLI and run the worker using the Python environment for the existing LTX backend. The worker connects only to the local ComfyUI port.

```powershell
dotnet build dotnet/DreamMachine.Cli -c Release
python tools/nightly_dream.py <directory> --cli dotnet/DreamMachine.Cli/bin/Release/net8.0/DreamMachine.Cli.dll --ffmpeg <path-to-ffmpeg> --prompt "A quiet reconstruction of a remembered room" --watch
```

The worker processes one request at a time and uses the small generation profile. It checks the input checkpoint, exports each learner's bound dream seed, and submits the result to the existing verified intake. The clip and manifest stay beside a separate derived checkpoint. `complete.json` identifies that checkpoint and labels the prompt as researcher-configured. Failures retain the procedural source and status. The live household keeps running and the worker leaves its save files untouched. In-place import and waking review of a late result are separate work.

The rendered household published two nights at simulated ticks 721 and 1760 with both learners eligible. The snapshot hashes matched their manifests. The local ComfyUI port refused the connection, so the worker kept both jobs pending and left both procedural snapshots readable. The existing CLI exported all four learner-night PPM inputs from those snapshots and gave each a distinct bound-image digest. End-to-end generation and verified intake on an active local backend still need a measured run.
