"""Atlas and rune for the Dark direct skill Moonclaw Rend, built from the supplied artwork.

Sources (kept in tools/artwork/sources/moonclaw-rend):
  wolf-sheet-source.png  1254x1254, 4x4 frames of a shadow wolf: crouch, leap, claw slashes, slam, settle
  rune-source.png        1024x1024 circular rune: howling wolf, crescent moon, four claw marks

Writes the 2048x2048 4x4 transparent animation atlas (16 frames of 512x512) and the two circular runes.
Run from the repository root:  python tools/artwork/moonclaw-rend.py

The sheet is cleaned, never repainted: the wolf, its shadow wisps and the claw slashes are the supplied pixels.
  * the near-invisible alpha noise that covered more than half of the sheet is removed;
  * the milky lilac cloud around each wolf (light, low-alpha, unsaturated pixels) is removed, so the wolf has no
    pale halo on bright or coloured battle backgrounds; dark wisps and saturated slashes are kept;
  * opaque colour is bled outward so filtering and compression never show a pink or blue fringe;
  * every frame is confined inside its own cell, so no grid remnants or neighbouring-frame bleed remain.

Frame contract (Editor/Skills/MoonclawRendAuthoring.cs; keep it when restyling):
  0-3    the wolf gathers shadow around the monster, then howls under a crescent halo
  4-7    it leaps and streaks forward (6 is the full-speed streak, 7 the pounce)
  8-10   rear-up claw slashes with crescent arcs   11  the finishing slam and shard burst
  12     the impact bloom   13-15  the shadow settles back into the crouch
"""
import json
import os

import numpy as np
from PIL import Image
from scipy.ndimage import distance_transform_edt, gaussian_filter

ROOT = os.path.join("Assets", "_Aevareth_Monster_Realm")
SOURCES = os.path.join("tools", "artwork", "sources", "moonclaw-rend")
SHEET_SOURCE = os.path.join(SOURCES, "wolf-sheet-source.png")
RUNE_SOURCE = os.path.join(SOURCES, "rune-source.png")
ATLAS = os.path.join(ROOT, "Art", "VFX", "MoonclawRend", "moonclaw-rend-atlas.png")
ICON = os.path.join(ROOT, "Art", "UI", "Generated", "Icons", "Skills", "rune_dark-moonclaw-rend.png")
ICON_SMALL = os.path.join(ROOT, "Art", "UI", "Generated", "Icons", "Skills", "rune_dark-moonclaw-rend-small.png")
CELL = 512
SHEET = CELL * 4
FINAL_FRAME_ALPHA_GAIN = 1.0


def smooth(x, lo, hi):
    t = np.clip((x - lo) / (hi - lo), 0, 1)
    return t * t * (3 - 2 * t)


def bleed(rgb, alpha, solid=.5):
    """Replace the colour of every faint pixel with the nearest solid one."""
    idx = distance_transform_edt(~(alpha > solid), return_distances=False, return_indices=True)
    nearest = rgb[idx[0], idx[1]]
    w = smooth(alpha, solid - .15, solid + .35)[..., None]
    return rgb * w + nearest * (1 - w)


def clean(path):
    a = np.asarray(Image.open(path).convert("RGBA")).astype(np.float32) / 255
    rgb, alpha = a[..., :3], a[..., 3]
    lum = rgb @ np.array([.299, .587, .114], np.float32)
    sat = rgb.max(2) - rgb.min(2)
    alpha = alpha * smooth(alpha, .05, .16)                                   # noise floor
    haze = smooth(lum, .34, .56) * (1 - smooth(sat, .42, .62))                # light, unsaturated cloud
    alpha = alpha * (1 - haze * (1 - smooth(alpha, .45, .85)) * .92)           # solid cores are never thinned
    alpha = alpha * smooth(gaussian_filter(alpha, 2.0), .015, .06)             # isolated specks
    return bleed(rgb, alpha), alpha


def resize_premultiplied(rgb, alpha, size):
    pre = np.dstack([rgb * alpha[..., None], alpha])
    layers = [np.asarray(Image.fromarray(pre[..., i]).resize((size, size), Image.LANCZOS)) for i in range(4)]
    pre = np.clip(np.dstack(layers), 0, 1)
    out_alpha = pre[..., 3]
    out_rgb = pre[..., :3] / np.maximum(out_alpha[..., None], 1e-4)
    return np.clip(out_rgb, 0, 1), out_alpha


