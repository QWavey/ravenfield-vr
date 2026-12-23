"""Offline -> mod: every gun's real weight, balance and cartridge as a table (src/Weapons/GunPhysicsTable.cs, generated here from
tools/export_checks/gun_specs.json). The figures were read gun by gun (one scout per gun and its variants, 2026-12-22: the real gun
named from the model, its shape and its reload); they are checked here before they are used: the cartridge by a table of its own
(a scout's powder in grains for grams would triple the kick), weights by what a gun of that kind can weigh, a magazine by the
rounds it would have to hold. What fails is put right from the kind's usual and listed.
Usage: gun_physics_table.py [--import <journal.jsonl> ...]   import: take the scouts' results into gun_specs.json first."""
import json
import os
import re
import statistics
import sys

sys.stdout.reconfigure(encoding='utf-8')
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
DATA = os.path.join(ROOT, 'reports', 'sandbox', 'data', 'weapons')
SPECS = os.path.join(ROOT, 'tools', 'export_checks', 'gun_specs.json')
OUT = os.path.join(ROOT, 'src', 'Weapons', 'GunPhysicsTable.cs')

# name pattern -> bullet g, powder g, usual muzzle speed m/s, whole round g, gas factor (the gas leaves this many times as fast as
# the bullet: about 1.75 for a rifle, 1.5 a pistol, 1.25 a shotgun). First match wins.
CARTRIDGES = [
    (r'10[ -]?(gauge|ga)\b', (46, 3.2, 390, 75, 1.25)),
    (r'12[ -]?(gauge|ga)\b|12/7|12x70', (32, 2.4, 400, 48, 1.25)),
    (r'20[ -]?(gauge|ga)\b', (25, 1.6, 380, 36, 1.25)),
    (r'\.410', (14, 1.0, 370, 22, 1.25)),
    (r'23x75|23 ?mm', (70, 5, 295, 110, 1.25)),
    (r'\.50 ?BMG|12\.7x99', (42, 15, 890, 117, 1.75)),
    (r'12\.7x108', (48, 16, 840, 134, 1.75)),
    (r'12\.7x55', (33, 2.2, 300, 65, 1.5)),
    (r'14\.5x114', (64, 30, 1000, 200, 1.75)),
    (r'\.408', (27, 8.4, 900, 68, 1.75)),
    (r'\.338|8\.6x70', (16.2, 6.0, 900, 44, 1.75)),
    (r'\.300 ?win', (11.7, 4.7, 900, 32, 1.75)),
    (r'\.300 ?(blk|blackout|aac)|7\.62x35', (8.1, 1.2, 675, 13.5, 1.75)),
    (r'9x39', (16.2, 0.6, 295, 23, 1.5)),
    (r'6\.5x?.{0,4}(creedmoor|cm\b)|6\.5x48', (9.1, 2.7, 820, 23, 1.75)),
    (r'6\.5.{0,6}grendel|6\.5x39', (8, 1.9, 780, 17.5, 1.75)),
    (r'6\.8.{0,3}(x51|fury|mm|spc)|\.277', (8.7, 2.6, 880, 23, 1.75)),
    (r'5\.45', (3.4, 1.45, 900, 10.6, 1.75)),
    (r'5\.56|\.223', (4.0, 1.7, 920, 12, 1.75)),
    (r'5\.8x42', (4.3, 1.75, 915, 12.8, 1.75)),
    (r'5\.8x21', (3, 0.3, 480, 8, 1.5)),
    (r'5\.7x28', (2.0, 0.4, 700, 6, 1.5)),
    (r'4\.6x30', (2.0, 0.45, 700, 6.5, 1.5)),
    (r'4\.73|caseless', (3.4, 1.4, 930, 5.2, 1.75)),
    (r'7\.62x39', (8.0, 1.6, 715, 16.3, 1.75)),
    (r'7\.62x54|7\.62mm ?r', (9.6, 3.1, 830, 22.5, 1.75)),
    (r'7\.62x51|\.308|7\.62 ?nato', (9.5, 3.0, 830, 24.5, 1.75)),
    (r'\.30-06|7\.62x63', (9.8, 3.2, 850, 26, 1.75)),
    (r'\.30 ?carbine|7\.62x33', (7.1, 0.95, 600, 12.6, 1.6)),
    (r'7\.62x25', (5.5, 0.5, 450, 10.7, 1.5)),
    (r'7\.92x57|8x57|8 ?mm mauser', (11.6, 3.05, 760, 26.5, 1.75)),
    (r'7\.92x33|8 ?mm kurz', (8.1, 1.6, 685, 17, 1.75)),
    (r'\.303', (11.3, 2.6, 744, 25, 1.75)),
    (r'6\.5x5[05]|6\.5.*(arisaka|swedish|carcano)', (9, 2.2, 760, 21, 1.75)),
    (r'7\.7x58', (11.3, 2.9, 730, 26, 1.75)),
    (r'7\.5x5[45]', (9.1, 2.9, 820, 24, 1.75)),
    (r'\.45-70', (26, 3.5, 500, 40, 1.6)),
    (r'\.44-40|\.45 ?(long )?colt|\.45 ?lc', (16.2, 0.55, 270, 24, 1.5)),
    (r'\.50 ?a\.?e|\.50 ?action', (19.4, 2.0, 450, 31, 1.5)),
    (r'\.500', (22.7, 2.6, 550, 38, 1.5)),
    (r'\.460', (13, 2.9, 630, 32, 1.5)),
    (r'\.454', (16.8, 2.1, 530, 30, 1.5)),
    (r'\.44 ?(rem|mag)|\.44\b', (15.6, 1.5, 420, 24, 1.5)),
    (r'\.41', (13.6, 1.3, 400, 22, 1.5)),
    (r'\.357 ?sig', (8.1, 0.6, 410, 13, 1.5)),
    (r'\.357', (10.2, 0.95, 400, 16, 1.5)),
    (r'\.38\b', (10.2, 0.32, 270, 15, 1.5)),
    (r'10 ?mm|10x25', (11.7, 0.6, 380, 18, 1.5)),
    (r'\.40', (11.7, 0.42, 300, 16, 1.5)),
    (r'\.45', (14.9, 0.36, 255, 21, 1.5)),
    (r'9x18', (6.1, 0.25, 315, 10, 1.5)),
    (r'\.380|9x17|9 ?mm kurz', (6.2, 0.22, 290, 9.5, 1.5)),
    (r'\.32|7\.65x17', (4.6, 0.16, 300, 7.7, 1.5)),
    (r'\.25 ?acp|6\.35', (3.2, 0.1, 230, 5.3, 1.5)),
    (r'\.22', (2.6, 0.08, 330, 3.4, 1.5)),
    (r'9x19|9 ?mm|parabellum|luger', (8.0, 0.32, 360, 12, 1.5)),
    (r'black powder|musket|minie', (31, 5, 350, 40, 1.5)),
]
# name pattern -> its name in src/Weapons/Cartridges.cs (the case it throws). First match wins; none: the class's usual case.
ROUNDS = [
    (r'gauge|\bga\b|rocket|missile|grenade|40x4|black powder|\.410', ''),
    (r'\.50 ?BMG|12\.7x99', '.50 BMG'), (r'12\.7x108', '12.7x108'), (r'\.338|8\.6x70', '.338 Lapua'), (r'\.300 ?win', '.300 Win Mag'),
    (r'\.300 ?(blk|blackout|aac)|7\.62x35', '.300 BLK'), (r'9x39', '9x39'), (r'6\.5', '6.5x49'), (r'6\.8|\.277', '6.8x51'), (r'5\.45', '5.45x39'),
    (r'5\.56|\.223', '5.56x45'), (r'5\.8x42', '5.8x42'), (r'5\.7x28', '5.7x28'), (r'4\.6x30', '4.6x30'), (r'7\.62x39', '7.62x39'),
    (r'7\.62x54|7\.62mm ?r', '7.62x54R'), (r'7\.62x51|\.308|7\.62 ?nato', '7.62x51'), (r'\.30-06|7\.62x63', '.30-06'), (r'7\.62x25', '7.62x25'),
    (r'7\.92x57|8x57|8 ?mm mauser|7\.7x58|\.303', '7.92x57'), (r'\.45 ?(long )?colt|\.45 ?lc|\.44-40', '.45 Colt'), (r'\.50 ?a', '.50 AE'),
    (r'\.500|\.460|\.454', '.500 Magnum'), (r'\.44', '.44 Magnum'), (r'\.357 ?sig|\.40', '.40 S&W'), (r'\.357', '.357 Magnum'), (r'\.38\b', '.38 Special'),
    (r'10 ?mm|10x25', '10mm'), (r'\.45', '.45 ACP'), (r'9x18', '9x18'), (r'\.380|9x17|9 ?mm kurz', '.380 ACP'), (r'\.32|7\.65x17', '.32 ACP'),
    (r'\.22', '.22 LR'), (r'9x19|9 ?mm|parabellum|luger', '9x19'),
]
# kind -> usual gun kg, lightest, heaviest, magazine empty kg, rounds, balance m, and the most the balance can be
KINDS = {
    'pistol': (0.95, 0.35, 2.4, 0.08, 14, 0.03, 0.12),
    'smg': (2.4, 1.2, 4.6, 0.15, 30, 0.05, 0.16),
    'rifle': (3.4, 2.2, 7.5, 0.13, 30, 0.11, 0.22),
    'sniper': (5.5, 3.0, 15.5, 0.25, 8, 0.16, 0.32),
    'shotgun': (3.4, 1.8, 5.6, 0.0, 0, 0.17, 0.28),
    'mg': (8.0, 2.6, 22.0, 0.5, 100, 0.17, 0.32),
}
# Figures put right by hand after a look at the gun: folder -> {field: value}.
MANUAL = {
    'AUTOMATICO_AKIMBO_Beretta_Akimbo': {'weightEmptyKg': 0.96},  # (the scout weighed both pistols)
    'P220_G_AKIMBO_P220_G_AKIMBO': {'weightEmptyKg': 0.8},
    'P220_T_S_AKIMBO_P220_T_S_AKIMBO': {'weightEmptyKg': 0.8, 'attachmentsKg': 0.35},
    'SUPERNOVA_L85__SA80': {'balanceForwardM': 0.0},  # (a bullpup with a heavy butt: scouted at 10 cm before the hand)
    'RECON_LRR_RFB': {'balanceForwardM': 0.03},
    'AF2011A1_AF2011A1': {'weightEmptyKg': 1.85, 'magEmptyKg': 0.18, 'magLoadedKg': 0.52, 'barrels': 2},  # (two 1911s in one: both barrels at one pull)
    'INGRESS_700_Walther_ppk': {'modelLengthM': 0.155},  # (its model is drawn two thirds too big; the pistol is not)
    'FA1911_20R_FA1911_20R': {'magLoadedKg': 0.4},
    'mw-vector_rds_No_script__vector_rds_originalshaking': {'overallLengthM': 0.78, 'modelLengthM': 0.78},
    'Panzerfaust_3_Panzerfaust_3_ANI': {'weightEmptyKg': 12.9},  # (2.3 kg is the grip and sight without the round)
    'HK416-D_HK416-D': {'balanceForwardM': 0.19},  # (the grenade launcher hangs 36 cm before the hand)
    'HK416-D_S_HK416-D_S': {'balanceForwardM': 0.2},
}
# One real gun in several models, weighed by several scouts: the same bare gun in each. (folder pattern, {field: value})
FAMILIES = [
    (r'^(CZ_Bren_2_BR)', {'cartridge': '7.62x51 NATO', 'weightEmptyKg': 3.78, 'bulletGrams': 9.5, 'muzzleVelocity': 800, 'chargeGrams': 2.9, 'magEmptyKg': 0.15, 'magLoadedKg': 0.76}),
    (r'BRN180_(SS|S_A)(_|$)(?!.*_L)', {'weightEmptyKg': 2.8}),  # (10.5 in; some had weighed the upper half alone, which is what the maker sells)
    (r'^BRN180_L_S_', {'weightEmptyKg': 3.1}),
    (r'MP9_', {'weightEmptyKg': 1.4, 'magEmptyKg': 0.1, 'magLoadedKg': 0.46}),
    (r'^ARS_Glock_19', {'weightEmptyKg': 0.61, 'magEmptyKg': 0.07, 'magLoadedKg': 0.25}),
    # (Loaded magazines by the rounds they hold: rig.json's "magazine": "0/21" is a path in the model, not a count, and several scouts
    # had weighed 21 rounds, or the bullets without their cases.)
    (r'^f2000_|^Suzuya_s_Custom_AR-15|^m733_pro', {'magEmptyKg': 0.12, 'magLoadedKg': 0.48}),
    (r'^mwii-m4holo', {'magEmptyKg': 0.15, 'magLoadedKg': 0.51}),
    (r'^ak74m_Zenit', {'magEmptyKg': 0.2, 'magLoadedKg': 0.52}),
    (r'^NVO-228E', {'magEmptyKg': 0.2, 'magLoadedKg': 0.68}),
    (r'^asval(okp7|pkas|pso)', {'magEmptyKg': 0.12, 'magLoadedKg': 0.58}),
    (r'1911|PX9105', {'magEmptyKg': 0.07, 'magLoadedKg': 0.24}),
    (r'^(comm_)?92g|^AUTOMATICO_', {'magEmptyKg': 0.1, 'magLoadedKg': 0.28}),
    (r'^mwii-g17', {'magEmptyKg': 0.078, 'magLoadedKg': 0.28}),
    (r'^GLOCK_43X', {'magEmptyKg': 0.065, 'magLoadedKg': 0.185}),
    (r'^GLOCK_43X-S__FA_', {'magEmptyKg': 0.085, 'magLoadedKg': 0.265}),
]


