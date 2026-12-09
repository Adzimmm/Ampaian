"""Draws the Ampaian icon and installer artwork with Pillow.

Usage: python make_art.py <project dir>
Writes Assets/ampaian.ico, Assets/ampaian.png, installer/wizard.bmp, installer/header.bmp
"""
import math
import os
import sys

from PIL import Image, ImageDraw, ImageFilter

ROOT = sys.argv[1] if len(sys.argv) > 1 else "."
S = 1024  # master size


def lerp(a, b, t):
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(len(a)))


def gradient(w, h, c1, c2, angle_deg=135):
    """Linear gradient across the image at the given angle."""
    img = Image.new("RGBA", (w, h))
    px = img.load()
    a = math.radians(angle_deg)
    dx, dy = math.cos(a), math.sin(a)
    span = abs(w * dx) + abs(h * dy)
    for y in range(h):
        for x in range(w):
            t = ((x - w / 2) * dx + (y - h / 2) * dy) / span + 0.5
            px[x, y] = lerp(c1, c2, max(0, min(1, t)))
    return img


def rounded_mask(w, h, r, scale=4):
    m = Image.new("L", (w * scale, h * scale), 0)
    ImageDraw.Draw(m).rounded_rectangle((0, 0, w * scale - 1, h * scale - 1), r * scale, fill=255)
    return m.resize((w, h), Image.LANCZOS)


def rope_y(x, x0, x1, y0, sag):
    t = (x - x0) / (x1 - x0)
    return y0 + sag * 4 * t * (1 - t)


def card_content(kind, w, h):
    """Tiny 'photos' on the cards."""
    if kind == "sunset":
        im = gradient(w, h, (255, 179, 102, 255), (255, 94, 130, 255), 90)
        d = ImageDraw.Draw(im)
        r = w * 0.2
        d.ellipse((w * 0.5 - r, h * 0.42 - r, w * 0.5 + r, h * 0.42 + r), fill=(255, 240, 200, 255))
        d.polygon([(0, h), (0, h * 0.72), (w * 0.35, h * 0.55), (w * 0.7, h * 0.75), (w, h * 0.62), (w, h)], fill=(120, 40, 110, 255))
        return im
    if kind == "window":
        im = Image.new("RGBA", (w, h), (32, 34, 48, 255))
        d = ImageDraw.Draw(im)
        d.rectangle((0, 0, w, h * 0.16), fill=(52, 56, 78, 255))
        for i, c in enumerate([(255, 95, 87), (255, 189, 46), (40, 200, 64)]):
            cx = w * (0.12 + i * 0.1)
            d.ellipse((cx - w * 0.035, h * 0.08 - w * 0.035, cx + w * 0.035, h * 0.08 + w * 0.035), fill=c + (255,))
        d.rounded_rectangle((w * 0.1, h * 0.27, w * 0.9, h * 0.55), w * 0.04, fill=(91, 140, 255, 255))
        for i in range(3):
            y = h * (0.64 + i * 0.1)
            d.rounded_rectangle((w * 0.1, y, w * (0.9 - i * 0.18), y + h * 0.045), h * 0.02, fill=(150, 156, 190, 255))
        return im
    # mountains
    im = gradient(w, h, (120, 205, 255, 255), (80, 130, 255, 255), 90)
    d = ImageDraw.Draw(im)
    d.polygon([(0, h), (w * 0.3, h * 0.45), (w * 0.55, h * 0.8), (w * 0.72, h * 0.58), (w, h * 0.9), (w, h)], fill=(40, 70, 150, 255))
    d.polygon([(w * 0.3, h * 0.45), (w * 0.38, h * 0.57), (w * 0.22, h * 0.57)], fill=(240, 248, 255, 255))
    r = w * 0.09
    d.ellipse((w * 0.74 - r, h * 0.25 - r, w * 0.74 + r, h * 0.25 + r), fill=(255, 250, 220, 255))
    return im


