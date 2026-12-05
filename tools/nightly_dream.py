"""Process Dreamer night snapshots with the existing local LTX and verified-intake commands."""

import argparse
from contextlib import contextmanager
import hashlib
import json
import subprocess
import sys
import time
from pathlib import Path
from urllib.error import URLError
from urllib.request import ProxyHandler, build_opener


def run(arguments, timeout):
    subprocess.run([str(argument) for argument in arguments], check=True, timeout=timeout)


def process(folder, args):
    request_path = folder / "request.json"
    snapshot = folder / "source.checkpoint"
    request = json.loads(request_path.read_text(encoding="utf-8"))
    learners = request.get("learners")
    day = request.get("day")
    if (request.get("version") != 1 or request.get("episodeBinding") != folder.name
            or request.get("source") != "dream-rgb-reconstruction"
            or type(day) is not int or day < 1 or not isinstance(learners, list)
            or not 1 <= len(learners) <= 2 or any(child not in ("son", "daughter") for child in learners)
            or len(set(learners)) != len(learners)):
        raise ValueError("Invalid night request.")
    with snapshot.open("rb") as source:
        if hashlib.file_digest(source, "sha256").hexdigest() != request.get("snapshotSha256"):
            raise ValueError("The night snapshot does not match its digest.")

    # A status marker is created before any generation. Failed jobs stay visible and are never resubmitted automatically.
    marker = folder / "started"
    with marker.open("x", encoding="utf-8") as handle:
        handle.write("Local generation started.\n")
    output = snapshot
    cli = ["dotnet", args.cli]
    try:
        for index, learner in enumerate(learners):
            artifacts = folder / learner
            artifacts.mkdir()
            seed = artifacts / "dream.ppm"
            clip = artifacts / "generated.apng"
            verified = artifacts / "verified.checkpoint"
            run(cli + ["--render-dream", output, learner, day, seed], timeout=20)
            run([sys.executable, Path(__file__).with_name("dream_video.py"), seed, clip,
                 "--input-provenance", request["source"], "--prompt", args.prompt,
                 "--profile", "small", "--seed", 613 + day * 2 + index, "--port", args.port], timeout=275)
            run(cli + ["--ingest-dream-video", output, learner, day, clip, clip.with_suffix(".json"),
                       verified, args.ffmpeg], timeout=50)
            output = verified
    except (OSError, subprocess.SubprocessError) as exc:
        (folder / "failed.txt").write_text(str(exc), encoding="utf-8")
        print(f"{folder.name}: generation stopped; procedural dream snapshot retained", file=sys.stderr)
        return False
    receipt = folder / "complete.json"
    receipt.write_text(json.dumps({"night": folder.name, "checkpoint": str(output.relative_to(folder)),
                                   "promptSource": "researcher-configured", "mediaSource": "generated-neural-video"}),
                       encoding="utf-8")
    return True


@contextmanager
def exclusive_worker(directory):
    directory.mkdir(parents=True, exist_ok=True)
    with (directory / "worker.lock").open("a+b") as handle:
        if handle.tell() == 0:
            handle.write(b"1")
            handle.flush()
        handle.seek(0)
        if sys.platform == "win32":
            import msvcrt
            msvcrt.locking(handle.fileno(), msvcrt.LK_NBLCK, 1)
        else:
            import fcntl
            fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
        yield


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("spool", type=Path)
    parser.add_argument("--cli", required=True, type=Path, help="Path to the built DreamMachine.Cli.dll")
    parser.add_argument("--prompt", required=True, help="Researcher-authored LTX prompt")
    parser.add_argument("--ffmpeg", default="ffmpeg")
    parser.add_argument("--port", type=int, default=8197)
    parser.add_argument("--watch", action="store_true")
    args = parser.parse_args()
    if not 1 <= args.port <= 65535:
        parser.error("Use a local TCP port.")
    try:
        with exclusive_worker(args.spool):
            return work(args)
    except OSError as exc:
        print(f"Cannot start the local worker: {exc}", file=sys.stderr)
        return 1


def work(args):
    http = build_opener(ProxyHandler({}))
    while True:
        pending = [folder for folder in sorted(args.spool.glob("night-*"))
                   if folder.is_dir() and (folder / "request.json").is_file() and not (folder / "started").exists()]
        if pending:
            try:
                with http.open(f"http://127.0.0.1:{args.port}/system_stats", timeout=3):
                    pass
            except (URLError, TimeoutError) as exc:
                print(f"Local neural worker unavailable; retained {len(pending)} night requests: {exc}", file=sys.stderr)
                if not args.watch:
                    return 2
            else:
                # One submitted job at a time. Recheck availability before starting another night.
                try:
                    if not process(pending[0], args):
                        return 1
                except FileExistsError:
                    pass
                except (OSError, ValueError, KeyError) as exc:
                    print(f"{pending[0].name}: {exc}", file=sys.stderr)
                    with (pending[0] / "started").open("x", encoding="utf-8") as handle:
                        handle.write("Invalid request; generation withheld.\n")
                    (pending[0] / "failed.txt").write_text(str(exc), encoding="utf-8")
        if not args.watch:
            return 0
        time.sleep(10)


if __name__ == "__main__":
    sys.exit(main())
