"""Hind ankle path from the hip joint in hip-bone axes (cm): forward (+ toward head), out (+ away from midline),
ventral (+ belly side). Per segment: 5..95% range of each axis, and the path over one kick binned by phase.
usage: foot_path.py <csv> <seg> [limb=HL] [bins=8]"""
import csv, sys

path, seg = sys.argv[1], int(sys.argv[2])
limb = sys.argv[3] if len(sys.argv) > 3 else 'HL'
nb = int(sys.argv[4]) if len(sys.argv) > 4 else 8
rows = []
with open(path, newline='', encoding='utf-8') as f:
    for r in csv.DictReader(f):
        if int(r['seg']) == seg:
            rows.append(r)
rows = rows[len(rows) // 3:]  # skip the start-up
def q(xs, p):
    xs = sorted(xs); return xs[min(len(xs) - 1, int(p * len(xs)))]
for c, name in (('pf', 'fwd'), ('po', 'out'), ('pv', 'ventral'), ('reach', 'reach')):
    xs = [float(r[f'{limb}_{c}']) for r in rows]
    print(f"{limb} {name:8s} p5 {q(xs, .05):7.2f} p50 {q(xs, .5):7.2f} p95 {q(xs, .95):7.2f}  range {q(xs, .95) - q(xs, .05):6.2f}")
bins = [[] for _ in range(nb)]
for r in rows:
    ph = float(r[f'{limb}_ph'])
    bins[min(nb - 1, int(ph * nb))].append(r)
print(f"phase  fwd    out    ventral  push  turn  width  webfwd(m/s)  thrust(N)  face  nfwd")
for i, b in enumerate(bins):
    if not b: continue
    m = lambda c: sum(float(r[c]) for r in b) / len(b)
    print(f"{i / nb:4.2f} {m(limb + '_pf'):6.2f} {m(limb + '_po'):6.2f} {m(limb + '_pv'):6.2f}   {m(limb + '_push'):4.2f} {m(limb + '_turn'):5.0f} {m(limb + '_width'):5.2f}  {m(limb + '_wfwd'):6.3f}     {m(limb + '_wpush'):6.3f}  {m(limb + '_face'):5.2f} {m(limb + '_nfwd'):5.2f}")
