"""The body view: a figure with the weapons it carries, placed as the mod places them, to see where holstered and carried
weapons hang without the game (the user, 2026-12-02: "make the editor better so we see characters and stuff").

Two figures stand side by side:
- you (the VR player): the holster copies of your loadout at the body spots of src/Weapons/BodyZones.cs, each turned and
  placed as src/Weapons/HolsterDisplay.cs does (Boneworks or Classic layout, long holsters shown or not, left-handed);
- another player's soldier as you see him in multiplayer: the long gun he does not hold across his back and the sidearm at
  his thigh, as src/Net/NetAvatar.cs (KeepCarried, MakeCopy) hangs them.

A copy rising over the figure's head is drawn red and listed. "Measure as before the fix" measures every gun by all its
drawn parts, as the mod did up to 1.19.73: a laser's beam (a metre long, 2 mm thick) or a duplicate set far off the gun made a
pistol a metre long, and its copy hung over the head. The fixed rule is src/Weapons/ModelBox.cs, ported here (part_box).

The models are the exported first-person ones (reports/sandbox/data/weapons), at rest with the barrel along +X and the top up;
the game hangs its third-person copies, which are near the same size. Run with --check for the numbers without a window.

World here: metres, +Y up, the figures face -Z (their right is +X)."""
import json
import math
import os
import re
import sys

import numpy as np

import glb
from scene import Weapon

UP = np.array([0.0, 1.0, 0.0])
FWD = np.array([0.0, 0.0, -1.0])
RIGHT = np.array([1.0, 0.0, 0.0])


def _n(v):
    v = np.asarray(v, dtype=np.float64)
    m = np.linalg.norm(v)
    return v / m if m > 1e-9 else v


# ---- the gun's own box (src/Weapons/ModelBox.cs) ---------------------------------------------------------------------------

def is_beam(size):
    """A line, not a part: its longest side over 25 cm and its middle side under 1.5 cm (a laser's beam)."""
    s = sorted(abs(float(x)) for x in size)
    # (Or a sheet: two sides over a metre. No gun is; a scope's picture plane or a backdrop is: the RPG-7's "7Plane" is 3.2 m square.)
    return s[2] > 0.25 and s[1] < 0.015 or s[1] > 1.0


def node_boxes(w):
    """Each drawn part's box at rest in the world (barrel +X, top +Y, grip at the origin): (min, max) pairs."""
    out = []
    R, t = w.W0[:3, :3], w.W0[:3, 3]
    for n in w.nodes:
        pts = [p.positions[np.unique(p.indices)] for p in n.primitives if len(p.indices)]
        if not pts:
            continue
        p = np.concatenate(pts).astype(np.float64) @ R.T + t
        lo, hi = p.min(axis=0), p.max(axis=0)
        if np.linalg.norm(hi - lo) < 1e-4:
            continue  # (scaled to nothing: the parked ammunition)
        out.append((lo, hi))
    return out


