"""Makes the pictures for social media and the page with their captions, once in Indonesian and once in English.

    python tools/marketing/build_posts.py        # needs Pillow and numpy, and a build of the game for its fonts

Words are in posts.json, pictures in docs/marketing/art (illustrations) and docs/marketing/screenshots (the game itself).
Every picture says which of the two it is, so nobody takes a painting for the game.
"""
import json
from concurrent.futures import ThreadPoolExecutor
from functools import lru_cache
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
KIT = ROOT / "docs/marketing"
FONTS = ROOT / "src/IndoWildHike.Renderer/wwwroot/dist/fonts"
DATA = json.loads((Path(__file__).parent / "posts.json").read_text("utf-8"))
CREDIT = "Dibuat oleh Ariana Mischa Fadhila dan Raihanna Feyza Jasmine dari Syubadubin Studios"

# The batik indigo of the game's own interface: contour after contour, palest outside.
BANDS = ["#dfeaee", "#b9cdd9", "#8fb0c9", "#6690b8", "#3e6fa3", "#2b5288", "#1c3767"]
NILA, WHITE, SOFT, PADI = "#0c1631", "#f4f8f9", "#b4c6d2", "#e3b341"
# Rounded heaps in widths of the picture: x, y below the edge, radius.
LOBES = [
    [(0.02, 0.13, 0.12), (0.20, 0.12, 0.10), (0.38, 0.09, 0.13), (0.58, 0.14, 0.09), (0.76, 0.10, 0.12), (0.97, 0.12, 0.13)],
    [(0.00, 0.09, 0.13), (0.19, 0.13, 0.09), (0.36, 0.13, 0.10), (0.57, 0.09, 0.13), (0.78, 0.14, 0.09), (0.98, 0.10, 0.12)],
    [(0.04, 0.12, 0.10), (0.22, 0.08, 0.13), (0.43, 0.13, 0.09), (0.60, 0.13, 0.10), (0.81, 0.08, 0.13), (1.02, 0.13, 0.10)],
]
WORDS = {
    "id": {"art": "Ilustrasi", "game": "Cuplikan dalam game"},
    "en": {"art": "Illustration", "game": "In-game"},
}


@lru_cache(maxsize=None)
def display(size, width=86):
    font = ImageFont.truetype(str(FONTS / "bricolage-grotesque.woff2"), size)
    font.set_variation_by_axes([min(96, max(12, size)), 800, width])
    return font


@lru_cache(maxsize=None)
def body(size, weight=500):
    font = ImageFont.truetype(str(FONTS / "plus-jakarta-sans.woff2"), size)
    font.set_variation_by_axes([weight])
    return font


def cover(path, size, focus):
    im = Image.open(KIT / path).convert("RGB")
    k = max(size[0] / im.width, size[1] / im.height)
    im = im.resize((max(size[0], round(im.width * k)), max(size[1], round(im.height * k))), Image.LANCZOS)
    x, y = round((im.width - size[0]) * focus[0]), round((im.height - size[1]) * focus[1])
    return im.crop((x, y, x + size[0], y + size[1]))


