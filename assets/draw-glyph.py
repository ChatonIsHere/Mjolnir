"""Draws Mjolnir's skill glyph in the style of the game's own: white, sketchy hand-drawn lines on transparency,
inside a circle with a broken outer ring. A hammer flying head first, struck by lightning, with an arrow curving back."""
import math
import random
import sys
from PIL import Image, ImageDraw

random.seed(7)
S = 512
W = (255, 255, 255, 255)
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)


def rough(points, width, closed=False, jitter=2.2, steps=6):
    """A hand-drawn line through the points: subdivided, nudged, drawn twice slightly apart."""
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


def circle(cx, cy, r, width, start=0, end=360, n=90):
    pts = [(cx + r * math.cos(math.radians(a)), cy + r * math.sin(math.radians(a)))
           for a in [start + (end - start) * i / n for i in range(n + 1)]]
    rough(pts, width, jitter=1.4, steps=2)


def rotated(cx, cy, w, h, angle):
    a = math.radians(angle)
    c, s = math.cos(a), math.sin(a)
    corners = [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]
    return [(cx + x * c - y * s, cy + x * s + y * c) for x, y in corners]


# The frame: a solid circle and a broken ring outside it.
circle(256, 256, 214, 11)
for a in range(0, 360, 24):
    circle(256, 256, 238, 7, a, a + random.uniform(9, 15), n=6)

# The hammer flying up and to the right, head first, its handle trailing down to the left.
angle = 38
hx, hy = 300, 210                     # the head's centre
ux, uy = math.cos(math.radians(angle + 90)), math.sin(math.radians(angle + 90))  # along the handle, toward its end
handle_c = (hx + ux * 140, hy + uy * 140)
rough(rotated(*handle_c, 36, 220, angle), 10, closed=True)
for k in (-60, -28, 4, 36, 68):       # grip wraps
    cx, cy = handle_c[0] + ux * k, handle_c[1] + uy * k
    px, py = -uy, ux
    rough([(cx + px * 19, cy + py * 19), (cx - px * 19, cy - py * 19)], 6, jitter=1.2, steps=2)
rough(rotated(hx, hy, 176, 108, angle), 12, closed=True)
rough(rotated(hx, hy, 138, 72, angle), 6, closed=True, jitter=1.6)

# Motion lines trailing behind, down and to the left.
for off in (-62, 62):
    sx, sy = hx + off * -uy, hy + off * ux
    rough([(sx + ux * 120, sy + uy * 120), (sx + ux * 175, sy + uy * 175)], 7, jitter=1.4, steps=3)

# Lightning striking the head from above right.
bolt = [(404, 70), (360, 128), (392, 134), (346, 186)]
rough(bolt, 12, jitter=1.6, steps=3)
rough([(346, 186), (352, 156), (326, 170)], 9, jitter=1.2, steps=2)

# The way back: an arrow curving round the lower right, toward the handle's end.
arc = [(256 + 168 * math.cos(math.radians(a)), 256 + 168 * math.sin(math.radians(a))) for a in range(-5, 112, 6)]
rough(arc, 10, jitter=1.6, steps=2)
tip = arc[-1]
d_ = (arc[-1][0] - arc[-3][0], arc[-1][1] - arc[-3][1]); L = math.hypot(*d_); dx, dy = d_[0] / L, d_[1] / L
rough([(tip[0] - dx * 34 - dy * 22, tip[1] - dy * 34 + dx * 22), tip, (tip[0] - dx * 34 + dy * 22, tip[1] - dy * 34 - dx * 22)],
      10, jitter=1.2, steps=2)

img.save(sys.argv[1])