def build_shield_face(source, destination):
    rgb, alpha = clean(str(source))
    rows, cols = np.where(alpha > .20)
    if len(rows) == 0:
        raise ValueError(f'The Shield face is empty: {source}')
    ymin, ymax, xmin, xmax = rows.min(), rows.max() + 1, cols.min(), cols.max() + 1
    height, width = ymax - ymin, xmax - xmin
    size = int(np.ceil(max(height, width) / .90))
    y, x = (size - height) // 2, (size - width) // 2
    color = np.zeros((size, size, 3), np.float32)
    coverage = np.zeros((size, size), np.float32)
    color[y:y + height, x:x + width] = rgb[ymin:ymax, xmin:xmax]
    coverage[y:y + height, x:x + width] = alpha[ymin:ymax, xmin:xmax]
    color, coverage = resize_premultiplied(color, coverage, 512)
    if (coverage > .75).mean() < .10 or max(coverage[0].max(), coverage[-1].max(),
                                           coverage[:, 0].max(), coverage[:, -1].max()) > .01:
        raise ValueError(f'The Shield face must have a solid body and transparent borders: {source}')
    pixels = (np.dstack([bleed(color, coverage), coverage]) * 255 + .5).astype('uint8')
    destination.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray(pixels, 'RGBA').save(destination, optimize=True)


def build_atlas():
    rgb, alpha = clean(SHEET_SOURCE)
    rgb, alpha = resize_premultiplied(rgb, alpha, SHEET)
    # Confine every frame to its own cell with a soft inner margin.
    margin = 6
    along = np.arange(SHEET, dtype=np.float32) % CELL
    fx = smooth(along, 0, margin) * smooth(CELL - 1 - along, 0, margin)
    alpha = alpha * fx[None, :] * fx[:, None]
    # Keep hand-painted terminal glints legible after compression and the cast's opacity curve.
    alpha[-CELL:, -CELL:] = np.clip(alpha[-CELL:, -CELL:] * FINAL_FRAME_ALPHA_GAIN, 0, 1)
    rgb = bleed(rgb, alpha)
    out = np.dstack([rgb, alpha])
    os.makedirs(os.path.dirname(ATLAS), exist_ok=True)
    Image.fromarray((out * 255 + .5).astype("uint8"), "RGBA").save(ATLAS, optimize=True)
    # Per-frame bounds help place the tracks over the monster; kept next to the sources for reference.
    bounds = []
    for i in range(16):
        x, y = i % 4 * CELL, i // 4 * CELL
        cell = alpha[y:y + CELL, x:x + CELL]
        ys, xs = np.where(cell > .25)
        bounds.append({"frame": i, "x0": int(xs.min()), "y0": int(ys.min()), "x1": int(xs.max()), "y1": int(ys.max())} if len(xs) else {"frame": i})
    with open(os.path.join(SOURCES, "frame-bounds.json"), "w") as handle:
        json.dump(bounds, handle, indent=1)
    return bounds


def build_icons(*, include_large=True):
    a = np.asarray(Image.open(RUNE_SOURCE).convert("RGBA")).astype(np.float32) / 255
    rgb, alpha = bleed(a[..., :3], a[..., 3], .6), a[..., 3]
    sizes = ((ICON, 512), (ICON_SMALL, 256)) if include_large else ((ICON_SMALL, 256),)
    for path, size in sizes:
        r, al = resize_premultiplied(rgb, alpha, size)
        r = bleed(r, al, .6)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        Image.fromarray((np.dstack([r, al]) * 255 + .5).astype("uint8"), "RGBA").save(path, optimize=True)


if __name__ == "__main__":
    for source in (SHEET_SOURCE, RUNE_SOURCE):
        if not os.path.exists(source):
            raise SystemExit("Run from the repository root; missing " + source)
    for i, b in enumerate(build_atlas()):
        print(b)
    build_icons()
    print("wrote", ATLAS, ICON, ICON_SMALL)