def animals(size, lang):
    im, cell = Image.new("RGB", size, NILA), (size[0] // 2, size[1] // 4)
    for i, (name, *names) in enumerate(DATA["animals"]):
        at = (i % 2 * cell[0], i // 2 * cell[1])
        im.paste(cover(f"screenshots/satwa-{name}.png", (cell[0] - 3 * (1 - i % 2), cell[1] - 3), (0.5, 0.35)), at)
        label(im, names[lang == "en"], (at[0] + 18, at[1] + (18 if i else cell[1] - 57)), 20)
    return im


def clouds(im, edge, lobes, step):
    """Batik clouds from edge downwards. One distance field gives every contour, evenly spaced and smooth."""
    w, h = im.size
    top = max(0, int(edge - len(BANDS) * step - 0.1 * w))
    y, x = np.mgrid[top:h, 0:w].astype(np.float32)
    distance = np.minimum.reduce([np.hypot(x - cx * w, y - edge - cy * w) - r * w for cx, cy, r in lobes] + [edge + 0.13 * w - y])
    out = np.asarray(im, np.float32)[top:].copy()
    for i, colour in enumerate(BANDS + [NILA]):
        inside = np.clip(0.5 - (distance - (len(BANDS) - i) * step), 0, 1)[..., None]
        out += (np.array(Image.new("RGB", (1, 1), colour).getpixel((0, 0)), np.float32) - out) * inside
    im.paste(Image.fromarray(out.round().astype(np.uint8)), (0, top))


def wrap(text, font, width):
    lines, line = [], ""
    for word in text.split():
        trial = f"{line} {word}".strip()
        if line and font.getlength(trial) > width:
            lines, line = lines + [line], word
        else:
            line = trial
    return lines + [line]


def write(draw, at, lines, font, fill, leading):
    for i, line in enumerate(lines):
        draw.text((at[0], at[1] + i * round(font.size * leading)), line, font=font, fill=fill)


def label(im, text, at, size):
    draw, font = ImageDraw.Draw(im, "RGBA"), body(size, 700)
    x, y = at
    draw.rounded_rectangle((x, y, x + font.getlength(text) + size * 1.5, y + size * 1.95), radius=size, fill=(12, 22, 49, 205))
    draw.text((x + size * 0.75, y + size * 0.34), text, font=font, fill=WHITE)


def signature(im, margin, bottom):
    draw, mark, by = ImageDraw.Draw(im), display(34, 80), body(22)
    draw.text((margin, bottom - 38), "Indo Wild Hike", font=mark, fill=PADI)
    draw.text((im.width - margin - by.getlength("Syubadubin Studios"), bottom - 29), "Syubadubin Studios", font=by, fill=SOFT)


WAITING = []
SAVING = ThreadPoolExecutor(6)  # packing a PNG takes longer than drawing it


def save(im, lang, name):
    folder = KIT / lang
    folder.mkdir(exist_ok=True)
    WAITING.append(SAVING.submit(im.save, folder / f"{name}.png", optimize=True))


def tall(entry, lang, size, foot=0):
    """A picture with words under the clouds. The clouds rise as far as the words need."""
    (w, h), words = size, entry[lang]
    margin, big, small = 80, display(entry.get("size", 82)), body(35)
    title, text = wrap(words["title"], big, w - 2 * margin), wrap(words["text"], small, w - 2 * margin)
    leads = (1.02, 1.42)
    bottom = h - 66 - foot
    y = bottom - 96 - round(len(text) * small.size * leads[1]) - 22 - round(len(title) * big.size * leads[0])
    edge = y - 128
    im = Image.new("RGB", size, NILA)
    if entry["picture"] == "animals":  # eight strips, all of them clear of the clouds
        im.paste(animals((w, edge - 100), lang), (0, 0))
    else:
        im.paste(cover(entry["picture"].format(lang=lang), (w, edge + 150), entry["focus"]), (0, 0))
    clouds(im, edge, LOBES[entry["lobes"]], 11)
    draw = ImageDraw.Draw(im)
    write(draw, (margin, y), title, big, WHITE, leads[0])
    write(draw, (margin, y + round(len(title) * big.size * leads[0]) + 22), text, small, SOFT, leads[1])
    signature(im, margin, bottom)
    label(im, WORDS[lang][entry["kind"]], (margin - 24 if not foot else margin, 48 + foot), 25)
    save(im, lang, entry["file"])


def wide(entry, lang):
    """A whole screenshot with its caption underneath."""
    w, shot, strip = 1600, 900, 180
    im = Image.new("RGB", (w, shot + strip), NILA)
    im.paste(cover(entry["picture"].format(lang=lang), (w, shot), (0.5, 0.5)), (0, 0))
    draw = ImageDraw.Draw(im)
    for i, colour in enumerate(BANDS):  # the same contours, drawn out flat
        draw.rectangle((0, shot + i * 4, w, shot + i * 4 + 3), fill=colour)
    draw.text((64, shot + 46), entry[lang]["title"], font=display(50), fill=WHITE)
    draw.text((64, shot + 112), entry[lang]["text"], font=body(29), fill=SOFT)
    mark = display(34, 80)
    draw.text((w - 64 - mark.getlength("Indo Wild Hike"), shot + 58), "Indo Wild Hike", font=mark, fill=PADI)
    kind = body(22)
    draw.text((w - 64 - kind.getlength(WORDS[lang]["game"]), shot + 117), WORDS[lang]["game"], font=kind, fill=SOFT)
    save(im, lang, entry["file"])


def banner(entry, lang):
    w, h = 1280, 640
    im = cover(entry["picture"], (w, h), (0.5, 0.55))
    shade = np.asarray(im, np.float32)
    fade = np.clip(1 - np.linspace(0, 1, w) / 0.62, 0, 1)[None, :, None] ** 0.8 * 0.82
    im = Image.fromarray((shade * (1 - fade) + np.array((12, 22, 49), np.float32) * fade).round().astype(np.uint8))
    draw, big = ImageDraw.Draw(im), display(150, 78)
    for i, word in enumerate(("Indo", "Wild", "Hike")):  # stepped like the title screen
        draw.text((70 + i * 58, 62 + i * 122), word, font=big, fill=WHITE)
    write(draw, (74, 480), wrap(entry[lang]["text"], body(29), 520), body(29), "#dfeaee", 1.4)
    label(im, WORDS[lang]["art"], (w - 160, h - 62), 19)
    save(im, lang, entry["file"])


PAGE = {
    "id": dict(other="[English](../en/README.md)", title="Bahan media sosial", intro="""Gambar siap unggah beserta keterangannya. Yang bertanda **Cuplikan dalam game** menunjukkan game yang sebenarnya, diambil dengan
kualitas Ultra. Yang bertanda **Ilustrasi** dibuat dengan GPT Image Flare untuk membangun suasana, bukan contoh grafiknya.
Biarkan tanda itu tetap terlihat.""", table=("Bentuk", "Berkas", "Untuk"),
        rows=(("1080 × 1350", "`01` sampai `09`", "Instagram, Facebook, Threads, LinkedIn"), ("1080 × 1920", "`story-*`", "Story Instagram dan WhatsApp, sampul TikTok dan Reels"),
              ("1600 × 1080", "`layar-*`", "X, Facebook, Steam, berita"), ("1280 × 640", "`banner`", "Sampul, pratinjau tautan, GitHub")),
        tags="#IndoWildHike #GameIndonesia #GameBuatanIndonesia #MendakiGunung #JawaBarat #Pamali #ceritaseram #indiegame #SyubadubinStudios",
        posts="Unggahan", stories="Story", wide="Cuplikan layar dengan keterangan", banner="Banner", tag="Tagar", again="Membuat ulang",
        how="Ubah teks di `tools/marketing/posts.json`, lalu jalankan `python tools/marketing/build_posts.py`. Cuplikan tanpa teks ada di [`screenshots`](../screenshots), ilustrasi di [`art`](../art)."),
    "en": dict(other="[Bahasa Indonesia](../id/README.md)", title="Social media kit", intro="""Pictures ready to post, with their captions. Those marked **In-game** show the game itself, taken at Ultra quality. Those marked
**Illustration** were made with GPT Image Flare to set a mood; they are not samples of the graphics. Please keep the mark visible.""", table=("Format", "Files", "For"),
        rows=(("1080 × 1350", "`01` to `09`", "Instagram, Facebook, Threads, LinkedIn"), ("1080 × 1920", "`story-*`", "Instagram and WhatsApp stories, TikTok and Reels covers"),
              ("1600 × 1080", "`layar-*`", "X, Facebook, Steam, press"), ("1280 × 640", "`banner`", "Covers, link previews, GitHub")),
        tags="#IndoWildHike #indiegame #gamedev #hikinggame #survivalgame #horrorgame #IndonesianFolklore #WestJava #SyubadubinStudios",
        posts="Posts", stories="Stories", wide="Screenshots with captions", banner="Banner", tag="Hashtags", again="Making them again",
        how="Change the words in `tools/marketing/posts.json` and run `python tools/marketing/build_posts.py`. Screenshots without text are in [`screenshots`](../screenshots), illustrations in [`art`](../art)."),
}


def page(lang):
    p, kinds = PAGE[lang], WORDS[lang]
    out = [f"# {p['title']}", "", f"{p['other']} · [README](../../../{'README.md' if lang == 'en' else 'README.id.md'})", "", p["intro"], "",
           "| {} | {} | {} |".format(*p["table"]), "|---|---|---|", *("| {} | {} | {} |".format(*row) for row in p["rows"]), "", f"## {p['tag']}", "", f"`{p['tags']}`", "", f"## {p['posts']}", ""]
    for e in DATA["posts"]:
        w = e[lang]
        out += [f"### {e['file'][:2]} · {w['title']}", "", f"*{kinds[e['kind']]}*", "", f"![{w['alt']}]({e['file']}.png)", "", *(f"> {line}".rstrip() for line in w["caption"].split("\n")), ""]
    out += [f"## {p['stories']}", "", "| " + " | ".join(f"![{e[lang]['alt']}]({e['file']}.png)" for e in DATA["stories"]) + " |", "|---|---|",
            "| " + " | ".join(f"{e[lang]['title']} ({kinds[e['kind']].lower()})" for e in DATA["stories"]) + " |", "", f"## {p['wide']}", ""]
    for e in DATA["wide"]:
        out += [f"![{e[lang]['title']}. {e[lang]['text']}]({e['file']}.png)", "", f"**{e[lang]['title']}.** {e[lang]['text']}", ""]
    out += [f"## {p['banner']}", "", f"![{DATA['banner'][lang]['alt']}](banner.png)", "", f"## {p['again']}", "", p["how"], "", f"**{CREDIT}**", ""]
    (KIT / lang / "README.md").write_text("\n".join(out), "utf-8", newline="\n")


def main():
    for lang in WORDS:
        for entry in DATA["posts"]:
            tall(entry, lang, (1080, 1350))
        for entry in DATA["stories"]:
            tall(entry, lang, (1080, 1920), foot=150)  # apps cover the top and bottom of a story with their buttons
        for entry in DATA["wide"]:
            wide(entry, lang)
        banner(DATA["banner"], lang)
        page(lang)
    for picture in WAITING:
        picture.result()  # also reports a picture that could not be written
    for lang in WORDS:
        print(lang, len(list((KIT / lang).glob("*.png"))), "pictures")


if __name__ == "__main__":
    main()
