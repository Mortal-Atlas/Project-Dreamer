# Outline only. Do not run this in CI or the cloud agent.
# MediaPipe Pose is Apache-2.0:
# https://github.com/google-ai-edge/mediapipe/blob/master/LICENSE
# This file does not download video and does not import MediaPipe.

"""Turn a local video into joint angles, then discard the video.

Intended steps, not implemented here:
1. Read a video path that already exists on disk. Never fetch a URL.
2. Run MediaPipe Pose offline.
3. Write JointNames-order radians to TrainingClips/<id>.json.
4. Leave the video where it was. TrainingClips/ is gitignored unless a
   later review says that source's license allows redistribution.
5. A learner may see the clip only through ClipPoseTeacher.
"""


def main():
    raise SystemExit("outline only: no video is read")


if __name__ == "__main__":
    main()
