"""Turn three in-game captures into the 1979 photographs: smoke over the ridge, wear, vignette.

    python tools/textures/age_photos.py <folder with 1.jpg 2.jpg 3.jpg>
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

out = Path(__file__).parents[2] / 'src/IndoWildHike.UI/wwwroot/img/echo'
rng = np.random.default_rng(1979)


def smoke(image):
    """A cooking-fire plume leaning with the wind from behind the ridge."""
    layer = Image.new('L', image.size, 0)
    draw = ImageDraw.Draw(layer)
    for i in range(260):
        t = i / 260
        x, y, r = 476 + t * t * 95 + np.sin(t * 9) * 8 * t + rng.normal(0, 3 + 16 * t), 196 - t * 190, 4 + 30 * t
        draw.ellipse((x - r, y - r, x + r, y + r), fill=int(120 * (1 - t) ** 0.8 + 8))
    layer = layer.filter(ImageFilter.GaussianBlur(9))
    # The trees on the ridge stand in front of it.
    mask = np.asarray(layer, float) * (np.asarray(image.convert('L'), float) > 92)
    return Image.composite(Image.new('RGB', image.size, (214, 206, 190)), image, Image.fromarray(mask.astype('uint8')).filter(ImageFilter.GaussianBlur(1.2)))


for name in ('1', '2', '3'):
    image = Image.open(Path(sys.argv[1]) / f'{name}.jpg').convert('RGB')
    if name == '1': image = smoke(image)
    image = image.filter(ImageFilter.GaussianBlur(0.8))
    pixels = np.asarray(image, float)
    h, w, _ = pixels.shape
    y, x = np.mgrid[-1:1:h * 1j, -1:1:w * 1j]
    grain = rng.normal(0, 7, (h, w, 1))
    pixels = (pixels - 128) * 1.12 + 134 + grain - 58 * np.clip(x ** 2 * 0.6 + y ** 2 * 0.7, 0, 1)[..., None] ** 1.6
    pixels = pixels * [1.03, 0.98, 0.88] + [10, 7, 2]
    image = Image.fromarray(np.clip(pixels, 0, 255).astype('uint8'))
    draw = ImageDraw.Draw(image)
    for _ in range(16):
        a = rng.random(2) * (w, h)
        b = a + rng.normal(0, 26, 2)
        draw.line((*a, *b), fill=(226, 218, 200), width=1)
    draw.line([(w * 0.86 + rng.normal(0, 2), h * t) for t in np.linspace(0, 1, 30)], fill=(203, 194, 176), width=2)  # an old fold
    image.resize((720, 405), Image.LANCZOS).save(out / f'{name}.webp', quality=82)
