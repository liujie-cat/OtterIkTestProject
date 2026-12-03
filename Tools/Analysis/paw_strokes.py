"""Per forepaw stroke round a roll's coil (curveSide / curvePhase / curveTurn columns), the stroking paw's fan round its
shoulder against the turn (its _fan column, cm^2/s) summed over the reach and recovery (phase >= power fraction) and over
the sweep, with the stroke's arc turn (deg), the fan reckoned for it, and the palm's mean meeting of its stroke through
the sweep: paw_strokes.py file.csv [t0 t1] [power_fraction]."""
import csv
import sys

rows = list(csv.DictReader(open(sys.argv[1])))
t0 = float(sys.argv[2]) if len(sys.argv) > 2 else -1e9
t1 = float(sys.argv[3]) if len(sys.argv) > 3 else 1e9
pf = float(sys.argv[4]) if len(sys.argv) > 4 else 0.55

strokes, cur, last = [], None, None
for i, x in enumerate(rows):
    t = float(x['t'])
    if not t0 <= t <= t1:
        continue
    side, phase = int(float(x['curveSide'])), float(x['curvePhase'])
    dt = float(rows[i + 1]['t']) - t if i + 1 < len(rows) else 0.0
    new = side != 0 and (cur is None or side != cur['side'] or (last is not None and phase < last - 0.5))
    if side == 0:
        cur = None
    elif new:
        cur = {'t': t, 'side': side, 'turn': x['curveTurn'], 'fan0': x['curveFan'], 'roll': x['chestRoll'],
               'reach': 0.0, 'sweep': 0.0, 'other': 0.0, 'palm': []}
        strokes.append(cur)
    if cur is not None:
        paw, other = ('FL', 'FR') if side < 0 else ('FR', 'FL')
        cur['sweep' if phase < pf else 'reach'] += float(x[paw + '_fan']) * dt
        cur['other'] += float(x[other + '_fan']) * dt
        if phase < pf and x[paw + '_palm'] != '' and float(x[paw + '_sq']) > 0.5:
            cur['palm'].append(float(x[paw + '_palm']))
    last = phase if side != 0 else None

for s in strokes:
    pm = f"{sum(s['palm']) / len(s['palm']):+.2f}" if s['palm'] else '  -  '
    print(f"  {s['t']:6.2f}s {'FL' if s['side'] < 0 else 'FR'} turn {s['turn']:>4} reckoned {s['fan0']:>6} roll {float(s['roll']):6.0f} | "
          f"reach+recovery {s['reach']:+7.1f}  sweep {s['sweep']:+7.1f}  palm {pm} | other paw {s['other']:+6.1f}")
