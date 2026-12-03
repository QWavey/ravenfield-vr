"""The launcher icon rendered in 3D: the game's own Eagle soldier (the sandbox's extract, reports/sandbox/data/soldier) wearing a
real Meta Quest 3 model ("Meta Quest 3" by ElinHohler, Sketchfab, CC BY 4.0: credit kept in installer/art/CREDITS.txt).

    python tools/steam-art/render_eagle.py [--quest PATH/Quest3.glb] [--fit dx dy dz scale yaw pitch] [--use]

A small numpy rasteriser (z-buffer, textures, flat light): no GL needed, the same picture every run."""
import argparse
import math
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
SOLDIER = os.path.join(ROOT, "reports", "sandbox", "data", "soldier")
sys.path.insert(0, os.path.join(ROOT, "tools", "sandbox", "app"))
import glb  # noqa: E402


def quat_mat(q):
    x, y, z, w = q
    return np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                     [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                     [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


def rot_y(a):
    c, s = math.cos(a), math.sin(a)
    return np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])


def rot_x(a):
    c, s = math.cos(a), math.sin(a)
    return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])


class Mesh:
    def __init__(self, pos, uv, tri, tex, color=(1, 1, 1), flat=True, nor=None):
        self.pos, self.uv, self.tri, self.tex, self.color, self.flat, self.nor = pos, uv, tri, tex, np.array(color, float), flat, nor
        self.flip_v = False


def soldier():
    z = np.load(os.path.join(SOLDIER, "soldier.npz"))
    tex = np.asarray(Image.open(os.path.join(SOLDIER, "blue.png")).convert("RGB"), float) / 255
    tri = z["indices0"].reshape(-1, 3)  # (the 8-triangle second piece at the mouth has its own material: painted with the uniform it was dark patches)
    m = Mesh(z["positions"].astype(float), z["uvs"].astype(float), tri, tex, flat=True)
    m.flip_v = True  # (Unity uvs: v from the bottom)
    return m


def quest(path):
    import json, struct
    data = open(path, "rb").read()
    n = struct.unpack_from("<I", data, 12)[0]
    node = json.loads(data[20:20 + n])["nodes"][0]
    parts = glb.load(path)[0].primitives
    p = parts[0]
    R = quat_mat(node.get("rotation", [0, 0, 0, 1])) * np.array(node.get("scale", [1, 1, 1]))
    pos = p.positions.astype(float) @ R.T
    nor = p.normals.astype(float) @ quat_mat(node.get("rotation", [0, 0, 0, 1])).T
    img = p.material.image
    tex = np.asarray(img.convert("RGB"), float) / 255 if img is not None else None
    # (brightened: the white shell came out grey under the soldier's light)
    return Mesh(pos, p.uvs.astype(float) if p.uvs is not None else None, p.indices.reshape(-1, 3), tex,
                color=tuple(min(1.6, c * 1.3) for c in p.material.color[:3]), flat=False, nor=nor)