def put_right(folder, spec):
    s = dict(spec)
    for pattern, values in FAMILIES:
        if re.search(pattern, folder):
            s.update(values)
    s.update(MANUAL.get(folder, {}))
    return s


def kind_of(rig, spec, cart):
    if rig.get('isPistol'):
        return 'pistol'
    if rig.get('machineGun'):
        return 'mg'
    if cart and cart[4] == 1.25:
        return 'shotgun'
    if rig.get('cyclesByHand') or cart and cart[0] > 14 and cart[2] > 700:
        return 'sniper'
    if cart and cart[4] == 1.5:
        return 'smg'
    return 'rifle'


def cartridge(name):
    n = name.replace('×', 'x').replace(' x ', 'x').replace(',', '.')
    for pattern, data in CARTRIDGES:
        if re.search(pattern, n, re.I):
            return data
    return None


def round_name(name):
    n = name.replace('×', 'x').replace(' x ', 'x').replace(',', '.')
    return next((known for pattern, known in ROUNDS if re.search(pattern, n, re.I)), '')


def import_journals(paths):
    specs = json.load(open(SPECS, encoding='utf-8')) if os.path.exists(SPECS) else {}
    taken = 0
    for path in paths:
        for line in open(path, encoding='utf-8'):
            j = json.loads(line)
            if j.get('type') != 'result' or not j.get('result'):
                continue
            for s in j['result'].get('specs', []):
                folder = s.pop('folder')
                if not os.path.isfile(os.path.join(DATA, folder, 'rig.json')):
                    print('no such export folder:', folder)
                    continue
                specs[folder] = s
                taken += 1
    json.dump(specs, open(SPECS, 'w', encoding='utf-8', newline='\n'), ensure_ascii=False, indent=1, sort_keys=True)
    print(f'{taken} taken in, {len(specs)} guns in gun_specs.json')


