"""Draws every Runeforged skill's icon in the style of the game's own: white, sketchy hand-drawn lines on transparency,
inside a circle with a broken outer ring (design section 6b). One motif per skill. Run: python draw-icons.py icons practice.
Writes Skill_<name>.png at 512 px, the game's icon size; with a second dir, the practice pictures (Practice_<name>.png)."""
import math
import os
import random
import sys
from PIL import Image, ImageDraw

S = 512
W = (255, 255, 255, 255)

# The Elder Futhark as strokes (x1, y1, x2, y2 in a unit box, y up), as Runeworks draws them.
FUTHARK = {
    "fehu": [.35, 0, .35, 1, .35, .55, .8, .8, .35, .8, .8, 1],
    "thurisaz": [.3, 0, .3, 1, .3, .75, .7, .5, .7, .5, .3, .25],
    "ansuz": [.35, 0, .35, 1, .35, 1, .75, .8, .35, .75, .75, .55],
    "raidho": [.3, 0, .3, 1, .3, 1, .72, .8, .72, .8, .3, .55, .3, .55, .72, 0],
    "kaunan": [.65, 1, .3, .5, .3, .5, .65, 0],
    "gebo": [.2, 0, .8, 1, .2, 1, .8, 0],
    "hagalaz": [.25, 0, .25, 1, .75, 0, .75, 1, .25, .65, .75, .35],
    "isa": [.5, 0, .5, 1],
    "jera": [.45, .85, .2, .6, .2, .6, .45, .35, .55, .65, .8, .4, .8, .4, .55, .15],
    "eihwaz": [.5, 0, .5, 1, .5, 1, .75, .8, .5, 0, .25, .2],
    "algiz": [.5, 0, .5, 1, .5, .6, .2, .95, .5, .6, .8, .95],
    "sowilo": [.65, 1, .3, .65, .3, .65, .7, .35, .7, .35, .35, 0],
    "tiwaz": [.5, 0, .5, 1, .5, 1, .2, .7, .5, 1, .8, .7],
    "ehwaz": [.25, 0, .25, 1, .75, 0, .75, 1, .25, 1, .5, .7, .5, .7, .75, 1],
    "laguz": [.35, 0, .35, 1, .35, 1, .7, .75],
    "ingwaz": [.5, 1, .75, .5, .75, .5, .5, 0, .5, 0, .25, .5, .25, .5, .5, 1],
    "dagaz": [.2, 0, .2, 1, .8, 0, .8, 1, .2, 1, .8, 0, .2, 0, .8, 1],
    "othala": [.5, 1, .8, .65, .8, .65, .5, .3, .5, .3, .2, .65, .2, .65, .5, 1, .4, .42, .2, 0, .6, .42, .8, 0],
}
RING_RUNES = ["fehu", "thurisaz", "ansuz", "raidho", "kaunan", "gebo", "hagalaz", "isa", "jera", "eihwaz", "algiz",
              "sowilo", "tiwaz", "ehwaz", "laguz", "ingwaz", "dagaz", "othala"]