def render(meshes, size, eye, target, fov=22.0, light=(-0.45, 0.6, -0.65), bg=None):
    """Perspective view from eye to target (y up). Returns RGBA."""
    f = np.array(target, float) - eye
    f /= np.linalg.norm(f)
    r = np.cross(f, [0, 1, 0])
    r /= np.linalg.norm(r)
    u = np.cross(r, f)
    L = np.array(light, float)
    L /= np.linalg.norm(L)
    k = 1 / math.tan(math.radians(fov) / 2)
    W = H = size
    color = np.zeros((H, W, 3))
    alpha = np.zeros((H, W))
    zbuf = np.full((H, W), np.inf)
    ys, xs = np.mgrid[0:H, 0:W]
    for m in meshes:
        P = m.pos - eye
        cx, cy, cz = P @ r, P @ u, P @ f
        sx = (cx * k / cz * 0.5 + 0.5) * W
        sy = (0.5 - cy * k / cz * 0.5) * H
        for t in m.tri:
            a, b, c = t
            if min(cz[a], cz[b], cz[c]) <= 0.01:
                continue
            x0, x1 = max(0, int(min(sx[a], sx[b], sx[c]))), min(W - 1, int(max(sx[a], sx[b], sx[c])) + 1)
            y0, y1 = max(0, int(min(sy[a], sy[b], sy[c]))), min(H - 1, int(max(sy[a], sy[b], sy[c])) + 1)
            if x0 > x1 or y0 > y1:
                continue
            den = (sy[b] - sy[c]) * (sx[a] - sx[c]) + (sx[c] - sx[b]) * (sy[a] - sy[c])
            if abs(den) < 1e-9:
                continue
            px = xs[y0:y1 + 1, x0:x1 + 1] + 0.5
            py = ys[y0:y1 + 1, x0:x1 + 1] + 0.5
            w0 = ((sy[b] - sy[c]) * (px - sx[c]) + (sx[c] - sx[b]) * (py - sy[c])) / den
            w1 = ((sy[c] - sy[a]) * (px - sx[c]) + (sx[a] - sx[c]) * (py - sy[c])) / den
            w2 = 1 - w0 - w1
            inside = (w0 >= -1e-6) & (w1 >= -1e-6) & (w2 >= -1e-6)
            if not inside.any():
                continue
            depth = w0 * cz[a] + w1 * cz[b] + w2 * cz[c]
            zb = zbuf[y0:y1 + 1, x0:x1 + 1]
            draw = inside & (depth < zb)
            if not draw.any():
                continue
            # base colour
            if m.tex is not None and m.uv is not None:
                # (pulled 12% toward the triangle's middle: at its edges the soldier's palette texture gave the next
                # square's dark colour, black spots on the face)
                s0, s1 = w0 * 0.88 + 0.04, w1 * 0.88 + 0.04
                s2 = 1 - s0 - s1
                uu = (s0 * m.uv[a, 0] + s1 * m.uv[b, 0] + s2 * m.uv[c, 0])[draw]
                vv = (s0 * m.uv[a, 1] + s1 * m.uv[b, 1] + s2 * m.uv[c, 1])[draw]
                th, tw = m.tex.shape[:2]
                ti = np.clip(((1 - vv % 1.0) * th).astype(int), 0, th - 1)  # (glTF and the extract keep v from the top: image rows from the bottom)
                ti = ti if m.flip_v else np.clip((vv % 1.0 * th).astype(int), 0, th - 1)
                tj = np.clip((uu % 1.0 * tw).astype(int), 0, tw - 1)
                base = m.tex[ti, tj] * m.color
            else:
                base = np.tile(m.color, (draw.sum(), 1))
            # light
            if m.flat or m.nor is None:
                n = np.cross(m.pos[b] - m.pos[a], m.pos[c] - m.pos[a])
                n = n / (np.linalg.norm(n) + 1e-12)
                if n @ (eye - m.pos[a]) < 0:
                    n = -n
                d = max(0.0, n @ L)
                shade = np.full(draw.sum(), 0.42 + 0.68 * d)
            else:
                nn = (w0[..., None] * m.nor[a] + w1[..., None] * m.nor[b] + w2[..., None] * m.nor[c])[draw]
                nn /= np.linalg.norm(nn, axis=1, keepdims=True) + 1e-12
                shade = 0.42 + 0.68 * np.clip(nn @ L, 0, 1)
            col = np.clip(base * shade[:, None], 0, 1)
            sub = color[y0:y1 + 1, x0:x1 + 1]
            sub[draw] = col
            alpha[y0:y1 + 1, x0:x1 + 1][draw] = 1
            zb[draw] = depth[draw]
    out = np.dstack([color, alpha])
    return Image.fromarray((out * 255).astype(np.uint8), "RGBA")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--quest", default=r"C:\Users\Flo\Downloads\meta-quest-3\source\Quest3.glb")
    ap.add_argument("--probe", action="store_true", help="render the headset alone from six sides")
    ap.add_argument("--fit", nargs=6, type=float, default=None, metavar=("dx", "dy", "dz", "scale", "yaw", "pitch"))
    ap.add_argument("--size", type=int, default=512)
    ap.add_argument("--zoom-out", type=float, default=1.0, help="a wider view at the same head size (size grows with it)")
    ap.add_argument("--out", default=os.path.join(HERE, "options", "eagle3d.png"))
    a = ap.parse_args()
    q = quest(a.quest)
    if a.probe:
        c = q.pos.mean(0)
        span = np.ptp(q.pos, 0).max()
        tiles = []
        for name, d in (("+x", (1, 0, 0)), ("-x", (-1, 0, 0)), ("+z", (0, 0, 1)), ("-z", (0, 0, -1)), ("+y", (0, 1, 0.001)), ("-y", (0, -1, 0.001))):
            eye = c + np.array(d) * span * 4
            im = render([q], 256, eye, c)
            ImageDraw.Draw(im).text((4, 4), name, fill=(255, 0, 0, 255))
            tiles.append(im)
        sheet = Image.new("RGBA", (256 * 6, 256), (40, 40, 40, 255))
        for i, t in enumerate(tiles):
            sheet.alpha_composite(t, (i * 256, 0))
        sheet.save(a.out)
        print("bbox", q.pos.min(0), q.pos.max(0))
        return
    s = soldier()
    meshes = [s]
    if a.fit:
        dx, dy, dz, sc, yaw, pitch = a.fit
        R = rot_y(math.radians(yaw)) @ rot_x(math.radians(pitch))
        c = q.pos.mean(0)
        c[0] = (q.pos[:, 0].min() + q.pos[:, 0].max()) / 2  # (sideways: the box's middle; the vertex average sat 1 cm to one side)
        q.pos = (q.pos - c) @ R.T * sc + np.array([dx, dy, dz])
        if q.nor is not None:
            q.nor = q.nor @ R.T
        meshes.append(q)
    head = np.array([0.0, 1.60, -0.05])
    eye = head + np.array([0.0, 0.04, -2.2])
    fov = math.degrees(2 * math.atan(math.tan(math.radians(13) / 2) * a.zoom_out))
    im = render(meshes, round(a.size * a.zoom_out), eye, head, fov=fov)
    im.save(a.out)
    print("wrote", a.out)


if __name__ == "__main__":
    main()
