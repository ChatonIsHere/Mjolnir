"""Draws the two pictures shown in Mjolnir's practice area, in the style of the skill glyph (draw-glyph.py): white,
sketchy hand-drawn lines on transparency. 1: throw the hammer hard, overarm. 2: it flies to the dummy and strikes it."""
import math
import random
import sys
from PIL import Image, ImageDraw

S = 512
W = (255, 255, 255, 255)


def picture(seed):
    random.seed(seed)
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    return img, ImageDraw.Draw(img)


def rough(d, points, width, closed=False, jitter=2.2, steps=6):
    pts = list(points) + ([points[0]] if closed else [])
    for pass_ in range(2):
        out = []
        for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
            for i in range(steps):
                t = i / steps
                out.append((x0 + (x1 - x0) * t + random.uniform(-jitter, jitter),
                            y0 + (y1 - y0) * t + random.uniform(-jitter, jitter)))
        out.append(pts[-1])
        d.line(out, fill=W, width=width if pass_ == 0 else max(2, width // 2), joint="curve")


def arc(cx, cy, r, start, end, n=40):
    return [(cx + r * math.cos(math.radians(a)), cy + r * math.sin(math.radians(a)))
            for a in [start + (end - start) * i / n for i in range(n + 1)]]


def rotated(cx, cy, w, h, angle):
    a = math.radians(angle)
    c, s = math.cos(a), math.sin(a)
    return [(cx + x * c - y * s, cy + x * s + y * c) for x, y in [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]]


def arrow_head(d, tip, back, width=10, size=34):
    dx, dy = tip[0] - back[0], tip[1] - back[1]
    L = math.hypot(dx, dy); dx, dy = dx / L, dy / L
    rough(d, [(tip[0] - dx * size - dy * size * 0.65, tip[1] - dy * size + dx * size * 0.65), tip,
              (tip[0] - dx * size + dy * size * 0.65, tip[1] - dy * size - dx * size * 0.65)], width, jitter=1.2, steps=2)


def hammer(d, hx, hy, angle, scale=1.0):
    """A hammer: head centred here, handle hanging from it at this angle (degrees, 0 = handle straight down)."""
    a = math.radians(angle)
    ux, uy = -math.sin(a), math.cos(a)
    hc = (hx + ux * 110 * scale, hy + uy * 110 * scale)
    rough(d, rotated(*hc, 28 * scale, 170 * scale, angle), int(9 * scale) or 2, closed=True)
    rough(d, rotated(hx, hy, 130 * scale, 80 * scale, angle), int(11 * scale) or 2, closed=True)
    return ux, uy


def throw(path):
    img, d = picture(11)
    # A hand at the lower left, open, just let go (palm lines and four fingers).
    rough(d, [(70, 470), (120, 380), (176, 352)], 11)
    rough(d, [(120, 480), (168, 404), (206, 388)], 11)
    for k, (x, y) in enumerate([(176, 352), (192, 356), (202, 368), (206, 388)]):
        rough(d, [(x, y), (x + 38 + 4 * k, y - 46 + 10 * k)], 9, jitter=1.4, steps=3)
    # The overarm swing: a long arc from behind the shoulder over to the release.
    swing = arc(215, 410, 140, 205, 292)
    rough(d, swing, 9, jitter=1.6, steps=2)
    arrow_head(d, swing[-1], swing[-4])
    # The hammer leaving, up and to the right, head first, with motion lines behind it.
    ux, uy = hammer(d, 405, 115, 45, 0.85)
    for off in (-44, 44):
        sx, sy = 405 + off * -uy, 115 + off * ux
        rough(d, [(sx + ux * 150, sy + uy * 150), (sx + ux * 200, sy + uy * 200)], 7, jitter=1.4, steps=3)
    img.save(path)


def hit(path):
    img, d = picture(23)
    # The practice dummy on the right: a post, a crossbar and a round head.
    rough(d, [(360, 490), (360, 200)], 12)
    rough(d, [(280, 270), (440, 270)], 11)
    rough(d, arc(360, 150, 50, 0, 360, 36), 10, jitter=1.6, steps=2)
    rough(d, [(300, 490), (420, 490)], 10)
    # The hammer arriving from the left, head first, into its chest.
    ux, uy = hammer(d, 322, 300, 90, 0.8)
    for off in (-30, 30):
        sx, sy = 322 + off * -uy, 300 + off * ux
        rough(d, [(sx + ux * 170, sy + uy * 170), (sx + ux * 220, sy + uy * 220)], 7, jitter=1.4, steps=3)
    # The strike: short burst lines above and below where the head meets the dummy.
    for a in (-150, -120, -95, 95, 120, 150):
        r = math.radians(a)
        cx, cy = 340, 300
        rough(d, [(cx + 62 * math.cos(r), cy + 62 * math.sin(r)), (cx + 98 * math.cos(r), cy + 98 * math.sin(r))], 7, jitter=1.0, steps=2)
    img.save(path)


throw(sys.argv[1])
hit(sys.argv[2])