class Pen:
    def __init__(self, seed):
        random.seed(seed)
        self.img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
        self.d = ImageDraw.Draw(self.img)

    def rough(self, points, width, closed=False, jitter=2.2, steps=6):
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
            self.d.line(out, fill=W, width=width if pass_ == 0 else max(2, width // 2), joint="curve")

    def circle(self, cx, cy, r, width, start=0, end=360, n=90, jitter=1.4):
        pts = [(cx + r * math.cos(math.radians(a)), cy + r * math.sin(math.radians(a)))
               for a in [start + (end - start) * i / n for i in range(n + 1)]]
        self.rough(pts, width, jitter=jitter, steps=2)

    def frame(self):
        """A solid circle and a broken ring outside it, as the game's skill icons have."""
        self.circle(256, 256, 214, 11)
        for a in range(0, 360, 24):
            self.circle(256, 256, 238, 7, a, a + random.uniform(9, 15), n=6)

    def rune(self, name, cx, cy, h, angle=0, width=7):
        """One rune, h px tall, turned angle degrees (0 upright), centred at (cx, cy)."""
        s = FUTHARK[name]
        a = math.radians(angle)
        c, sn = math.cos(a), math.sin(a)

        def p(x, y):
            lx, ly = (x - 0.5) * h, -(y - 0.5) * h
            return cx + lx * c - ly * sn, cy + lx * sn + ly * c
        for i in range(0, len(s), 4):
            self.rough([p(s[i], s[i + 1]), p(s[i + 2], s[i + 3])], width, jitter=1.0, steps=2)

    def rune_ring(self, r=178, h=34, count=14, width=5):
        """A ring of small runes standing out from the centre, between two thin circles."""
        self.circle(256, 256, r + h * 0.75, 4, jitter=0.8)
        self.circle(256, 256, r - h * 0.75, 4, jitter=0.8)
        names = random.sample(RING_RUNES, count)
        for i, n in enumerate(names):
            deg = -90 + 360 * i / count
            a = math.radians(deg)
            self.rune(n, 256 + r * math.cos(a), 256 + r * math.sin(a), h, deg + 90, width)

    # Shapes, each drawn about a centre, turned and scaled.
    def poly(self, cx, cy, pts, angle, scale, width, closed=True, jitter=2.0):
        a = math.radians(angle)
        c, s = math.cos(a), math.sin(a)
        out = [(cx + (x * c - y * s) * scale, cy + (x * s + y * c) * scale) for x, y in pts]
        self.rough(out, width, closed=closed, jitter=jitter)
        return out

    def hammer(self, cx, cy, angle=0, scale=1.0):
        """A war hammer: handle down from the head (angle 0: head up, handle down), grip wraps."""
        self.poly(cx, cy, [(-15, -20), (15, -20), (15, 150), (-15, 150)], angle, scale, 9)
        for k in (40, 70, 100, 130):
            self.poly(cx, cy, [(-17, k), (17, k + 8)], angle, scale, 5, closed=False, jitter=1.0)
        self.poly(cx, cy, [(-80, -95), (80, -95), (80, -20), (-80, -20)], angle, scale, 11)
        self.poly(cx, cy, [(-62, -80), (62, -80), (62, -35), (-62, -35)], angle, scale, 5, jitter=1.4)

    def axe(self, cx, cy, angle=0, scale=1.0):
        """An axe: a long handle, a curved blade off its top to the right."""
        self.poly(cx, cy, [(-12, -150), (12, -150), (12, 150), (-12, 150)], angle, scale, 9)
        # The head: narrow at the handle, flaring to a long curved edge; a short butt behind the handle.
        edge = [(118 + 22 * math.cos(math.radians(t)), -75 + 115 * math.sin(math.radians(t))) for t in range(-90, 91, 15)]
        blade = [(12, -128)] + [(70, -150), (100, -185)] + edge[1:-1] + [(100, 35), (70, 0), (12, -22)]
        self.poly(cx, cy, blade, angle, scale, 10)
        self.poly(cx, cy, [(-12, -128), (-40, -118), (-40, -32), (-12, -22)], angle, scale, 9, closed=False)
        inner = [(110 + 18 * math.cos(math.radians(t)), -75 + 95 * math.sin(math.radians(t))) for t in range(-75, 76, 25)]
        self.poly(cx, cy, inner, angle, scale, 4, closed=False, jitter=1.0)

    def sword(self, cx, cy, angle=0, scale=1.0):
        """A great sword, point up: blade, a cross guard, grip and pommel."""
        self.poly(cx, cy, [(-18, 60), (-18, -150), (0, -185), (18, -150), (18, 60)], angle, scale, 9)
        self.poly(cx, cy, [(0, -160), (0, 50)], angle, scale, 4, closed=False, jitter=1.0)
        self.poly(cx, cy, [(-70, 60), (70, 60), (70, 80), (-70, 80)], angle, scale, 9)
        self.poly(cx, cy, [(-11, 80), (11, 80), (11, 150), (-11, 150)], angle, scale, 8)
        self.poly(cx, cy, [(-20, 150), (20, 150), (20, 172), (-20, 172)], angle, scale, 8)

    def bow(self, cx, cy, angle=0, scale=1.0):
        """A bow, string to the left, an arrow nocked."""
        limb = [(10 + 60 * math.cos(math.radians(t)), 170 * math.sin(math.radians(t))) for t in range(-90, 91, 12)]
        limb = [(x - 40, y) for x, y in limb]
        self.poly(cx, cy, limb, angle, scale, 11, closed=False)
        self.poly(cx, cy, [(-30, -170), (-30, 170)], angle, scale, 4, closed=False, jitter=0.8)
        self.poly(cx, cy, [(-60, 0), (130, 0)], angle, scale, 7, closed=False, jitter=1.0)
        self.poly(cx, cy, [(105, -18), (135, 0), (105, 18)], angle, scale, 7, closed=False, jitter=1.0)
        self.poly(cx, cy, [(-60, 0), (-80, -16), (-80, 16)], angle, scale, 5, closed=True, jitter=1.0)

    def pickaxe(self, cx, cy, angle=0, scale=1.0):
        """A pickaxe: a handle, a curved head across its top with a point each side."""
        self.poly(cx, cy, [(-12, -100), (12, -100), (12, 160), (-12, 160)], angle, scale, 9)
        head = [(-160, -60), (-90, -105), (0, -125), (90, -105), (160, -60), (90, -85), (0, -95), (-90, -85)]
        self.poly(cx, cy, head, angle, scale, 10)

    def spear(self, cx, cy, angle=0, scale=1.0):
        """A spear, point up (angle 0): a long shaft, a leaf head, a binding under it."""
        self.poly(cx, cy, [(-8, -120), (8, -120), (8, 200), (-8, 200)], angle, scale, 8)
        self.poly(cx, cy, [(0, -205), (22, -150), (0, -118), (-22, -150)], angle, scale, 9)
        self.poly(cx, cy, [(-12, -108), (12, -100)], angle, scale, 5, closed=False, jitter=1.0)

    def tree(self, cx, cy, angle=0, scale=1.0):
        """A tree, upright at angle 0 about the foot of its trunk: a trunk and a round crown."""
        self.poly(cx, cy, [(-16, 0), (-12, -120), (12, -120), (16, 0)], angle, scale, 9, closed=False)
        crown = [(70 * math.cos(math.radians(t)), -175 + 62 * math.sin(math.radians(t))) for t in range(0, 360, 30)]
        self.poly(cx, cy, crown, angle, scale, 9)

    def log(self, cx, cy, scale=1.0):
        """A felled log lying across: a long body and its cut end, with rings."""
        self.poly(cx, cy, [(-150, -32), (110, -32), (110, 32), (-150, 32)], 0, scale, 9, closed=False)
        self.circle(cx + 110 * scale, cy, 32 * scale, 9)
        self.circle(cx + 110 * scale, cy, 14 * scale, 4, jitter=0.8)
        self.poly(cx, cy, [(-150, -32), (-162, 0), (-150, 32)], 0, scale, 9, closed=False)

    def critter(self, cx, cy, scale=1.0):
        """A small creature, side on: a round body, a head, two legs."""
        self.circle(cx, cy, 42 * scale, 9)
        self.circle(cx + 52 * scale, cy - 30 * scale, 20 * scale, 8)
        for x in (-20, 20):
            self.rough([(cx + x * scale, cy + 38 * scale), (cx + x * scale, cy + 70 * scale)], 7, jitter=1.0, steps=2)

    def arrow(self, pts, width=8):
        """A rough line along pts with an arrowhead at the end."""
        self.rough(pts, width, jitter=1.2, steps=3)
        (x0, y0), (x1, y1) = pts[-2], pts[-1]
        a = math.atan2(y1 - y0, x1 - x0)
        for d in (2.6, -2.6):
            self.rough([(x1, y1), (x1 + 34 * math.cos(a + d), y1 + 34 * math.sin(a + d))], width, jitter=1.0, steps=2)

    def ground(self, y):
        """A ground line across the frame at y, stopping short of the circle."""
        half = math.sqrt(max(0, 200 ** 2 - (y - 256) ** 2))
        self.rough([(256 - half, y), (256 + half, y)], 7, jitter=1.6, steps=5)

    def anvil(self, cx, cy, scale=1.0):
        """An anvil: a flat top with a horn to the right, a waist and a foot."""
        top = [(-120, -40), (90, -40), (160, -30), (95, 0), (60, 5), (40, 40), (70, 70), (-90, 70), (-60, 40), (-75, 5), (-120, 0)]
        self.poly(cx, cy, top, 0, scale, 11)
        self.poly(cx, cy, [(-105, -25), (80, -25)], 0, scale, 4, closed=False, jitter=1.0)

    def bolt(self, x0, y0, x1, y1, width=12):
        """A lightning bolt from (x0, y0) down to (x1, y1), with a fork."""
        dx, dy = x1 - x0, y1 - y0
        px, py = -dy * 0.18, dx * 0.18
        pts = [(x0, y0), (x0 + dx * 0.4 + px, y0 + dy * 0.4 + py), (x0 + dx * 0.55 - px, y0 + dy * 0.55 - py), (x1, y1)]
        self.rough(pts, width, jitter=1.6, steps=3)
        fx, fy = pts[2]
        self.rough([(fx, fy), (fx + dx * 0.22 + px * 0.9, fy + dy * 0.22 + py * 0.9)], max(5, width - 4), jitter=1.2, steps=2)

    def crown(self, cx, cy, scale=1.0):
        """A crown of five points over a band."""
        pts = [(-90, 30), (-90, -20), (-60, -50), (-45, -10), (0, -70), (45, -10), (60, -50), (90, -20), (90, 30)]
        self.poly(cx, cy, pts, 0, scale, 10)
        self.poly(cx, cy, [(-90, 12), (90, 12)], 0, scale, 5, closed=False, jitter=1.0)
        for x, y in ((-60, -50), (0, -70), (60, -50)):
            self.circle(cx + x * scale, cy + (y - 14) * scale, 9 * scale, 5, jitter=0.8)

    def motion(self, pts, width=7):
        for a, b in pts:
            self.rough([a, b], width, jitter=1.4, steps=3)

    def save(self, path):
        self.img.save(path)


def attuned(tool):
    def draw(p):
        p.rune_ring()
        {"hammer": lambda: p.hammer(256, 268, 0, 0.72), "sword": lambda: p.sword(256, 256, 0, 0.62),
         "axe": lambda: p.axe(228, 262, 0, 0.62), "bow": lambda: p.bow(250, 256, 0, 0.62),
         "pickaxe": lambda: p.pickaxe(256, 262, 0, 0.66)}[tool]()
    return draw


def stormcaller(p):
    # A hammer raised high, a bolt striking down onto its head.
    p.hammer(250, 300, -10, 1.0)
    p.bolt(330, 60, 262, 186, 13)
    for x, y, dx, dy in ((150, 196, -22, -14), (156, 236, -26, 0), (352, 214, 24, -12), (356, 254, 28, 2)):
        p.rough([(x, y), (x + dx, y + dy)], 6, jitter=1.0, steps=2)


def stormrider(p):
    # A hammer flying up and right, head first, motion lines trailing, a small bolt crackling on it.
    p.hammer(276, 250, 40, 0.85)
    # Trailing behind, beside it, along the way it flies.
    a = math.radians(40 + 90)
    ux, uy = math.cos(a), math.sin(a)
    for off, start, end in ((-95, 10, 120), (95, -20, 90), (-40, 150, 230)):
        sx, sy = 276 + off * -uy, 250 + off * ux
        p.rough([(sx + ux * start, sy + uy * start), (sx + ux * end, sy + uy * end)], 7, jitter=1.4, steps=3)
    p.bolt(392, 92, 352, 160, 9)


def storm_edge(p):
    # An axe, a bolt striking its blade.
    p.axe(200, 280, -8, 0.82)
    p.bolt(376, 58, 326, 176, 13)


def enchanter(p):
    # A rune hovering over an anvil, sparks between.
    p.anvil(256, 330, 0.95)
    p.rune("ansuz", 256, 170, 120, 0, 10)
    for x, y in ((190, 250), (322, 246), (256, 266)):
        p.rough([(x, y), (x, y - 16)], 6, jitter=1.0, steps=2)


def legendsmith(p):
    # A crown over an anvil, the legendary rune on the anvil's face.
    p.anvil(256, 330, 0.95)
    p.crown(256, 180, 1.0)
    p.rune("othala", 236, 355, 36, 0, 5)


def arc_pts(cx, cy, rx, ry, a0, a1, step=10):
    return [(cx + rx * math.cos(math.radians(t)), cy + ry * math.sin(math.radians(t))) for t in range(a0, a1 + 1, step)]


def skewer(p):
    # A creature pinned to the ground by a spear driven down through it.
    p.ground(390)
    p.critter(236, 320, 1.2)
    p.spear(250, 250, 12, 0.9)


def brace(p):
    # A spear planted butt-down, rising forward; a creature charging onto its point.
    p.ground(390)
    p.spear(220, 285, 55, 0.85)
    p.critter(390, 300, 0.9)
    p.motion([((470, 260), (440, 270)), ((470, 300), (446, 302)), ((470, 340), (440, 334))], 6)


def vault(p):
    # A spear planted ahead, an arc leaping over it.
    p.ground(400)
    p.spear(256, 290, 8, 0.55)
    p.arrow(arc_pts(256, 330, 170, 210, 190, 345, 15), 9)


def harpoon(p):
    # A spear stuck in a creature, a rope trailing back and an arrow pulling it home.
    p.critter(360, 250, 1.0)
    p.spear(250, 280, -62, 0.7)
    p.rough(arc_pts(170, 330, 110, 60, 180, 300, 15), 5, jitter=1.0, steps=2)
    p.arrow([(320, 400), (120, 400)], 9)


def feller(p):
    # An axe flying through a trunk, the tree tipping away.
    p.ground(400)
    p.tree(300, 400, 20, 1.1)
    p.axe(180, 300, 90, 0.62)
    p.motion([((70, 250), (110, 250)), ((66, 300), (100, 300))], 6)


def splitter(p):
    # A log split along its length, an axe bitten into the gap.
    p.log(266, 360, 0.95)
    p.rough([(130, 360), (370, 360)], 6, jitter=2.2, steps=6)
    p.axe(240, 210, 0, 0.62)


def timber(p):
    # A tree falling onto a creature, motion arcs along its fall.
    p.ground(400)
    p.tree(150, 400, 50, 1.05)
    p.critter(370, 360, 0.75)
    p.rough(arc_pts(150, 400, 255, 255, 272, 312, 8), 6, jitter=1.2, steps=2)


def woodsmans_call(p):
    # A log dragged home behind a returning axe, a rope between.
    p.log(310, 370, 0.85)
    p.axe(200, 220, -70, 0.5)
    p.rough([(230, 260), (230, 320), (200, 370)], 5, jitter=1.0, steps=3)
    p.arrow([(380, 150), (250, 150)], 8)


def boomerang(p):
    # An axe spinning flat round a curve that comes back.
    p.axe(330, 170, 80, 0.5)
    p.arrow(arc_pts(256, 290, 170, 130, -60, 215, 15), 9)


def seeker(p):
    # An arrow curving round a rock onto a creature behind it.
    p.ground(400)
    p.poly(250, 370, [(-40, 30), (-30, -30), (10, -50), (40, -20), (45, 30)], 0, 1.0, 9)
    p.critter(380, 345, 0.7)
    p.arrow(arc_pts(250, 360, 150, 190, 190, 330, 14), 8)


def pinning_shot(p):
    # A creature held to the ground by an arrow through it, pinned.
    p.ground(395)
    p.critter(250, 330, 1.1)
    p.poly(275, 300, [(0, -150), (0, 100)], 18, 1.0, 8, closed=False)
    p.poly(275, 300, [(-16, 72), (0, 104), (16, 72)], 18, 1.0, 7, closed=False)
    p.poly(275, 300, [(-14, -150), (0, -130), (14, -150)], 18, 1.0, 5, closed=False)
    for x in (-60, 60):
        p.rough([(250 + x, 400), (250 + x * 1.3, 420)], 6, jitter=1.0, steps=2)


def arrow_rain(p):
    # Arrows falling in a shower onto the ground.
    p.ground(400)
    for x, y in ((150, 150), (210, 110), (270, 160), (330, 120), (380, 175), (190, 240), (300, 250)):
        p.poly(x, y, [(0, -40), (0, 50)], 8, 1.0, 7, closed=False)
        p.poly(x, y, [(-12, 30), (0, 54), (12, 30)], 8, 1.0, 6, closed=False)


def phase_shot(p):
    # An arrow passing straight through one creature and on to another.
    p.critter(210, 270, 0.85)
    p.critter(360, 270, 0.6)
    p.arrow([(70, 262), (330, 262)], 8)
    p.rough([(185, 225), (195, 300)], 4, jitter=2.5, steps=4)


def vein_splitter(p):
    # A pick bitten into one boulder, a crack running through it into the next ones.
    for cx, r in ((175, 55), (275, 45), (355, 35)):
        p.circle(cx, 320, r, 9)
    p.rough([(150, 300), (185, 325), (230, 312), (270, 332), (320, 315), (370, 328)], 5, jitter=2.0, steps=3)
    p.pickaxe(200, 190, -35, 0.42)


def grapple(p):
    # A pick stuck in a cliff, a leap curving up to it.
    p.rough([(330, 70), (350, 160), (335, 250), (360, 330), (350, 420)], 9, jitter=2.0, steps=4)
    p.pickaxe(285, 160, -70, 0.4)
    p.arrow(arc_pts(300, 380, 170, 200, 175, 260, 12), 8)


def tremor(p):
    # A pick slammed into the ground, shock rings and shards going out.
    p.ground(380)
    p.pickaxe(256, 245, 180, 0.6)
    for r in (70, 120, 170):
        p.rough(arc_pts(256, 380, r, r * 0.3, 200, 340, 12), 6, jitter=1.4, steps=2)
    for x, d in ((150, -1), (362, 1)):
        p.poly(x, 340, [(0, 0), (d * 18, -30), (d * 30, 5)], 0, 1.0, 6)


def lodestone(p):
    # Ore lumps drawn in to a pick, lines of pull behind them.
    p.pickaxe(256, 240, 0, 0.55)
    for cx, cy, d in ((150, 365, 1), (362, 365, -1), (256, 405, 0)):
        p.poly(cx, cy, [(-18, -10), (0, -22), (20, -8), (14, 14), (-12, 16)], 0, 1.0, 7)
        p.rough([(cx - d * 55, cy - (0 if d else -40)), (cx - d * 25, cy - (0 if d else -22))], 5, jitter=1.0, steps=2)


ICONS = {
    "AttunedForging": attuned("hammer"),
    "AttunedMelee": attuned("sword"),
    "AttunedWoodcutting": attuned("axe"),
    "AttunedRanged": attuned("bow"),
    "AttunedMining": attuned("pickaxe"),
    "Stormcaller": stormcaller,
    "Stormrider": stormrider,
    "StormEdge": storm_edge,
    "Enchanter": enchanter,
    "Legendsmith": legendsmith,
    "Skewer": skewer,
    "Brace": brace,
    "Vault": vault,
    "Harpoon": harpoon,
    "Feller": feller,
    "Splitter": splitter,
    "Timber": timber,
    "WoodsmansCall": woodsmans_call,
    "Boomerang": boomerang,
    "Seeker": seeker,
    "PinningShot": pinning_shot,
    "ArrowRain": arrow_rain,
    "PhaseShot": phase_shot,
    "VeinSplitter": vein_splitter,
    "Grapple": grapple,
    "Tremor": tremor,
    "Lodestone": lodestone,
}

# The practice area's step pictures (no frame), for the moves Practice.cs checks.
def arm_up(p):
    """A forearm and hand from the bottom, raised straight up."""
    p.rough([(236, 500), (244, 380), (250, 300)], 13, jitter=2.0, steps=4)
    p.rough([(286, 500), (282, 380), (276, 300)], 13, jitter=2.0, steps=4)
    p.rough([(240, 300), (238, 262), (290, 262), (288, 300)], 11, jitter=1.6, steps=3)


def head_dot(p):
    p.circle(120, 410, 46, 9)
    p.rough([(70, 500), (120, 456), (170, 500)], 9, jitter=1.6, steps=3)


def raise1(weapon):
    def draw(p):
        head_dot(p)
        arm_up(p)
        (p.hammer if weapon == "hammer" else p.axe)(262, 150, 0, 0.75)
        for x in (190, 340):
            p.rough([(x, 250), (x, 170)], 6, jitter=1.0, steps=3)
            p.rough([(x - 16, 190), (x, 168), (x + 16, 190)], 6, jitter=1.0, steps=2)
    return draw


def raise2(weapon):
    def draw(p):
        head_dot(p)
        arm_up(p)
        (p.hammer if weapon == "hammer" else p.axe)(262, 160, 0, 0.75)
        p.bolt(300, 0, 266, 70, 14)
        for a in range(200, 341, 35):
            r = math.radians(a)
            p.rough([(262 + 95 * math.cos(r), 100 + 95 * math.sin(r)), (262 + 135 * math.cos(r), 100 + 135 * math.sin(r))], 6, jitter=1.0, steps=2)
    return draw


def strike1(p):
    p.anvil(256, 390, 1.1)
    p.hammer(330, 170, 45, 0.7)
    for k in range(3):
        r = 150 + 40 * k
        pts = [(360 + r * math.cos(math.radians(a)), 330 + r * math.sin(math.radians(a))) for a in range(-150, -109, 8)]
        p.rough(pts, 6, jitter=1.2, steps=2)


def strike2(p):
    p.anvil(256, 390, 1.1)
    p.hammer(250, 222, 80, 0.7)
    for a in range(200, 341, 28):
        r = math.radians(a)
        p.rough([(230 + 70 * math.cos(r), 330 + 70 * math.sin(r)), (230 + 125 * math.cos(r), 330 + 125 * math.sin(r))], 7, jitter=1.0, steps=2)


def throw_weapon(weapon):
    def draw(p):
        # Flying up and right toward a dummy's side, motion lines behind.
        if weapon == "pick":
            p.pickaxe(240, 270, 60, 0.7)
        elif weapon == "spear":
            p.poly(230, 270, [(-200, -7), (120, -7), (120, 7), (-200, 7)], -25, 1.0, 8)
            p.poly(230, 270, [(120, -22), (200, 0), (120, 22)], -25, 1.0, 9)
        else:
            p.axe(240, 270, 60, 0.75)
        for y in (330, 390, 450):
            p.rough([(40, y), (130, y - 40)], 7, jitter=1.4, steps=3)
    return draw


def shoot_bow(p):
    # A bow drawn and an arrow flying from it up and right toward a dummy's side.
    p.bow(170, 300, -25, 0.7)
    p.arrow([(260, 250), (440, 160)], 8)
    for y in (380, 430):
        p.rough([(300, y), (380, y - 40)], 6, jitter=1.4, steps=3)


PRACTICE = {
    "RaiseHammer1": raise1("hammer"),
    "RaiseHammer2": raise2("hammer"),
    "RaiseAxe1": raise1("axe"),
    "RaiseAxe2": raise2("axe"),
    "Strike1": strike1,
    "Strike2": strike2,
    "ThrowSpear": throw_weapon("spear"),
    "ThrowAxe": throw_weapon("axe"),
    "ThrowPick": throw_weapon("pick"),
    "ShootBow": shoot_bow,
}

if __name__ == "__main__":
    out = sys.argv[1] if len(sys.argv) > 1 else "."
    os.makedirs(out, exist_ok=True)
    for i, (name, draw) in enumerate(ICONS.items()):
        p = Pen(11 + i)
        p.frame()
        draw(p)
        p.save(os.path.join(out, f"Skill_{name}.png"))
        print(f"Skill_{name}.png")
    if len(sys.argv) > 2:
        os.makedirs(sys.argv[2], exist_ok=True)
        for i, (name, draw) in enumerate(PRACTICE.items()):
            p = Pen(41 + i)
            draw(p)
            p.save(os.path.join(sys.argv[2], f"Practice_{name}.png"))
            print(f"Practice_{name}.png")
