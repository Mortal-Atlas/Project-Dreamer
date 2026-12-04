"""Run a Dreamer video experiment against a local ComfyUI instance."""

import argparse
import hashlib
import io
import json
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid
from pathlib import Path

from PIL import Image


FPS = 12
PROFILES = {"small": (256, 192, 9), "medium": (320, 224, 17)}


def node(kind, **inputs):
    return {"class_type": kind, "inputs": inputs}


class ComfyLtxBackend:
    checkpoint = "ltxv-2b-0.9.8-distilled-fp8.safetensors"
    encoder = "t5xxl_fp8_e4m3fn_scaled.safetensors"

    def __init__(self, port):
        self.endpoint = f"http://127.0.0.1:{port}"
        self.http = urllib.request.build_opener(urllib.request.ProxyHandler({}))

    def request(self, path, data=None, content_type="application/json"):
        request = urllib.request.Request(self.endpoint + path, data=data,
                                         headers={"Content-Type": content_type})
        try:
            with self.http.open(request, timeout=10) as response:
                return response.read()
        except urllib.error.HTTPError as error:
            raise RuntimeError(f"ComfyUI returned HTTP {error.code}: {error.read().decode()}") from error

    def upload(self, image):
        name = f"dreamer-{uuid.uuid4().hex}.png"
        boundary = uuid.uuid4().hex
        header = (f'--{boundary}\r\nContent-Disposition: form-data; name="image"; filename="{name}"\r\n'
                  'Content-Type: image/png\r\n\r\n')
        body = header.encode() + image + f"\r\n--{boundary}--\r\n".encode()
        result = self.request("/upload/image", body, f"multipart/form-data; boundary={boundary}")
        return json.loads(result)["name"]

    def workflow(self, image, prompt, width, height, frames, seed):
        return {
            "1": node("CheckpointLoaderSimple", ckpt_name=self.checkpoint),
            "2": node("CLIPLoader", clip_name=self.encoder, type="ltxv", device="cpu"),
            "3": node("CLIPTextEncode", clip=["2", 0], text=prompt),
            "4": node("CLIPTextEncode", clip=["2", 0], text="text, sharp cuts"),
            "5": node("LTXVConditioning", positive=["3", 0], negative=["4", 0], frame_rate=FPS),
            "6": node("LoadImage", image=image),
            "7": node("LTXVImgToVideo", positive=["5", 0], negative=["5", 1], vae=["1", 2],
                      image=["6", 0], width=width, height=height, length=frames, batch_size=1, strength=0.8),
            "8": node("KSamplerSelect", sampler_name="euler"),
            "9": node("LTXVScheduler", steps=8, max_shift=2.05, base_shift=0.95,
                      stretch=True, terminal=0.1, latent=["7", 2]),
            "10": node("SamplerCustom", model=["1", 0], add_noise=True, noise_seed=seed, cfg=1.0,
                       positive=["7", 0], negative=["7", 1], sampler=["8", 0], sigmas=["9", 0], latent_image=["7", 2]),
            "11": node("VAEDecode", samples=["10", 0], vae=["1", 2]),
            "12": node("SaveImage", images=["11", 0], filename_prefix=f"dreamer/{Path(image).stem}/frame"),
        }

    def generate(self, image, prompt, profile, seed):
        width, height, frames = profile
        graph = self.workflow(self.upload(image), prompt, width, height, frames, seed)
        payload = json.dumps({"prompt": graph}).encode()
        job = json.loads(self.request("/prompt", payload))["prompt_id"]
        deadline = time.monotonic() + 240
        while time.monotonic() < deadline:
            history = json.loads(self.request(f"/history/{job}")).get(job)
            if history is not None:
                break
            time.sleep(1)
        else:
            raise TimeoutError(f"Job {job} is still pending after four minutes. Check its status in ComfyUI.")
        if history["status"]["status_str"] != "success":
            raise RuntimeError(f"Job {job} failed: {history['status']}")
        outputs = history["outputs"]["12"]["images"]
        if len(outputs) != frames:
            raise RuntimeError(f"Expected {frames} frames, received {len(outputs)}.")

        images = []
        for entry in outputs:
            query = urllib.parse.urlencode({key: entry[key] for key in ("filename", "subfolder", "type")})
            with Image.open(io.BytesIO(self.request("/view?" + query))) as decoded:
                if decoded.size != (width, height):
                    raise RuntimeError(f"Unexpected frame size {decoded.size}.")
                images.append(decoded.convert("RGB"))
        return images, job, graph


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("image", type=Path)
    parser.add_argument("output", type=Path, help="A new .apng file")
    parser.add_argument("--input-provenance", required=True,
                        choices=("dream-rgb-reconstruction", "researcher-supplied-media"))
    parser.add_argument("--prompt", required=True)
    parser.add_argument("--profile", choices=PROFILES, default="small")
    parser.add_argument("--seed", type=int, default=613)
    parser.add_argument("--port", type=int, default=8197)
    args = parser.parse_args()
    if args.output.suffix.lower() != ".apng" or args.output.exists():
        parser.error("Supply a new .apng output file.")
    manifest = args.output.with_suffix(".json")
    if manifest.exists():
        parser.error("The output provenance JSON already exists.")

    source = args.image.read_bytes()
    prepared = io.BytesIO()
    with Image.open(io.BytesIO(source)) as image:
        image.convert("RGB").save(prepared, format="PNG")
    backend = ComfyLtxBackend(args.port)
    started = time.monotonic()
    images, job, graph = backend.generate(prepared.getvalue(), args.prompt, PROFILES[args.profile], args.seed)
    with args.output.open("xb") as output:
        images[0].save(output, format="PNG", save_all=True, append_images=images[1:],
                       duration=1000 / FPS, loop=0)
    metadata = {"provenance": "generated-neural-video", "inputProvenance": args.input_provenance,
                "inputSha256": hashlib.sha256(source).hexdigest(),
                "outputSha256": hashlib.sha256(args.output.read_bytes()).hexdigest(),
                "job": job, "seed": args.seed, "checkpoint": backend.checkpoint, "encoder": backend.encoder,
                "frames": len(images), "framesPerSecond": FPS, "width": images[0].width,
                "height": images[0].height, "elapsedSeconds": round(time.monotonic() - started, 2),
                "workflow": graph}
    with manifest.open("x", encoding="utf-8") as output:
        json.dump(metadata, output, indent=2)
    print(json.dumps({key: value for key, value in metadata.items() if key != "workflow"}, indent=2))


if __name__ == "__main__":
    main()
