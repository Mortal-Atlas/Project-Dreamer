# PD5 Mentor Motion Library

The library at `Assets/DreamMachine/Resources/mentor_motion.json` contains three upper-body motion references. These are engineered Mentor poses. The grounded controller supplies movement and planted feet. The existing humanoid mapping carries the shoulder and elbow poses into the Merlin and Marie VRMs when those models are available.

## Imported references

All three rows use the free Standard edition of Universal Animation Library by Quaternius (Paul Laulhé), CC0 1.0. CC0 permits redistribution. Only the sampled motion data is included. The source is the Godot glTF export in the public mirror at commit `e24c23cf2a1323488a3faa226ea7ea21f644b73e`. [Official pack and license](https://quaternius.com/packs/universalanimationlibrary.html) · [Pinned source mirror](https://github.com/J-Ponzo/gltf-universal-animation-library/tree/e24c23cf2a1323488a3faa226ea7ea21f644b73e)

| Source clip | Category | Body regions | Root motion | Source duration | Loop | Compatible rigs | Changes and required contacts |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `Walk_Loop` | Walk | Shoulders and elbows | Translation discarded | 1.33333 s | Yes | Segmented Mentor rig and mapped humanoid VRMs | Sample anatomical shoulder pitch and elbow flexion at 24 normalized phases. Align phase to the forward right foot. Ground and stance-foot IK provide support. |
| `Jog_Fwd_Loop` | Jog reference | Shoulders and elbows | Translation discarded | 0.91667 s | Yes | Segmented Mentor rig and mapped humanoid VRMs | Same extraction, phase alignment, and support as Walk. Blend from the walk reference using actual horizontal speed. |
| `Idle_Talking_Loop` | Conversation | Shoulders and elbows | Translation discarded | 2.91667 s | Yes | Segmented Mentor rig and mapped humanoid VRMs | Sample 24 normalized phases. Blend during audible speech. No hand contact is implied. Carrying and reaching retain priority at the hands. |

The glTF SHA-256 is `00c8f17a798c14e6d544a62a6c095036d414e2b485377afdddfb1879bb6402f3`. Its binary buffer SHA-256 is `6e65377d81558333c4093dbb144a48fd19019343d82b1a3a7992a98ec0e0543c`. Sampling derives shoulder pitch from the upper-arm direction in source model space and elbow flexion from the upper-arm and forearm angle. Extraction limits are −1.1 to 0.78 rad at the shoulder and −1.6 to 0 rad at the elbow. The runtime retains outward shoulder clearance and uses the existing carry and reach constraints.

## Asset inventory

- The working Unity project contains local Merlin, Marie, Arthur, and Alice VRMs. The existing Merlin and Marie bindings are the actual adult model path. The repository also holds an existing Merlin resource fallback.
- BattleSummoner has a local Quaternius Universal Animation Library 2 Standard Unity FBX and readme. This slice uses the smaller sampled data from Universal Animation Library 1.
- KayKit offers zero-cost CC0 humanoid motions. Mixamo offers royalty-free end use with an Adobe ID and restricts redistribution of raw animation data. No Mixamo data was acquired in this pass. [KayKit release](https://kaylousberg.itch.io/kaykit-character-animations) · [Adobe Mixamo FAQ](https://helpx.adobe.com/creative-cloud/faq/mixamo-faq.html) · [Adobe animation data terms](https://wwwimages2.adobe.com/content/dam/cc/en/legal/servicetou/Fuse-Product-Specific-Terms-en_US-20240618.pdf)
- CMU and Ohio State ACCAD are motion-capture research sources. Unity Asset Store and OpenGameArt licenses must be checked against each selected asset. This slice imports only the three CC0 references above. [CMU usage notes](https://mocap.cs.cmu.edu/info.php) · [ACCAD Motion Lab](https://accad.osu.edu/research/motion-lab)