def main():
    if sys.argv[1:2] == ['--import']:
        import_journals(sys.argv[2:])
    specs = json.load(open(SPECS, encoding='utf-8'))
    rows, skipped, fixed = {}, [], []
    for folder in sorted(specs):
        s = put_right(folder, specs[folder])
        rig = json.load(open(os.path.join(DATA, folder, 'rig.json'), encoding='utf-8'))
        action = rig.get('action')
        if action in ('Melee', 'Throwable', 'NoAmmo'):
            skipped.append((folder, action))
            continue
        cart = cartridge(s['cartridge'])
        launcher = cart is None or s.get('recoilless') or re.search(r'rocket|missile|grenade|40x4|mortar', s['cartridge'], re.I) and action == 'SingleShot'
        if launcher:
            # (Its kick is tuned by hand, not by its figures; its weight still counts, for one lying about.)
            if s['weightEmptyKg'] > 0.5 and action == 'SingleShot':
                w = min(max(s['weightEmptyKg'] + s['attachmentsKg'], 1.0), 25)
                rows[rig['key']] = (w, 0, max(0, min(s.get('magLoadedKg') or 0, 12)), 0, s['overallLengthM'] or 1, min(s['boreAboveHandM'] or 0.08, 0.15), 0.1, 'None', s['confidence'], folder, s['realGun'], s['cartridge'])
            else:
                skipped.append((folder, s['cartridge'][:50]))
            continue
        kind = kind_of(rig, s, cart)
        usual, low, high, mag_empty_usual, rounds_usual, balance_usual, balance_most = KINDS[kind]
        notes = []

        def right(name, value, ok, instead):
            if ok:
                return value
            notes.append(f'{name} {value} -> {instead:.3g}')
            return instead

        bullet, powder, speed, whole, gas = cart
        v = s['muzzleVelocity'] or 0
        v = right('speed', v, 0.6 * speed <= v <= 1.3 * speed, speed)
        b = s['bulletGrams'] or 0
        b = right('bullet', b, 0.6 * bullet <= b <= 1.6 * bullet, bullet)
        c = s['chargeGrams'] or 0
        c = c if 0.6 * powder <= c <= 1.5 * powder else powder  # (guessed by most: the cartridge's own, not listed)
        impulse = (b * v + c * gas * v) / 1000 * s.get('barrels', 1)
        gun = right('gun', s['weightEmptyKg'], low <= s['weightEmptyKg'] <= high, usual)
        attached = right('attachments', s['attachmentsKg'], 0 <= s['attachmentsKg'] <= max(2.2, 0.6 * gun), 0.4)
        empty, full = s['magEmptyKg'] or 0, s['magLoadedKg'] or 0
        if rig.get('magazine') or full > 0:
            rounds = (full - empty) * 1000 / whole
            if action in ('SelfLoading', 'Manual') and rig.get('magazine') and not (2.5 <= rounds <= 260 and 0.02 <= empty <= 3):
                notes.append(f'magazine {empty}/{full} ({rounds:.0f} rounds) -> usual')
                empty, full = mag_empty_usual, mag_empty_usual + rounds_usual * whole / 1000
            if kind == 'pistol' and full > 1.0 or kind != 'mg' and full > 3.2:
                notes.append(f'magazine {empty}/{full} too heavy -> usual')
                empty, full = mag_empty_usual, mag_empty_usual + rounds_usual * whole / 1000
        length = s['overallLengthM'] or s['modelLengthM'] or 0.8
        model = s['modelLengthM'] or length
        if not 0.6 <= length / max(0.05, model) <= 1.7:
            notes.append(f'length {length} -> model {model:.2f}')
            length = model
        forward = s['balanceForwardM']
        if -0.15 <= forward < 0.015:
            forward = 0.015  # (a bullpup balances at or behind the hand: it hangs level, never muzzle up)
        if kind == 'pistol' and re.sub(r'[^a-z]', '', (s['muzzleDevice'] or '').lower()) == 'suppressor':
            forward = max(forward, 0.075)  # (0.2 kg about 30 cm before the hand: some scouts gave the bare pistol's)
        balance = right('balance', forward, 0.005 <= forward <= balance_most, balance_usual)
        bore = right('bore', s['boreAboveHandM'], 0.015 <= s['boreAboveHandM'] <= 0.14, 0.035 if kind == 'pistol' else 0.06)
        device = {'brake': 'Brake', 'muzzlebrake': 'Brake', 'compensator': 'Compensator', 'suppressor': 'Suppressor'}.get(
            re.sub(r'[^a-z]', '', (s['muzzleDevice'] or '').lower()), 'None')
        if device == 'Suppressor' and model > length and not re.search(r'as ?val|vss|vintorez|mp5 ?sd', folder + s['realGun'], re.I):  # (built in: in the maker's length)
            length = min(model, length + 0.25)  # (the maker's length is the bare gun's)
        if notes:
            fixed.append(f'{folder}: ' + '; '.join(notes))
        rows[rig['key']] = (gun + attached, empty, full, impulse, length, bore, balance, device, s['confidence'], folder, s['realGun'], s['cartridge'])
    # One real gun, several scouts: the bare gun's weight as the middle of theirs would need their attachments apart; what is far
    # off its fellows (the same first word of the real name and the same cartridge) is listed for a look.
    families = {}
    for key, r in rows.items():
        families.setdefault((re.split(r'[ (,]', r[10])[0].lower(), re.search(r'[A-Za-z]*-?\d+\w*', r[10]).group(0).lower() if re.search(r'\d', r[10]) else '', round(r[3], 0)), []).append(key)
    odd = []
    for fam, keys in families.items():
        if len(keys) > 2:
            mid = statistics.median(rows[k][0] for k in keys)
            odd += [f'{rows[k][9]}: {rows[k][0]:.2f} kg, its {len(keys)} fellows {mid:.2f} ({fam[0]} {fam[1]})' for k in keys if not 0.7 <= rows[k][0] / mid <= 1.45]
    with open(OUT, 'w', encoding='utf-8', newline='\n') as f:
        f.write('// Generated by tools/export_checks/gun_physics_table.py from gun_specs.json: do not edit by hand.\n'
                'using System.Collections.Generic;\n\nnamespace RavenfieldVR.Weapons\n{\n    internal static partial class GunPhysics\n    {\n'
                '        /// <summary>Analysis key -> the real gun\'s figures: kg with attachments, magazine empty and full, N*s a shot, length, bore over the hand, balance before it (m).</summary>\n'
                '        private static readonly Dictionary<string, GunSpec> Specs = new Dictionary<string, GunSpec>\n        {\n')
        for key in sorted(rows):
            g, e, m, j, l, h, bal, dev, sure, folder, real, cart = rows[key]
            text = json.dumps(key, ensure_ascii=False)
            comment = f'{real}, {cart}'.replace('\n', ' ').replace('\r', ' ')
            f.write(f'            {{ {text}, new GunSpec({g:.2f}f, {e:.3f}f, {m:.3f}f, {j:.2f}f, {l:.3f}f, {h:.3f}f, {bal:.3f}f, MuzzleDevice.{dev}, {sure:.2f}f, {json.dumps(round_name(cart))}) }}, // {comment[:150]}\n')
        f.write('        };\n    }\n}\n')
    print(f'{len(rows)} guns written, {len(skipped)} left out, {len(fixed)} put right, {len(odd)} off their fellows')
    for t in fixed:
        print('  put right', t)
    for t in odd:
        print('  odd', t)
    for t in skipped:
        print('  left out', *t)


if __name__ == '__main__':
    main()
