"""Turn the source art in assets/source into runtime textures.

    python tools/textures/build_textures.py

Needs numpy, scipy and Pillow. Output goes to the renderer's and UI's wwwroot.
"""
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "assets" / "source"
TEXTURES = ROOT / "src/IndoWildHike.Renderer/wwwroot/assets/textures"
UI = ROOT / "src/IndoWildHike.UI/wwwroot/img"

# name -> (strength of the derived normal map, base roughness)
TILES = {
    "ground_forest": (2.6, 0.92), "ground_grass": (2.2, 0.95), "ground_rock": (3.2, 0.82),
    "ground_trail": (1.8, 0.88), "ground_river": (3.0, 0.62), "bark": (3.4, 0.93),
    "bilik": (1.8, 0.8), "planks": (2.4, 0.85), "ijuk": (3.0, 0.97),
}
LEAVES = ["leaf_broad", "leaf_fern", "leaf_bamboo", "leaf_grass"]


def make_tileable(rgb):
    """Hide the seam by cross-fading to a half-offset copy near the borders."""
    h, w, _ = rgb.shape
    shifted = np.roll(rgb, (h // 2, w // 2), axis=(0, 1))
    y = np.abs(np.linspace(-1, 1, h))[:, None]
    x = np.abs(np.linspace(-1, 1, w))[None, :]
    edge = np.clip((np.maximum(x, y) - 0.80) / 0.18, 0, 1)
    noise = ndimage.gaussian_filter(np.random.default_rng(7).random((h, w)), 9, mode="wrap")
    noise = (noise - noise.min()) / (noise.max() - noise.min())
    mask = np.clip(edge * 1.6 + (noise - 0.5) * edge * (1 - edge) * 4 - 0.3 * (1 - edge), 0, 1)
    mask = (mask * mask * (3 - 2 * mask))[..., None]
    return rgb * (1 - mask) + shifted * mask


def flatten_lighting(rgb):
    """Remove broad brightness drift, which is what makes a tile visibly repeat."""
    luma = rgb.mean(axis=2)
    low = ndimage.gaussian_filter(luma, luma.shape[0] / 7, mode="wrap")
    return np.clip(rgb * (luma.mean() / np.maximum(low, 1e-3))[..., None], 0, 1)


def surface_map(rgb, strength, roughness):
    """RG = tangent normal, B = roughness, A = height. One texture instead of three."""
    luma = rgb @ np.array([0.3, 0.59, 0.11])
    height = 0.6 * ndimage.gaussian_filter(luma, 1.2, mode="wrap") + 0.4 * ndimage.gaussian_filter(luma, 5, mode="wrap")
    height = np.clip((height - height.mean()) / (height.std() * 5) + 0.5, 0, 1)
    dx = ndimage.sobel(height, axis=1, mode="wrap") * strength
    dy = ndimage.sobel(height, axis=0, mode="wrap") * strength
    length = np.sqrt(dx * dx + dy * dy + 1)
    rough = np.clip(roughness + (0.5 - height) * 0.25, 0.2, 1)
    return np.stack([-dx / length * 0.5 + 0.5, dy / length * 0.5 + 0.5, rough, height], axis=2)


def save(array, path, **options):
    path.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray((np.clip(array, 0, 1) * 255 + 0.5).astype(np.uint8)).save(path, **options)


def build_tile(name):
    strength, roughness = TILES[name]
    image = Image.open(SOURCE / "textures" / f"{name}.png").convert("RGB").resize((1024, 1024), Image.LANCZOS)
    rgb = make_tileable(flatten_lighting(np.asarray(image, dtype=np.float32) / 255))
    save(rgb, TEXTURES / f"{name}.webp", quality=88)
    # Lossless RGBA: chroma subsampling would corrupt packed normals.
    packed = Image.fromarray((surface_map(rgb, strength, roughness) * 255).astype(np.uint8)).resize((512, 512), Image.LANCZOS)
    packed.save(TEXTURES / f"{name}_s.png", optimize=True)


def dilate_colour(rgba):
    """Fill transparent texels with the nearest leaf colour so mipmaps do not pick up dark fringes."""
    solid = rgba[..., 3] > 0.6
    index = ndimage.distance_transform_edt(~solid, return_distances=False, return_indices=True)
    out = rgba.copy()
    out[..., :3] = rgba[..., :3][tuple(index)]
    return out


def build_leaf_atlas():
    atlas = np.zeros((1024, 1024, 4), np.float32)
    for i, name in enumerate(LEAVES):
        image = Image.open(SOURCE / "textures" / f"{name}.png").convert("RGBA")
        box = image.getchannel("A").point(lambda a: 255 if a > 40 else 0).getbbox()
        cell = np.asarray(image.crop(box).resize((500, 500), Image.LANCZOS), np.float32) / 255
        y, x = (i // 2) * 512, (i % 2) * 512
        padded = np.zeros((512, 512, 4), np.float32)
        padded[6:506, 6:506] = cell
        atlas[y:y + 512, x:x + 512] = dilate_colour(padded)
    save(atlas, TEXTURES / "leaves.png", optimize=True)


def build_ui():
    for kind, size in (("portraits", 640), ("sketches", 512)):
        for path in sorted((SOURCE / kind).glob("*.png")):
            out = UI / kind / f"{path.stem}.webp"
            out.parent.mkdir(parents=True, exist_ok=True)
            Image.open(path).convert("RGBA").resize((size, size), Image.LANCZOS).save(out, quality=86)
    Image.open(SOURCE / "art/keyart.png").convert("RGB").save(UI / "keyart.webp", quality=84)

    # The generated icon has translucent patches; flatten them onto its own indigo inside the rounded shape.
    icon = Image.open(SOURCE / "art/icon.png").convert("RGBA")
    shape = np.asarray(icon.getchannel("A")) > 20
    shape = ndimage.binary_fill_holes(ndimage.binary_closing(shape, iterations=6))
    flat = Image.new("RGBA", icon.size, (20, 36, 110, 255))
    flat.alpha_composite(icon)
    flat.putalpha(Image.fromarray((ndimage.gaussian_filter(shape.astype(np.float32), 1) * 255).astype(np.uint8)))
    flat.resize((256, 256), Image.LANCZOS).save(UI / "icon.png")
    flat.save(ROOT / "src/IndoWildHike.Desktop.WPF/app.ico", sizes=[(s, s) for s in (16, 24, 32, 48, 64, 128, 256)])


if __name__ == "__main__":
    with ThreadPoolExecutor(4) as pool:
        jobs = [pool.submit(build_tile, name) for name in TILES] + [pool.submit(build_leaf_atlas), pool.submit(build_ui)]
        for job in jobs:
            job.result()
    total = sum(p.stat().st_size for d in (TEXTURES, UI) for p in d.rglob("*") if p.is_file())
    print(f"Textures and UI images: {total / 1e6:.1f} MB")