def combine(boxes):
    """ModelBox.Combine: the parts together, leaving out one whose middle is over max(0.75 m, 3 x the usual distance) from the
    parts' median middle. (min, max) or None."""
    if not boxes:
        return None
    centres = np.array([(lo + hi) * 0.5 for lo, hi in boxes])
    n = len(centres)
    biggest = int(np.argmax([float(np.dot(hi - lo, hi - lo)) for lo, hi in boxes]))
    middle = centres[biggest] if n <= 2 else np.array([sorted(centres[:, a])[n // 2] for a in range(3)])
    d = np.linalg.norm(centres - middle, axis=1)
    usual = sorted(d)[(n - 1) // 2]
    far = max(0.75, 3.0 * usual)
    kept = [b for i, (b, dist) in enumerate(zip(boxes, d)) if i == biggest or dist <= far]
    if not kept:
        return None
    return np.min([b[0] for b in kept], axis=0), np.max([b[1] for b in kept], axis=0)


def stray_nodes(w):
    """The parts the game's copy does not draw: beams and parts set far off the gun (WeaponDrops.StripStrays, ModelBox), and a
    magazine parked away from the gun (its parked ammunition is hidden by scale in the game)."""
    out = set()
    R, t = w.W0[:3, :3], w.W0[:3, 3]
    boxes, owners = [], []
    for n in w.nodes:
        if n.role == 'magazine' and np.linalg.norm(w.mag_parked) > 0.05:
            out.add(id(n))
            continue
        pts = [p.positions[np.unique(p.indices)] for p in n.primitives if len(p.indices)]
        if not pts:
            continue
        p = np.concatenate(pts).astype(np.float64) @ R.T + t
        lo, hi = p.min(axis=0), p.max(axis=0)
        if is_beam(hi - lo):
            out.add(id(n))
            continue
        boxes.append((lo, hi))
        owners.append(n)
    kept = combine(boxes)
    if kept is not None:
        lo, hi = kept
        for (blo, bhi), n in zip(boxes, owners):
            if np.any(blo < lo - 1e-6) or np.any(bhi > hi + 1e-6):
                out.add(id(n))
    return out


def part_box(w, before_fix=False):
    """The box the mod places a copy by: every drawn part (before the fix) or the gun's own parts (ModelBox)."""
    boxes = node_boxes(w)
    if before_fix:
        if not boxes:
            return None
        return np.min([b[0] for b in boxes], axis=0), np.max([b[1] for b in boxes], axis=0)
    return combine([b for b in boxes if not is_beam(b[1] - b[0])])


# ---- the body spots (src/Weapons/BodyZones.cs ComputeSpots) ----------------------------------------------------------------

SPOTS = ['BackDominant', 'BackOff', 'HandgunDominant', 'HandgunOff', 'Gear', 'GearOff', 'GearDominant']
LONG_SPOTS = [0, 1, 4, 5, 6, 2, 3]
HAND_SPOTS = [2, 3, 6, 5, 4, 1, 0]
GEAR_SPOTS = [4, 5, 6, 3, 2, 1, 0]
GEAR_SPOTS_BONEWORKS = [4, 6, 5, 3, 2, 1, 0]


def spots(eye, boneworks=True, left_handed=False, origin=np.zeros(3)):
    """Every spot's place for a head at eye height looking along -Z (BodyZones.ComputeSpots with the head level)."""
    side = -1.0 if left_handed else 1.0
    head = origin + UP * eye
    height = eye if 0.3 < eye < 2.3 else 1.65
    pivot = head + UP * -0.09 + FWD * -0.08
    neck = pivot - UP * 0.03
    chest = neck - UP * 0.22 + FWD * 0.12
    waist = neck - UP * (0.44 * height - 0.12) + FWD * 0.14
    belt = neck - UP * (0.38 * height - 0.12) + FWD * 0.14
    back_shoulder = neck + UP * 0.05 - FWD * 0.12 + RIGHT * (0.17 * side)
    off_back_shoulder = neck + UP * 0.05 - FWD * 0.12 - RIGHT * (0.17 * side)
    if boneworks:
        underarm = neck - UP * 0.28 + FWD * 0.02
        return [back_shoulder, off_back_shoulder, underarm + RIGHT * (0.17 * side), underarm - RIGHT * (0.17 * side),
                belt - FWD * 0.29, belt - RIGHT * (0.09 * side), belt + RIGHT * (0.09 * side)]
    return [back_shoulder, off_back_shoulder, waist + RIGHT * (0.18 * side), waist - RIGHT * (0.18 * side) + FWD * 0.06,
            chest, chest - RIGHT * (0.13 * side), chest + RIGHT * (0.13 * side) - UP * 0.08]


def kind_of(spot, boneworks):
    if spot in (0, 1):
        return 'Back'
    if spot in (2, 3):
        return 'Underarm' if boneworks else 'Hip'
    if spot == 4:
        return 'LowerBack' if boneworks else 'Chest'
    return 'Belt' if boneworks else 'Chest'


def side_of(spot, left_handed):
    dom = -1.0 if left_handed else 1.0
    return dom if spot in (0, 2, 6) else -dom if spot in (1, 3, 5) else 0.0


def carry_of(rig):
    """BodyZones.CarryOf from the weapon's own slot type and kind (what the export says of it)."""
    action = rig.get('action')
    if action in ('Throwable', 'Melee', 'NoAmmo'):
        return 'Gear'
    slot = rig.get('slot', 0)
    if slot in (0, 3):
        return 'Long'
    return 'Hand'


def assign(rigs, boneworks):
    """Spot -> loadout index (BodyZones.AssignHolsters): each weapon to the first free spot of its kind's order."""
    taken = [-1] * 7
    for i, rig in enumerate(rigs):
        if rig is None:
            continue
        carry = carry_of(rig)
        order = LONG_SPOTS if carry == 'Long' else HAND_SPOTS if carry == 'Hand' else GEAR_SPOTS_BONEWORKS if boneworks else GEAR_SPOTS
        for s in order:
            if taken[s] < 0:
                taken[s] = i
                break
    return taken


# ---- placing a copy ---------------------------------------------------------------------------------------------------------

def basis(forward, up):
    """Unity's LookRotation(forward, up) as columns (forward, up, forward x up) in this right-handed world."""
    f = _n(forward)
    u = _n(up - f * np.dot(up, f))
    if np.linalg.norm(u) < 1e-6:
        u = _n(np.cross(f, RIGHT if abs(f[0]) < 0.9 else UP))
    return np.column_stack([f, u, np.cross(f, u)])


def matrix(rot, pos):
    m = np.eye(4)
    m[:3, :3] = rot
    m[:3, 3] = pos
    return m


def fit_upright(direction, length, span, side_dir):
    """A long weapon's line tipped toward the level until its height fits in span metres (it lies across the back instead):
    the way it goes sideways and back is kept. HolsterDisplay.FitUpright, NetAvatar's."""
    d = _n(direction)
    if length * abs(float(d[1])) <= span or length <= 1e-6:
        return d
    y = math.copysign(min(1.0, span / length), float(d[1]))
    flat = d - UP * d[1]
    if np.linalg.norm(flat) < 1e-4:
        flat = side_dir
    return _n(_n(flat) * math.sqrt(max(0.0, 1.0 - y * y)) + UP * y)


def holster_pose(box, kind, at, side, dom):
    """HolsterDisplay.Place (at rest, not reached for): the model's place as a 4x4 (rest world -> world), and its length."""
    lo, hi = box
    centre_rest = (lo + hi) * 0.5
    full = float(hi[0] - lo[0])  # (the barrel is +X here; the game measures the longest side)
    length = min(max(full, 0.1), 1.6)
    if kind == 'Back':  # (the Boneworks layout's back; the classic one is below)
        barrel = _n(-UP * 0.93 + RIGHT * (0.22 * side) - FWD * 0.12)
        top = FWD
        centre = at + barrel * min(0.2, length * 0.22) - FWD * 0.04
    elif kind == 'BackClassic':
        barrel = _n(UP * 0.93 + RIGHT * (0.28 * side) - FWD * 0.12)
        top = -FWD
        centre = at - UP * min(0.22, length * 0.3) - FWD * 0.06 + RIGHT * (0.04 * side)
    elif kind == 'Hip':
        barrel = _n(-UP + FWD * 0.12)
        top = FWD
        centre = at + RIGHT * (0.05 * side) - UP * (0.04 + max(0.0, length * 0.5 - 0.2))
    elif kind == 'Underarm':
        barrel = _n(-UP * 0.8 - FWD * 0.6)
        top = _n(UP * 0.6 - FWD * 0.8)
        centre = at + RIGHT * (0.035 * side)
    elif kind == 'LowerBack':
        barrel = -RIGHT * dom
        top = UP
        centre = at - FWD * 0.02
    elif kind == 'Belt':
        barrel = _n(-UP + FWD * 0.15)
        top = FWD
        centre = at - UP * min(0.12, length * 0.3) + FWD * 0.03
    else:  # Chest
        barrel = _n(UP * 0.45 + RIGHT * (0.89 * (side if side != 0 else dom)))
        top = -FWD
        centre = at + FWD * 0.06 - UP * 0.07
    if kind in ('Back', 'BackClassic'):
        # Too long to stand between the ground and the head (a launcher with its rocket, 1.8 m and more): it lies more across the back.
        span = float(at[1]) + 0.10 - 0.2
        flat_barrel = barrel - FWD * float(np.dot(barrel, FWD)) if full * abs(float(barrel[1])) > span else barrel
        fitted = fit_upright(flat_barrel, full, span, RIGHT * (side if side != 0 else dom))
        if kind == 'Back':
            centre = centre + (fitted - barrel) * min(0.2, length * 0.22)  # (its centre hangs along the barrel from the shoulder)
        barrel = fitted
        # Its top end no higher than 12 cm over the shoulder spot (under the head): a long one hangs lower instead (HolsterDisplay).
        rise = abs(float(barrel[1])) * full * 0.5 + 0.03
        centre = centre - UP * max(0.0, float(centre[1]) + rise - (float(at[1]) + 0.10))
    rot = basis(barrel, top)  # the rest frame is the identity (barrel +X, top +Y): its turn is this basis
    return matrix(rot, centre - rot @ centre_rest), length


def carried_pose(box, on_back, bone, before_fix):
    """NetAvatar.MakeCopy: the long gun across the soldier's back (at his chest bone) or the sidearm down his right thigh."""
    lo, hi = box
    e = (hi - lo) * 0.5
    centre = (lo + hi) * 0.5
    axes = np.eye(3)
    a = int(np.argmax(e))
    rest = [i for i in range(3) if i != a]
    along = axes[a]
    thin = axes[min(rest, key=lambda i: e[i])]
    if on_back:
        want_along = _n(UP * 0.82 + RIGHT * 0.57) if before_fix else _n(UP * 0.62 + RIGHT * 0.78)
        if not before_fix:
            # (A launcher too long for the back's height lies flatter: from a hand under the head to 15 cm over the ground.)
            want_along = fit_upright(want_along, float(e.max()) * 2.0, float(bone[1]) + 0.25 - 0.2, RIGHT)
        want_thin = -FWD
    else:
        want_along, want_thin = -UP, RIGHT
    rot = basis(want_along, want_thin) @ basis(along, thin).T
    half = float(e.max())
    sink = 0.0 if before_fix or not on_back else min(max(half * want_along[1] - 0.25, 0.0), 0.45)
    thinnest = float(e.min())
    place = bone - FWD * (0.13 + thinnest) + UP * (0.02 - sink) if on_back else bone + RIGHT * (0.07 + thinnest) - UP * 0.14
    return matrix(rot, place - rot @ centre)


def top_of(box, m):
    lo, hi = box
    corners = np.array([[x, y, z, 1.0] for x in (lo[0], hi[0]) for y in (lo[1], hi[1]) for z in (lo[2], hi[2])])
    return float((corners @ m.T)[:, 1].max())


# ---- the figures --------------------------------------------------------------------------------------------------------

def _box_primitive(lo, hi, color):
    lo, hi = np.asarray(lo, np.float32), np.asarray(hi, np.float32)
    faces = [((0, 1), (1, 2), 0), ((0, 1), (1, 2), 1)]  # placeholder, built below
    verts, norms, idx = [], [], []
    for axis in range(3):
        for sign in (-1, 1):
            n = np.zeros(3, np.float32)
            n[axis] = sign
            a, b = [(axis + 1) % 3, (axis + 2) % 3]
            quad = []
            for u, v in ((0, 0), (1, 0), (1, 1), (0, 1)):
                p = np.zeros(3, np.float32)
                p[axis] = hi[axis] if sign > 0 else lo[axis]
                p[a] = hi[a] if u else lo[a]
                p[b] = hi[b] if v else lo[b]
                quad.append(p)
            base = len(verts)
            verts += quad
            norms += [n] * 4
            tri = [0, 1, 2, 0, 2, 3]
            if sign < 0:
                tri = [0, 2, 1, 0, 3, 2]
            idx += [base + i for i in tri]
    del faces
    mat = glb.Material('figure', color, None, False, False)
    return glb.Primitive(np.array(verts, np.float32), np.array(norms, np.float32), None, np.array(idx, np.uint32), mat)


def figure(eye, origin, color=(0.55, 0.58, 0.62, 1.0)):
    """A plain figure for a head at this eye height: boxes for the head, body, arms and legs. Its head's top."""
    h = eye + 0.11
    o = np.asarray(origin, np.float64)
    parts = []

    def box(lo, hi, c=color):
        parts.append(_box_primitive(o + np.array(lo), o + np.array(hi), c))

    box((-0.09, h - 0.24, -0.08), (0.09, h, 0.12), (0.72, 0.62, 0.55, 1.0))  # the head (the eyes at its front, -Z)
    box((-0.2, 0.5 * h, -0.11), (0.2, h - 0.27, 0.11))  # the body, hips to shoulders
    box((-0.06, h - 0.3, -0.05), (0.06, h - 0.24, 0.05))  # the neck
    for s in (-1, 1):
        box((s * 0.21 - 0.05, 0.5 * h - 0.02, -0.05), (s * 0.21 + 0.05, h - 0.29, 0.05))  # the arms, hanging
        box((s * 0.1 - 0.07, 0.0, -0.07), (s * 0.1 + 0.07, 0.5 * h, 0.07))  # the legs
    return glb.Node('figure', 'figure', parts), h


# ---- the game's own soldier (tools/sandbox/extract_soldier.py) ----------------------------------------------------------------

class Soldier:
    """The game's soldier mesh in its stored pose, with the blue and red uniforms, and its bones (the humanoid map read off its tree:
    Hips Bone, Spine Bone.001, Chest Bone.002 (the shoulders' parent), Neck Bone.003, Head Bone.004, RightUpperLeg Leg.R)."""
    CHEST, RIGHT_UPPER_LEG = 'Bone.002', 'Leg.R'

    def __init__(self, folder):
        from PIL import Image
        d = np.load(os.path.join(folder, 'soldier.npz'))
        info = json.load(open(os.path.join(folder, 'soldier.json'), encoding='utf-8'))
        self.height = float(info['height'])
        self.bones = {k: np.array(v, np.float64) for k, v in info['bones'].items()}
        idx = [d[k] for k in sorted(d.files) if k.startswith('indices')]
        self.nodes = {}
        for team in ('blue', 'red'):
            img = Image.open(os.path.join(folder, team + '.png')).convert('RGBA')
            mat = glb.Material('Actor ' + team, (1.0, 1.0, 1.0, 1.0), img, False, False)
            prims = [glb.Primitive(d['positions'], d['normals'], d['uvs'], i, mat) for i in idx if len(i)]
            self.nodes[team] = glb.Node('soldier ' + team, 'soldier', prims)

    @staticmethod
    def load(repo_data):
        folder = os.path.join(os.path.dirname(repo_data), 'soldier')
        if not os.path.isfile(os.path.join(folder, 'soldier.npz')):
            return None
        try:
            return Soldier(folder)
        except Exception:  # (a cut-off npz is a BadZipFile, a null height a TypeError: the view opened with neither; sandbox scout)
            return None

    @property
    def eye(self):
        return self.height - 0.13  # (the eyes about 13 cm under the top of the head)


# ---- the scene -------------------------------------------------------------------------------------------------------------

class BodyScene:
    """What the body view draws: the two figures, the copies on them, and lines over the heads. Has what Viewport asks of a scene."""

    def __init__(self, data_dir):
        self.data_dir = data_dir
        self.soldier = Soldier.load(data_dir)  # (None: not extracted; plain figures then)
        self.weapon = None
        self.laser_hand = None
        self.right = None
        self._weapons = {}
        self.loadout = [None] * 5  # weapon folder ids, the player's
        self.boneworks = True
        self.show_long = False
        self.left_handed = False
        self.before_fix = False
        self.eye = 1.65
        self.soldier_eye = self.soldier.eye if self.soldier is not None else 1.7
        self.held_slot = -1  # what the other player holds (not shown on him): -1 nothing
        self.draws = []
        self.lines = []
        self.report = []
        self._figures = []
        self.update()

    # (the Viewport's asks)
    def hands(self):
        return []

    @property
    def floor(self):
        return 0.0

    def laser_origin(self):
        return None

    def marker_lines(self):
        return self.lines

    def extra_nodes(self):
        out = [f for f, _ in self._figures]
        if self.soldier is not None:
            out += list(self.soldier.nodes.values())
        for w in self._weapons.values():
            out += list(w.nodes)
        return out

    def extra_draws(self):
        return self.draws

    def move_weapon(self, M):
        pass

    def weapon_of(self, wid):
        if not wid:
            return None
        w = self._weapons.get(wid)
        if w is None:
            folder = os.path.join(self.data_dir, wid)
            if not os.path.isfile(os.path.join(folder, 'rig.json')):
                return None
            w = Weapon(folder)
            w.set_state(0, 0, 0)
            self._weapons[wid] = w
        return w

    def update(self):
        """Everything placed again from the settings (cheap: boxes and matrices)."""
        self.draws, self.lines, self.report = [], [], []
        you = np.array([0.0, 0.0, 0.0])
        him = np.array([1.1, 0.0, 0.0])
        sol = self.soldier
        if sol is not None:
            # The game's soldiers: you in blue, scaled to your eye height; the other player in red, at the game's size.
            k = (self.eye + 0.13) / sol.height
            self._figures = []
            mine = np.diag([k, k, k, 1.0])
            mine[:3, 3] = you
            his = np.eye(4)
            his[:3, 3] = him
            self.draws += [(sol.nodes['blue'], mine), (sol.nodes['red'], his)]
            top_you, top_him = sol.height * k, sol.height
            chest = him + sol.bones[Soldier.CHEST]
            thigh = him + sol.bones[Soldier.RIGHT_UPPER_LEG]
        else:
            fy, top_you = figure(self.eye, you)
            fh, top_him = figure(self.soldier_eye, him, (0.42, 0.5, 0.4, 1.0))
            self._figures = [(fy, top_you), (fh, top_him)]
            self.draws += [(fy, np.eye(4)), (fh, np.eye(4))]
            chest = him + UP * (0.79 * (self.soldier_eye + 0.11))
            thigh = him + UP * (0.53 * (self.soldier_eye + 0.11)) + RIGHT * 0.1
        for o, top in ((you, top_you), (him, top_him)):
            r = 0.25
            sq = [o + np.array(p) for p in ((-r, top, -r), (r, top, -r), (r, top, -r), (r, top, r), (r, top, r), (-r, top, r), (-r, top, r), (-r, top, -r))]
            self.lines.append((np.array(sq), (0.95, 0.85, 0.3, 1.0)))
        weapons = [self.weapon_of(wid) for wid in self.loadout]
        rigs = [w.rig if w is not None else None for w in weapons]
        # You: the holster copies.
        taken = assign(rigs, self.boneworks)
        places = spots(self.eye, self.boneworks, self.left_handed, you)
        dom = -1.0 if self.left_handed else 1.0
        self.report.append('You (holsters):')
        for spot, i in enumerate(taken):
            if i < 0:
                continue
            w = weapons[i]
            box = part_box(w, self.before_fix)
            if box is None:
                continue
            kind = kind_of(spot, self.boneworks)
            kind_place = 'BackClassic' if kind == 'Back' and not self.boneworks else kind
            m, length = holster_pose(box, kind_place, places[spot], side_of(spot, self.left_handed), dom)
            long_kind = carry_of(w.rig) == 'Long'
            hidden = not self.show_long and (long_kind or (not self.before_fix and length > 0.9))
            name = f'slot {i}: {w.name} at {SPOTS[spot]} ({kind}), {length * 100:.0f} cm long'
            if hidden:
                self.report.append(f'  {name}: not drawn (long holsters off)')
                continue
            self._place(w, m, box, top_you, name)
        # Him: the carried copies.
        self.report.append('Another player (multiplayer, what he carries):')
        for slot, on_back, bone in ((0, True, chest), (1, False, thigh)):
            w = weapons[slot] if slot < len(weapons) else None
            if w is None or slot == self.held_slot:
                continue
            box = part_box(w, self.before_fix)
            if box is None:
                continue
            m = carried_pose(box, on_back, bone, self.before_fix)
            self._place(w, m, box, top_him, f'slot {slot}: {w.name} on his {"back" if on_back else "thigh"}')

    def _place(self, w, m, box, head_top, name):
        top = top_of(box, m)
        over = top - head_top
        bad = over > 0.0
        tint = (0.35, 0.0, 0.0) if bad else (0.0, 0.0, 0.0)
        strays = set() if self.before_fix else stray_nodes(w)
        for node in w.nodes:
            if id(node) in strays:
                continue  # (not drawn by the fixed copy, as the game's template leaves them out)
            self.draws.append((node, m @ w.W0 @ node.sim, tint))
        self.report.append(f'  {name}: top {top:.2f} m, ' + (f'{over * 100:.0f} cm OVER the head' if bad else f'{-over * 100:.0f} cm under the head top'))


# ---- the window -------------------------------------------------------------------------------------------------------------

def open_window(repo, parent=None):
    """The body view as its own window (from the sandbox's Advanced tab)."""
    from PyQt6.QtCore import Qt
    from PyQt6.QtWidgets import QHBoxLayout, QVBoxLayout, QWidget
    from qfluentwidgets import BodyLabel, CaptionLabel, CheckBox, ComboBox, DoubleSpinBox, StrongBodyLabel, SubtitleLabel
    from viewport import Viewport

    data = os.path.join(repo, 'reports', 'sandbox', 'data', 'weapons')
    scene = BodyScene(data)
    ids = sorted(d for d in os.listdir(data) if os.path.isfile(os.path.join(data, d, 'rig.json'))) if os.path.isdir(data) else []
    names = {}
    for d in ids:
        try:
            r = json.load(open(os.path.join(data, d, 'rig.json'), encoding='utf-8'))
            names[d] = f"{r.get('key', d).split('#')[0]}  (slot {r.get('slot', '?')})"
        except (OSError, ValueError):
            names[d] = d

    win = QWidget(parent, Qt.WindowType.Window)
    win.setWindowTitle('Ravenfield VR Sandbox: body view')
    win.resize(1280, 820)
    h = QHBoxLayout(win)
    side = QWidget()
    side.setFixedWidth(400)
    sv = QVBoxLayout(side)
    sv.addWidget(SubtitleLabel('Body view'))
    hint = CaptionLabel('Left: you, with your holster copies. Right: another player as you see him in multiplayer, the long gun he does '
                        'not hold on his back and his sidearm at the thigh. A copy over the head is red. The yellow squares mark the '
                        'tops of the heads.')
    hint.setWordWrap(True)
    sv.addWidget(hint)
    view = Viewport(scene)
    view.show_gizmo = False
    view.show_axes = True
    view.target = np.array([0.55, 1.1, 0.0])
    view.dist = 3.2
    view.yaw, view.pitch = 35.0, 8.0

    def refresh():
        scene.update()
        view.rebuild()
        report.setText('\n'.join(scene.report))
        view.update()

    combos = []
    sv.addWidget(StrongBodyLabel('Loadout (the slot is the weapon\'s own type)'))
    defaults = ['HK416_HK416', 'FNX-45__LASER__FNX-45_Laser', '', '', '']
    for i in range(5):
        c = ComboBox()
        c.addItem('(none)', userData='')
        for d in ids:
            c.addItem(names[d], userData=d)
        want = defaults[i] if defaults[i] in ids else ''
        c.setCurrentIndex(ids.index(want) + 1 if want else 0)
        scene.loadout[i] = want or None
        c.currentIndexChanged.connect(lambda _, i=i, c=c: (scene.loadout.__setitem__(i, c.currentData() or None), refresh()))
        row = QHBoxLayout()
        row.addWidget(CaptionLabel(f'{i}'))
        row.addWidget(c, 1)
        sv.addLayout(row)
        combos.append(c)

    def check(text, attr, tip=''):
        b = CheckBox(text)
        b.setChecked(bool(getattr(scene, attr)))
        b.setToolTip(tip)
        b.stateChanged.connect(lambda _: (setattr(scene, attr, b.isChecked()), refresh()))
        sv.addWidget(b)
        return b

    def preset(load):
        for i, c in enumerate(combos):
            want = load[i] if i < len(load) and load[i] in ids else ''
            c.setCurrentIndex(ids.index(want) + 1 if want else 0)

    from qfluentwidgets import PushButton
    b = PushButton('The 2026-12-02 case: ARS HK416 + ARS Glock 19')
    b.setToolTip('The loadout of the floating-gun report. Tick "Measure as before the fix" to see it float.')
    b.clicked.connect(lambda: preset(['ARS_HK416_HK416', 'ARS_Glock_19_G19']))
    sv.addWidget(b)
    note = CaptionLabel('Skinned exports (the ARS guns) carry loose pieces at their rest pose (a magazine beside the figure): the game '
                        'draws those posed, on the gun.')
    note.setWordWrap(True)
    sv.addWidget(note)
    check('Standard layout (off: Classic)', 'boneworks')
    check('Show long holsters', 'show_long')
    check('Left-handed', 'left_handed')
    check('Measure as before the fix (1.19.73)', 'before_fix', 'Every drawn part counted, the laser beams too: the floating copies.')
    held = ComboBox()
    held.addItems(['He holds nothing', 'He holds slot 0', 'He holds slot 1'])
    held.currentIndexChanged.connect(lambda i: (setattr(scene, 'held_slot', i - 1), refresh()))
    sv.addWidget(held)
    eye = DoubleSpinBox()
    eye.setRange(1.0, 2.1)
    eye.setSingleStep(0.05)
    eye.setValue(scene.eye)
    eye.valueChanged.connect(lambda v: (setattr(scene, 'eye', v), refresh()))
    row = QHBoxLayout()
    row.addWidget(CaptionLabel('Your eye height (m)'))
    row.addWidget(eye)
    sv.addLayout(row)
    report = BodyLabel('')
    report.setWordWrap(True)
    sv.addWidget(report, 1)
    h.addWidget(side)
    h.addWidget(view, 1)
    report.setText('\n'.join(scene.report))
    win.show()
    return win


def check(repo):
    """Without a window: the numbers for a few loadouts, before and after the fix."""
    data = os.path.join(repo, 'reports', 'sandbox', 'data', 'weapons')
    scene = BodyScene(data)
    cases = [['ARS_HK416_HK416', 'ARS_Glock_19_G19', '', '', ''],
             ['', 'FNX-45_LASER_FNX-45_LASER', '', '', ''],
             ['', 'P220_G_AKIMBO_P220_G_AKIMBO', '', '', '']]
    bad_after = 0
    for loadout in cases:
        loadout = [x if x and os.path.isdir(os.path.join(data, x)) else None for x in loadout]
        if not any(loadout):
            continue
        for before in (True, False):
            scene.loadout = loadout
            scene.before_fix = before
            scene.update()
            print(('BEFORE the fix' if before else 'after the fix') + ':')
            for line in scene.report:
                print('  ' + line)
                if not before and 'OVER' in line:
                    bad_after += 1
    # Every exported weapon alone in a pistol slot and on the back: how many rise over the head now.
    over = []
    for wid in sorted(os.listdir(data)):
        w = scene.weapon_of(wid)
        if w is None:
            continue
        box = part_box(w)
        if box is None:
            continue
        length = float(box[1][0] - box[0][0])
        kind = carry_of(w.rig)
        if kind == 'Long' or length > 0.9:
            continue  # (not drawn with long holsters off)
        place = spots(1.65)[2]
        m, _ = holster_pose(box, 'Underarm' if kind == 'Hand' else 'Belt', place, 1.0, 1.0)
        if top_of(box, m) > 1.76:
            over.append(w.name)
    print(f'{len(over)} drawn holster copies over the head of a 1.65 m eye height:', ', '.join(over[:20]))
    return bad_after + len(over)


def check_all(repo, part=0, parts=1):
    """Every exported weapon at every place it can hang, on the game's soldier: what rises over the head, sinks under the feet or
    hangs off its anchor (its box's nearest point over 25 cm from the spot or bone). Returns the number of problems. With parts: every
    parts-th weapon from the part-th on, so the suite looks at all of them in several processes side by side."""
    data = os.path.join(repo, 'reports', 'sandbox', 'data', 'weapons')
    scene = BodyScene(data)
    sol = scene.soldier
    eye = sol.eye if sol is not None else 1.65
    head_top = eye + 0.13 if sol is not None else eye + 0.11
    chest = sol.bones[Soldier.CHEST] if sol is not None else UP * 1.35
    thigh = sol.bones[Soldier.RIGHT_UPPER_LEG] if sol is not None else UP * 0.95 + RIGHT * 0.1
    problems = []

    body_axis = np.zeros(3)  # (the figure stands at the origin: its middle line is the vertical through it)

    def judge(name, where, box, m, anchor):
        lo, hi = box
        corners = np.array([[x, y, z, 1.0] for x in (lo[0], hi[0]) for y in (lo[1], hi[1]) for z in (lo[2], hi[2])]) @ m.T
        top, bottom = corners[:, 1].max(), corners[:, 1].min()
        wlo, whi = corners[:, :3].min(axis=0), corners[:, :3].max(axis=0)
        off = float(np.linalg.norm(np.clip(anchor, wlo, whi) - anchor))  # the anchor's distance from the copy's box
        bad = []
        if top > head_top:
            bad.append(f'{(top - head_top) * 100:.0f} cm over the head')
        if bottom < 0.02:
            bad.append(f'{(0.02 - bottom) * 100:.0f} cm into the ground')
        if off > 0.25:
            bad.append(f'{off * 100:.0f} cm off its spot')
        mid = (wlo + whi) * 0.5
        out = float(np.hypot(mid[0] - body_axis[0], mid[2] - body_axis[2]))
        if out > 0.45:  # (a launcher slung diagonally across the back is 40 cm out at its middle: right)
            bad.append(f'its middle {out * 100:.0f} cm out from the body')
        if bad:
            problems.append(f'{name} {where}: ' + ', '.join(bad))

    mine = sorted(os.listdir(data))[part::parts]
    for wid in mine:
        w = scene.weapon_of(wid)
        if w is None:
            continue
        box = part_box(w)
        if box is None:
            continue
        carry = carry_of(w.rig)
        length = float(box[1][0] - box[0][0])
        for boneworks in (True, False):
            places = spots(eye, boneworks)
            for spot in range(7):  # (every spot: with its first one taken, a weapon goes on down its kind's list)
                kind = kind_of(spot, boneworks)
                if kind != 'Back' and length > 0.9:
                    continue  # (hidden with long holsters off)
                kp = 'BackClassic' if kind == 'Back' and not boneworks else kind
                m, _ = holster_pose(box, kp, places[spot], side_of(spot, False), 1.0)
                judge(w.name, f'holstered at {SPOTS[spot]} {kind} ({"Standard" if boneworks else "Classic"})', box, m, places[spot])
        on_back = carry == 'Long'
        if carry != 'Gear':
            m = carried_pose(box, on_back, chest if on_back else thigh, False)
            judge(w.name, "carried on another player's " + ('back' if on_back else 'thigh'), box, m, chest if on_back else thigh)
    for p in problems:
        print(p)
    print(f'{len(problems)} placement problems over {len(mine)} weapons')
    return len(problems)


if __name__ == '__main__':
    here = os.path.dirname(os.path.abspath(__file__))
    repo_root = os.path.abspath(os.path.join(here, '..', '..', '..'))
    if '--check-all' in sys.argv:
        at = [a for a in sys.argv if re.fullmatch(r'\d+/\d+', a)]  # ("2/4": the second quarter)
        k, n = map(int, at[0].split('/')) if at else (1, 1)
        sys.exit(1 if check_all(repo_root, k - 1, n) else 0)
    if '--check' in sys.argv:
        sys.exit(1 if check(repo_root) else 0)
    from PyQt6.QtWidgets import QApplication
    app = QApplication(sys.argv)
    w = open_window(repo_root)
    sys.exit(app.exec())
