"""Offline: every gun's shot and ten-round burst run through the recoil springs of src/Weapons/HeldWeapon.cs (OnShot, StepRecoil) in each hold:
how far the muzzle climbs and the gun is pushed back, how soon it is back, where a burst ends. Finds the gun that kicks unlike its fellows, one
pinned at a limit, and one that never settles between its shots. The figures: gun_feel.py; the rate of fire: gun_specs.json.
Usage: recoil_sim.py [--hold one|two|shoulder] [--sort climb|push|settle|burst] [--grep text] [--odd]"""
import json
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gun_feel  # noqa: E402

SPECS = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'gun_specs.json')
PUSH_MAX, CLIMB_MAX, BURST_PER_KICK, BURST_MAX = 0.06, 25.0, 0.7, 9.0
STIFFEN = float(sys.argv[sys.argv.index('--stiffen') + 1]) if '--stiffen' in sys.argv else 3.0  # RecoilSpring.Stiffen (0: the plain spring before 1.20.19)
clamp = gun_feel.clamp


def returns(mass, pistol):
    return clamp(((1.15 if pistol else 3.9) / max(0.3, mass)) ** 0.35, 0.7, 1.3)


def hold(r, how):
    """The share of the kick this hold leaves and the spring's stiffness."""
    pistol = r['kind'] == 'pistol'
    if how == 'one':
        return r['hand'] * (1.0 if pistol else 0.6), 150.0 if pistol else 90.0
    if how == 'two':
        return 0.6 * (1.0 if pistol else 1.0), 210.0 * (1.0 if pistol else 1.0)
    return 0.6 * 0.75, 260.0


def spring(x, v, k, dt, limit):
    n = max(1, math.ceil(dt / 0.008))
    h = dt / n
    for _ in range(n):
        s = k * (1 + STIFFEN * (x / limit) ** 2)
        v += (-s * x - 2 * math.sqrt(s) * v) * h
        x += v * h
    return x, v


def run(r, how, shots, gap, fps=90):
    share, k = hold(r, how)
    back = returns(r['mass'], r['kind'] == 'pistol')
    k *= back
    share *= math.sqrt(back)
    climb = r['climb'] * {'pistol': 1.8, 'mg': 0.9}.get(r['kind'], 0.85 if r['bolt'] else 1.0)
    kick, dt = r['kick'], 1.0 / fps
    x = v = p = pv = burst = 0.0
    top = push = ends = settled = 0.0
    t, next_shot, left = 0.0, 0.0, shots
    lows, low, high, swings = [], 1e9, 0.0, []
    while t < shots * gap + 1.5:
        if left and t >= next_shot - 1e-9:
            if left < shots:
                lows.append(low)
                swings.append(high - low)
            low, high = 1e9, 0.0
            v += 180 * kick * climb * share
            pv += 0.9 * kick * max(0.3, 2 - climb) * share
            room = clamp(1 - burst / BURST_MAX, 0, 1)
            burst = min(burst + BURST_PER_KICK * kick * climb * share * room, BURST_MAX)
            left -= 1
            next_shot += gap
        x, v = spring(x, v, k, dt, CLIMB_MAX)
        p, pv = spring(p, pv, k * 1.25, dt, PUSH_MAX)
        burst *= math.exp(-k / 60 * dt)
        if p > PUSH_MAX:
            p, pv = PUSH_MAX, min(pv, 0)
        if x > CLIMB_MAX:
            x, v = CLIMB_MAX, min(v, 0)
        total = min(x + burst, CLIMB_MAX)
        low, high = min(low, total), max(high, total)
        if total > top:
            top = total
        push = max(push, p)
        if total > 0.1 * top:
            settled = t
        if not left and not ends:
            ends = total
        t += dt
    return top, push * 100, settled - (shots - 1) * gap, sum(lows[-3:]) / max(1, len(lows[-3:])), sum(swings[-3:]) / max(1, len(swings[-3:]))


def rows():
    specs = json.load(open(SPECS, encoding='utf-8'))
    kinds = gun_feel.kinds()
    for g in gun_feel.table():
        folder, pistol, mg, action = kinds.get(g['key'], ('', False, False, '?'))
        if g['push'] <= 0:
            continue
        r = dict(g, folder=folder, kind='pistol' if pistol else 'mg' if mg else 'long', action=action, **gun_feel.feel(g, pistol))
        r['bolt'] = action in ('Manual', 'Lever') and r['kind'] == 'long'
        rpm = specs.get(folder, {}).get('cyclicRpm') or 0
        r['rpm'] = rpm if 300 <= rpm <= 1600 and action == 'SelfLoading' else 0
        yield r


def main():
    how = sys.argv[sys.argv.index('--hold') + 1] if '--hold' in sys.argv else 'two'
    by = sys.argv[sys.argv.index('--sort') + 1] if '--sort' in sys.argv else 'climb'
    want = sys.argv[sys.argv.index('--grep') + 1].lower() if '--grep' in sys.argv else ''
    out = []
    for r in rows():
        if want not in (r['key'] + r['real']).lower():
            continue
        climb, push, settle, _, _ = run(r, how, 1, 1.0)
        gap = 60.0 / r['rpm'] if r['rpm'] else 0.25
        burst, bpush, _, floor, swing = run(r, how, 10 if not r['bolt'] else 1, gap)
        out.append(dict(r, climb1=climb, push1=push, settle=settle, burst=burst, bpush=bpush, floor=floor, swing=swing))
    out.sort(key=lambda r: -r[{'climb': 'climb1', 'push': 'push1'}.get(by, by)])
    for r in out:
        print(f"{r['key'][:30]:30} {r['kind']:6} {r['mass']:5.2f}kg {r['round']:9} kick {r['kick']:.2f} | shot {r['climb1']:5.1f} deg {r['push1']:4.1f} cm back in {r['settle'] * 1000:4.0f} ms | "
              f"ten at {r['rpm'] or 240:4} rpm: {r['burst']:5.1f} deg {r['bpush']:4.1f} cm, each shot moves it {r['swing']:4.1f} deg | {r['device'][:5]}")


if __name__ == '__main__':
    main()
