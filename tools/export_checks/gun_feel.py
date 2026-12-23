"""Offline: how every gun of src/Weapons/GunPhysicsTable.cs comes out in the hand: GunPhysics.cs's formulas, one line a gun, so an odd
one shows beside its fellows. Usage: gun_feel.py [--sort kick|sag|mass|omega|hand] [--grep text] [--json out.json]
The formulas are GunPhysics.cs's (Feel, Kick, Climb, ThumpHertz); a change there is made here too (gun_feel_test in OfflineTests is not:
this is a reading aid, not a check)."""
import json
import os
import re
import sys

sys.stdout.reconfigure(encoding='utf-8')
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
TABLE = os.path.join(ROOT, 'src', 'Weapons', 'GunPhysicsTable.cs')
DATA = os.path.join(ROOT, 'reports', 'sandbox', 'data', 'weapons')
clamp = lambda x, a, b: max(a, min(b, x))


def table():
    row = re.compile(r'\s*\{ ("(?:[^"\\]|\\.)*"), new GunSpec\(([^)]*)\) \}, // (.*)')
    for line in open(TABLE, encoding='utf-8'):
        m = row.match(line)
        if m:
            p = [x.strip() for x in m.group(2).split(',')]
            f = [float(x[:-1]) for x in p[:7]]
            yield dict(key=json.loads(m.group(1)), gun=f[0], magEmpty=f[1], magFull=f[2], push=f[3], length=f[4], bore=f[5], balance=f[6],
                       device=p[7].split('.')[1], sure=float(p[8][:-1]), round=p[9].strip('"'), real=m.group(3))


def kinds():
    out = {}
    if os.path.isdir(DATA):
        for d in os.listdir(DATA):
            q = os.path.join(DATA, d, 'rig.json')
            if os.path.isfile(q):
                r = json.load(open(q, encoding='utf-8'))
                out[r['key']] = (d, bool(r.get('isPistol')), bool(r.get('machineGun')), r.get('action'))
    return out


def feel(g, pistol):
    m = g['gun'] + g['magFull']
    out = dict(mass=m)
    if pistol:
        h = clamp((m - 1.6) / 0.6, 0, 1)
        out.update(hand=clamp(1.15 * (m / 1.15) ** 0.12, 1.05, 1.3), sag=0.0, trail=60 - 20 * h, omega=60 - 26 * h if h > 0 else 0.0, dip=0.06 * h)
    else:
        t = m * g['balance'] / (3.9 * 0.11)
        out.update(hand=clamp(1.9 * t ** 0.2, 1.25, 2.8), sag=clamp(5 * t ** 0.5, 1, 13), trail=clamp(14 * t ** -0.4, 6, 28),
                   omega=clamp(20 * (3.9 / m) ** 0.5, 8, 34), dip=clamp(0.35 * (m / 3.9) ** 0.5 * (g['balance'] / 0.11) ** 0.7, 0.06, 1))
    if g['push'] <= 0:
        out.update(kick=0.0, climb=1.0, hertz=90.0)  # (a launcher: by hand)
        return out
    push = g['push'] * {'Brake': 0.65, 'Suppressor': 0.92}.get(g['device'], 1)
    out['kick'] = clamp((1 if pistol else 0.9) * max(0.02, push / (3.05 if pistol else 6.3)) ** 0.8 * (max(0.3, m) / (1.15 if pistol else 3.9)) ** -0.4, 0.3, 6)
    high = (clamp(g['bore'], 0.01, 0.15) / (0.035 if pistol else 0.06)) ** 0.3
    turn = g['length'] ** 2 / 12 + g['balance'] ** 2
    usual = 0.217 ** 2 / 12 + 0.03 ** 2 if pistol else 0.85 ** 2 / 12 + 0.11 ** 2
    out['climb'] = clamp(high * (max(0.0005, turn) / usual) ** (-0.15 if pistol else -0.3), 0.7, 1.35) * {'Compensator': 0.8, 'Suppressor': 0.88}.get(g['device'], 1)
    out['hertz'] = clamp(180 * ((3.05 if pistol else 6.3) / g['push']) ** 0.3, 85, 240)
    return out


def main():
    k = kinds()
    rows = []
    for g in table():
        folder, pistol, mg, action = k.get(g['key'], ('', False, False, '?'))
        rows.append(dict(g, folder=folder, kind='pistol' if pistol else 'mg' if mg else 'long', action=action, **feel(g, pistol)))
    want = sys.argv[sys.argv.index('--grep') + 1].lower() if '--grep' in sys.argv else ''
    by = sys.argv[sys.argv.index('--sort') + 1] if '--sort' in sys.argv else 'kick'
    rows = sorted((r for r in rows if want in (r['key'] + r['real']).lower()), key=lambda r: -r[by])
    if '--json' in sys.argv:
        json.dump(rows, open(sys.argv[sys.argv.index('--json') + 1], 'w', encoding='utf-8'), ensure_ascii=False, indent=0)
        print(len(rows), 'guns')
        return
    for r in rows:
        print(f"{r['key'][:32]:32} {r['kind']:6} {r['mass']:5.2f}kg {r['push']:5.1f}Ns bal {r['balance'] * 100:4.1f} | kick {r['kick']:.2f} climb {r['climb']:.2f} one hand {r['hand']:.2f} "
              f"droop {r['sag']:4.1f} trail {r['trail']:4.1f} lag {r['omega']:4.1f} dip {r['dip']:.2f} {r['hertz']:3.0f}Hz {r['round']:9} {r['device'][:5]:5} {r['real'][:60]}")


if __name__ == '__main__':
    main()