def make_card(kind, w, h, frame, radius):
    """A white-framed photo card (RGBA)."""
    card = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    base = Image.new("RGBA", (w, h), (255, 255, 255, 255))
    card.paste(base, (0, 0), rounded_mask(w, h, radius))
    iw, ih = w - frame * 2, h - frame * 2 - int(frame * 1.2)
    content = card_content(kind, iw, ih)
    card.paste(content, (frame, frame), rounded_mask(iw, ih, max(1, radius - frame // 2)))
    return card


def make_peg(w, h):
    peg = Image.new("RGBA", (w * 4, h * 4), (0, 0, 0, 0))
    d = ImageDraw.Draw(peg)
    d.rounded_rectangle((0, 0, w * 4 - 1, h * 4 - 1), w * 1.2, fill=(70, 74, 92, 255))
    d.rounded_rectangle((w * 0.9, h * 0.25, w * 3.1, h * 3.75), w * 0.8, fill=(214, 218, 230, 255))
    d.rectangle((w * 0.9, h * 1.9, w * 3.1, h * 2.1), fill=(70, 74, 92, 255))
    return peg.resize((w, h), Image.LANCZOS)


def hang(canvas, item, anchor, pivot, angle, shadow=True, shadow_blur=18, shadow_off=14, shadow_alpha=110):
    """Rotate item around pivot (item coords) and place pivot at anchor (canvas coords)."""
    w, h = item.size
    pad = int(max(w, h) * 0.8)
    big = Image.new("RGBA", (w + pad * 2, h + pad * 2), (0, 0, 0, 0))
    big.paste(item, (pad, pad), item)
    px, py = pivot[0] + pad, pivot[1] + pad
    rot = big.rotate(angle, resample=Image.BICUBIC, center=(px, py))
    ox, oy = int(anchor[0] - px), int(anchor[1] - py)
    if shadow:
        a = rot.split()[3].point(lambda v: v * shadow_alpha // 255)
        sh = Image.new("RGBA", rot.size, (10, 6, 40, 0))
        sh.putalpha(a)
        sh = sh.filter(ImageFilter.GaussianBlur(shadow_blur))
        canvas.alpha_composite(sh, (ox, oy + shadow_off))
    canvas.alpha_composite(rot, (ox, oy))


def draw_rope(canvas, x0, x1, y0, sag, width, color=(255, 255, 255, 255), shadow=True):
    # Stamp circles along the curve at 4x and reduce: a perfectly smooth cord.
    k = 4
    big = Image.new("L", (canvas.size[0] * k, canvas.size[1] * k), 0)
    d = ImageDraw.Draw(big)
    r = width * k / 2
    x = float(x0)
    while x <= x1:
        y = rope_y(x, x0, x1, y0, sag)
        d.ellipse((x * k - r, y * k - r, x * k + r, y * k + r), fill=255)
        x += 0.5
    layer = Image.new("RGBA", canvas.size, color)
    layer.putalpha(big.resize(canvas.size, Image.LANCZOS))
    if shadow:
        sh = Image.new("RGBA", canvas.size, (10, 6, 40, 0))
        sh.putalpha(layer.split()[3].point(lambda v: v * 90 // 255))
        canvas.alpha_composite(sh.filter(ImageFilter.GaussianBlur(width * 0.6)), (0, int(width * 0.6)))
    canvas.alpha_composite(layer)


def background(size, radius):
    bg = gradient(size, size, (91, 75, 255, 255), (255, 92, 138, 255), 120)
    # soft highlight at the top
    glow = Image.new("RGBA", (size, size), (255, 255, 255, 0))
    ImageDraw.Draw(glow).ellipse((-size * 0.3, -size * 0.75, size * 1.3, size * 0.45), fill=(255, 255, 255, 46))
    bg.alpha_composite(glow.filter(ImageFilter.GaussianBlur(size * 0.06)))
    out = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    out.paste(bg, (0, 0), rounded_mask(size, size, radius))
    # subtle inner border
    ring = Image.new("RGBA", (size * 4, size * 4), (0, 0, 0, 0))
    ImageDraw.Draw(ring).rounded_rectangle((2, 2, size * 4 - 3, size * 4 - 3), radius * 4, outline=(255, 255, 255, 60), width=size // 64 * 4)
    out.alpha_composite(ring.resize((size, size), Image.LANCZOS))
    return out


def icon_full():
    """Detailed icon: cord with three cards."""
    im = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    m = 56  # transparent margin around the tile, like Windows icons
    tile = background(S - m * 2, 210)
    im.alpha_composite(tile, (m, m))
    x0, x1, y0, sag = m + 40, S - m - 40, 250, 150
    draw_rope(im, x0, x1, y0, sag, 20)
    cards = [("sunset", 255, -9, 230, 270), ("window", 512, 1.5, 250, 290), ("mountain", 772, 8, 230, 270)]
    peg = make_peg(44, 120)
    for kind, x, ang, w, h in cards:
        y = rope_y(x, x0, x1, y0, sag)
        card = make_card(kind, w, h, 16, 26)
        # card hangs from its top centre, a little below the cord
        holder = Image.new("RGBA", (w, h + 64), (0, 0, 0, 0))
        holder.alpha_composite(card, (0, 64))
        holder.alpha_composite(peg, (w // 2 - 22, 0))
        hang(im, holder, (x, y), (w / 2, 40), ang)
    return im


def icon_small(size):
    """Simplified icon for 16-32 px: bold cord and two cards."""
    k = 8
    s = size * k
    im = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    m = int(s * 0.04)
    im.alpha_composite(background(s - m * 2, int(s * 0.22)), (m, m))
    x0, x1, y0, sag = m, s - m, s * 0.24, s * 0.16
    draw_rope(im, x0, x1, y0, sag, int(s * 0.07), shadow=False)
    for kind, xf, ang in (("sunset", 0.31, -8), ("mountain", 0.69, 8)):
        w, h = int(s * 0.34), int(s * 0.42)
        x = s * xf
        y = rope_y(x, x0, x1, y0, sag)
        card = make_card(kind, w, h, int(s * 0.035), int(s * 0.05))
        hang(im, card, (x, y), (w / 2, 0), ang, shadow=False)
    return im.resize((size, size), Image.LANCZOS)


def main():
    assets = os.path.join(ROOT, "Assets")
    inst = os.path.join(ROOT, "installer")
    os.makedirs(assets, exist_ok=True)
    os.makedirs(inst, exist_ok=True)

    full = icon_full()
    full.save(os.path.join(assets, "ampaian-1024.png"))
    full.resize((256, 256), Image.LANCZOS).save(os.path.join(assets, "ampaian.png"))

    sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]
    frames = [icon_small(z) if z <= 32 else full.resize((z, z), Image.LANCZOS) for z in sizes]
    frames[-1].save(os.path.join(assets, "ampaian.ico"), format="ICO", sizes=[(z, z) for z in sizes], append_images=frames[:-1])
    icon_small(32).save(os.path.join(assets, "tray-32.png"))

    # Installer: welcome/finish sidebar 164x314 (drawn at 2x then reduced)
    W, H = 164 * 2, 314 * 2
    side = gradient(W, H, (40, 30, 120, 255), (190, 60, 120, 255), 100)
    glow = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(glow).ellipse((-W * 0.4, H * 0.1, W * 1.4, H * 0.75), fill=(255, 255, 255, 30))
    side.alpha_composite(glow.filter(ImageFilter.GaussianBlur(40)))
    x0, x1, y0, sag = -20, W + 20, 70, 60
    draw_rope(side, x0, x1, y0, sag, 6)
    peg = make_peg(16, 44)
    for kind, x, ang in (("sunset", W * 0.28, -7), ("window", W * 0.72, 5)):
        w, h = int(W * 0.34), int(W * 0.40)
        card = make_card(kind, w, h, 7, 10)
        holder = Image.new("RGBA", (w, h + 24), (0, 0, 0, 0))
        holder.alpha_composite(card, (0, 24))
        holder.alpha_composite(peg, (w // 2 - 8, 0))
        hang(side, holder, (x, rope_y(x, x0, x1, y0, sag)), (w / 2, 14), ang, shadow_blur=8, shadow_off=6)
    logo = full.resize((150, 150), Image.LANCZOS)
    side.alpha_composite(logo, ((W - 150) // 2, int(H * 0.56)))
    side = side.resize((164, 314), Image.LANCZOS).convert("RGB")
    side.save(os.path.join(inst, "wizard.bmp"))

    # Installer: header 150x57 with the icon on the right, white background
    hdr = Image.new("RGBA", (150 * 2, 57 * 2), (255, 255, 255, 255))
    hdr.alpha_composite(full.resize((96, 96), Image.LANCZOS), (300 - 96 - 10, 9))
    hdr.resize((150, 57), Image.LANCZOS).convert("RGB").save(os.path.join(inst, "header.bmp"))
    print("art written")


if __name__ == "__main__":
    main()
