"""Generate and score held-out 48x36 image sequences. OpenCV is research-only."""

import argparse
import csv
from dataclasses import dataclass
from math import radians, tan
from pathlib import Path
from statistics import median

import cv2
import numpy as np

WIDTH, HEIGHT = 48, 36
TANGENT = 0.7
TRACK_BUDGET = 8


def generate(root):
    root.mkdir(parents=True, exist_ok=True)
    with (root / "truth.csv").open("w", newline="") as f:
        truth = csv.writer(f)
        truth.writerow(("scene", "frame", "id", "x", "y", "width", "height"))
        for name in ("stationary", "pan", "pan-lookalikes", "crowded"):
            folder = root / "tape" / name
            folder.mkdir(parents=True, exist_ok=True)
            yaws = []
            for frame in range(48):
                image = np.full((HEIGHT, WIDTH, 4), (30, 34, 40, 255), dtype=np.uint8)
                yaw = (0, 17, -15, 8)[(frame // 6) % 4] if name.startswith("pan") else 0
                yaws.append(str(yaw))
                for j in range(11 if name == "crowded" else 4):
                    if j in (0, 1) and 15 <= frame % 24 <= 17:
                        continue
                    if name == "crowded" and ((j + frame // 3) % 11) >= 8:
                        continue
                    row, col = divmod(j, 4)
                    angle = -28 + 18 * col
                    if j == 1:
                        angle += (frame % 12 - 6) * 0.8
                    center = WIDTH * (0.5 + tan(radians(angle - yaw)) / (2 * TANGENT * WIDTH / HEIGHT))
                    size = 4 + (j % 3)
                    x, y = round(center - size / 2), 4 + row * 10 + 2 * (j % 2)
                    if x <= 0 or x + size >= WIDTH:
                        continue
                    color = (95 + (j % 4) * 37, 115 + (j % 3) * 24, 203 - (j % 5) * 26, 255)
                    if name == "pan-lookalikes":
                        color = (138 + 7 * j, 152 - 5 * j, 186, 255)
                    image[y:y + size, x:x + size] = color
                    truth.writerow((name, frame, j, (x + size / 2) / WIDTH, (y + size / 2) / HEIGHT,
                                    size / WIDTH, size / HEIGHT))
                image.tofile(folder / f"{frame:03}.rgba")
            (folder / "yaw.txt").write_text("\n".join(yaws) + "\n", encoding="ascii")


@dataclass
class Box:
    identifier: int
    x: float
    y: float
    width: float
    height: float


def read_boxes(path):
    frames = {}
    with path.open(newline="") as f:
        for row in csv.DictReader(f):
            key = (row["scene"], int(row["frame"]))
            frames.setdefault(key, []).append(Box(int(row["id"]), *(float(row[k]) for k in ("x", "y", "width", "height"))))
    return frames


def opencv_baseline(root):
    cv2.setNumThreads(1)
    with (root / "opencv.csv").open("w", newline="") as f:
        writer = csv.writer(f)
        writer.writerow(("scene", "frame", "id", "x", "y", "width", "height"))
        for scene in sorted((root / "tape").iterdir()):
            previous = {}
            next_id = 0
            for frame, raw in enumerate(sorted(scene.glob("*.rgba"))):
                image = np.fromfile(raw, dtype=np.uint8).reshape(HEIGHT, WIDTH, 4)
                gray = cv2.cvtColor(image, cv2.COLOR_RGBA2GRAY)
                edges = cv2.Canny(gray, 25, 55)
                contours, _ = cv2.findContours(edges, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)
                regions = sorted((cv2.boundingRect(c) for c in contours), key=lambda r: (-r[2] * r[3], r[1], r[0]))
                regions = [(x, y, w, h) for x, y, w, h in regions if 4 <= w * h <= WIDTH * HEIGHT / 3][:TRACK_BUDGET]
                present = {}
                for x, y, w, h in regions:
                    center = (x + w / 2, y + h / 2)
                    links = [(abs(px - center[0]) + abs(py - center[1]), i)
                             for i, (px, py, last) in previous.items() if i not in present and frame - last <= 3]
                    distance, identity = min(links, default=(99, -1))
                    if distance > 7:
                        next_id += 1
                        identity = next_id
                    present[identity] = (*center, frame)
                    writer.writerow((scene.name, frame, identity, center[0] / WIDTH, center[1] / HEIGHT,
                                     w / WIDTH, h / HEIGHT))
                previous.update(present)
                previous = {i: p for i, p in previous.items() if frame - p[2] < 3}


def overlap(a, b):
    w = max(0, min(a.x + a.width / 2, b.x + b.width / 2) - max(a.x - a.width / 2, b.x - b.width / 2))
    h = max(0, min(a.y + a.height / 2, b.y + b.height / 2) - max(a.y - a.height / 2, b.y - b.height / 2))
    return w * h / (a.width * a.height + b.width * b.height - w * h)


def score(root, methods):
    truth = read_boxes(root / "truth.csv")
    with (root / "summary.csv").open("w", newline="") as f:
        out = csv.writer(f)
        out.writerow(("implementation", "scene", "visible_truth", "regions", "matched", "median_center_error_px",
                      "identity_links", "identity_switches", "reacquired_links", "reacquired_switches"))
        for method in methods:
            found = read_boxes(root / (method + ".csv"))
            for scene in sorted({k[0] for k in truth}):
                previous = {}
                predicted = correct = links = changes = gaps = gap_changes = 0
                errors = []
                for frame in range(48):
                    matches = set()
                    recorded = set()
                    expected = truth.get((scene, frame), [])
                    detections = found.get((scene, frame), [])
                    predicted += len(detections)
                    pairs = sorted(((overlap(a, b), i, j) for i, a in enumerate(expected)
                                    for j, b in enumerate(detections)), reverse=True)
                    for iou, i, j in pairs:
                        if iou < .35:
                            break
                        if i in matches or j in recorded:
                            continue
                        matches.add(i)
                        recorded.add(j)
                        correct += 1
                        a, b = expected[i], detections[j]
                        errors.append(np.hypot((a.x - b.x) * WIDTH, (a.y - b.y) * HEIGHT))
                        if a.identifier in previous:
                            last_id, last_frame = previous[a.identifier]
                            links += 1
                            changes += int(last_id != b.identifier)
                            if frame - last_frame > 1:
                                gaps += 1
                                gap_changes += int(last_id != b.identifier)
                        previous[a.identifier] = (b.identifier, frame)
                count = sum(len(v) for k, v in truth.items() if k[0] == scene)
                out.writerow((method, scene, count, predicted, correct, median(errors) if errors else "",
                              links, changes, gaps, gap_changes))


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("phase", choices=("generate", "score"))
    parser.add_argument("directory", type=Path)
    parser.add_argument("methods", nargs="*")
    args = parser.parse_args()
    if args.phase == "generate":
        generate(args.directory)
        opencv_baseline(args.directory)
        print("OpenCV", cv2.__version__)
    else:
        score(args.directory, args.methods)
