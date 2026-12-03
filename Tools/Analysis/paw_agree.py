"""Per maneuver in a locomotion CSV, per forepaw: how much of its push on the water turns the body the way the chest
turns (help, of torque in all; with the body's turn carrying the paw), the share of the fan its stroke sweeps round its
shoulder that goes round against the turn (fan, of |fan|; roll counted the more), how its palm meets its stroke while
meant square (palm, -1..1), and how far it paddled. Columns FL_help, FL_torque, FL_fan, FL_palm, FL_sq."""
import csv
import sys


def runs(rows):
    out, cur = [], []
    for x in rows:
        if x['maneuvering'] in ('1', 'True', 'true'):
            cur.append(x)
        elif cur:
            out.append(cur)
            cur = []
    if cur:
        out.append(cur)
    return out


def share(a, b):
    return a / b if b > 0 else 0.0


def palms(q, p):
    return [float(x[p + '_palm']) for x in q
            if x[p + '_palm'] != '' and float(x[p + '_sq']) > 0.5 and float(x[p + '_paddle']) > 0.5 and float(x[p + '_pawWet']) > 0.5]


for path in sys.argv[1:]:
    rows = list(csv.DictReader(open(path)))
    print('==', path)
    total = {p: [0.0, 0.0, 0.0, 0.0, []] for p in ('FL', 'FR')}
    for q in runs(rows):
        dt = [float(q[i + 1]['t']) - float(q[i]['t']) for i in range(len(q) - 1)] + [0.0]
        turned = sum(float(x['chestSpin']) * d for x, d in zip(q, dt))
        parts = []
        for p in ('FL', 'FR'):
            h = sum(float(x[p + '_help']) * d for x, d in zip(q, dt))
            a = sum(float(x[p + '_torque']) * d for x, d in zip(q, dt))
            st = sum(float(x[p + '_fan']) * d for x, d in zip(q, dt))
            sa = sum(abs(float(x[p + '_fan'])) * d for x, d in zip(q, dt))
            pv = palms(q, p)
            most = max(float(x[p + '_paddle']) for x in q)
            for j, v in enumerate((h, a, st, sa)):
                total[p][j] += v
            total[p][4] += pv
            pm = f'{sum(pv) / len(pv):+.2f}' if pv else '  -  '
            parts.append(f'{p} help {share(h, a):+.2f} fan {share(st, sa):+.2f} ({st:+6.1f}) palm {pm} paddle {most:.2f}')
        print(f'  seg {q[0]["seg"]:>3} {float(q[0]["t"]):6.2f}-{float(q[-1]["t"]):6.2f}s turned {turned:4.0f} deg | ' + ' | '.join(parts))
    for p in ('FL', 'FR'):
        h, a, st, sa, pv = total[p]
        pm = f'{sum(pv) / len(pv):+.2f} (low 10% {sorted(pv)[len(pv) // 10]:+.2f}, n {len(pv)})' if pv else '-'
        print(f'  total {p}: help {share(h, a):+.2f} ({h:.0f} of {a:.0f}), fan {share(st, sa):+.2f} ({st:+.0f} of {sa:.0f}), palm {pm}')
