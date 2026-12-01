"""What BoltPiece's pump box cuts out of an exported gun as its forend (a pump with no part of its own).

Run: python -I tools/export_checks/pump_box.py "ARS_M500__Bot_Friendly__M500_BotFriendly" [out.png]
Mirrors BoltPiece.PumpBox: centred on the support point (the twin rule's when the export is older: 30% of the length behind the muzzle,
3 cm under the bore), 22 cm along the bore, 8 cm across, from 4 cm under it to 1.2 cm under the bore line; a triangle is cut only with all
three corners inside. Prints the count and, with an output path, draws the side view (cut in red).
"""
import json
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.path.insert(0, os.path.join(ROOT, 'tools', 'sandbox', 'app'))
import glb  # noqa: E402


def main(name, out=None):
    d = os.path.join(ROOT, 'reports', 'sandbox', 'data', 'weapons', name)
    j = json.load(open(os.path.join(d, 'rig.json'), encoding='utf-8'))
    aim = np.array(j['aim'], float)
    up = np.array(j['up'], float)
    up = up - aim * np.dot(up, aim)
    up /= np.linalg.norm(up)
    right = np.cross(up, aim)
    mz = np.array(j['muzzle'], float)
    nodes = glb.load(os.path.join(d, 'model.glb'))
    pts = np.concatenate([p.positions for n in nodes for p in n.primitives])
    along = (pts - mz) @ aim
    front, length = -along.max(), along.max() - along.min()
    sp = mz - aim * (front + 0.3 * length) - up * 0.03
    bore = (mz - sp) @ up
    top = bore - 0.012 if bore > 0.02 else 0.006
    keep, cut = [], []
    for n in nodes:
        for p in n.primitives:
            P = p.positions - sp
            ok = (np.abs(P @ aim) < 0.11) & (np.abs(P @ right) < 0.04) & ((P @ up) > -0.04) & ((P @ up) < top)
            tris = p.indices.reshape(-1, 3)
            m = ok[tris].all(axis=1)
            for k, t in enumerate(tris):
                (cut if m[k] else keep).append(np.stack([P[t] @ aim, P[t] @ up], axis=1))
    print(f'{name}: {len(cut)} of {len(cut) + len(keep)} triangles cut as the pump')
    if out:
        import matplotlib
        matplotlib.use('Agg')
        import matplotlib.pyplot as plt
        from matplotlib.collections import PolyCollection
        fig, ax = plt.subplots(figsize=(14, 4))
        ax.add_collection(PolyCollection(keep, facecolor='#999', edgecolor='#555', linewidths=0.2))
        ax.add_collection(PolyCollection(cut, facecolor='#e33', edgecolor='#900', linewidths=0.2, alpha=0.85))
        ax.autoscale()
        ax.set_aspect('equal')
        plt.savefig(out, dpi=110, bbox_inches='tight')


if __name__ == '__main__':
    main(sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else None)
