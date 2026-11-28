"""Generates frontend/public/splash/loader.json: the EAS ERP mark (see app-logo.ts) as a Lottie loop.
Coordinates are the 32-unit logo grid x10. Tile = brand colour (re-tinted by splash.js), marks = white."""
import json, sys

S = 10
FR, OP = 60, 96
PRIMARY = [10 / 255, 158 / 255, 198 / 255, 1]
WHITE = [1, 1, 1, 1]


def ease(n):
    return {"i": {"x": [0.2] * n, "y": [1] * n}, "o": {"x": [0.55] * n, "y": [0] * n}}


def keys(frames):
    out = []
    for i, (t, v) in enumerate(frames):
        k = {"t": t, "s": v}
        if i < len(frames) - 1:
            k.update(ease(len(v)))
        out.append(k)
    return {"a": 1, "k": out}


def static(v):
    return {"a": 0, "k": v}


def layer(ind, name, rect, color, anchor, scale, opacity=None, ellipse=False):
    x, y, w, h, r = (v * S for v in rect)
    cx, cy = x + w / 2, y + h / 2
    shape = ({"ty": "el", "d": 1, "s": static([w, h]), "p": static([cx, cy]), "nm": "e"} if ellipse else
             {"ty": "rc", "d": 1, "s": static([w, h]), "p": static([cx, cy]), "r": static(r), "nm": "r"})
    ax, ay = {"left": (x, cy), "top": (cx, y), "center": (cx, cy)}[anchor]
    return {
        "ddd": 0, "ind": ind, "ty": 4, "nm": name, "sr": 1, "ao": 0, "ip": 0, "op": OP, "st": 0, "bm": 0,
        "ks": {"o": opacity or static(100), "r": static(0), "p": static([ax, ay, 0]), "a": static([ax, ay, 0]), "s": scale},
        "shapes": [{"ty": "gr", "nm": "g", "it": [
            shape,
            {"ty": "fl", "c": static(color), "o": static(100), "r": 1, "nm": "f"},
            {"ty": "tr", "p": static([0, 0]), "a": static([0, 0]), "s": static([100, 100]), "r": static(0), "o": static(100)},
        ]}],
    }


def grow(axis, start, end=OP - 14):
    zero = [0, 100, 100] if axis == "x" else [100, 0, 100]
    return keys([(0, zero), (start, zero), (start + 18, [100, 100, 100]), (end, [100, 100, 100]), (end + 12, zero)])


dot_scale = keys([(0, [0, 0, 100]), (46, [0, 0, 100]), (56, [125, 125, 100]), (62, [100, 100, 100]),
                  (OP - 14, [100, 100, 100]), (OP - 4, [0, 0, 100])])
layers = [
    layer(1, "dot", (19.65, 13.9, 4.2, 4.2, 0), WHITE, "center", dot_scale,
          opacity=static(70), ellipse=True),
    layer(2, "bottom", (9, 20.5, 14, 3.5, 1.75), WHITE, "left", grow("x", 30)),
    layer(3, "middle", (9, 14.25, 8.5, 3.5, 1.75), WHITE, "left", grow("x", 20)),
    layer(4, "top", (9, 8, 14, 3.5, 1.75), WHITE, "left", grow("x", 10)),
    layer(5, "spine", (9, 8, 3.5, 16, 1.25), WHITE, "top", grow("y", 0)),
    layer(6, "tile", (0, 0, 32, 32, 8), PRIMARY, "center", static([100, 100, 100])),
]
anim = {"v": "5.7.4", "fr": FR, "ip": 0, "op": OP, "w": 32 * S, "h": 32 * S, "nm": "EAS ERP loader", "ddd": 0,
        "assets": [], "layers": layers, "markers": []}
json.dump(anim, open(sys.argv[1], "w", encoding="utf-8"), separators=(",", ":"))
print("written", sys.argv[1])
