import csv, sys, math, bisect

path = sys.argv[1]
t0 = float(sys.argv[2]) if len(sys.argv) > 2 else -1
t1 = float(sys.argv[3]) if len(sys.argv) > 3 else 1e9
lead = 0.25
rows = list(csv.DictReader(open(path)))
ts = [float(r['t']) for r in rows]

def vec(r, p):
    return [float(r[p + c]) for c in 'XYZ']

def ang(a, b):
    na = math.sqrt(sum(x * x for x in a)); nb = math.sqrt(sum(x * x for x in b))
    if na < 1e-6 or nb < 1e-6: return None
    c = sum(x * y for x, y in zip(a, b)) / (na * nb)
    return math.degrees(math.acos(max(-1, min(1, c))))

angs = []
for i, r in enumerate(rows):
    if ts[i] < t0 or ts[i] > t1: continue
    a = vec(r, 'ahead')
    j = bisect.bisect_left(ts, ts[i] + lead)
    if j >= len(rows): break
    n = vec(rows[j], 'now')
    g = ang(a, n)
    if g is None: continue
    angs.append(g)
    if t1 - t0 < 5 and i % 3 == 0:
        print(f"{ts[i]:8.3f} ahead {a[0]:6.2f} {a[1]:6.2f} {a[2]:6.2f} | then-now {n[0]:6.2f} {n[1]:6.2f} {n[2]:6.2f} | angle {g:5.1f}  seg {r['seg']}")
if angs:
    angs.sort()
    print(f"n {len(angs)}  median {angs[len(angs)//2]:.1f}  p90 {angs[int(len(angs)*0.9)]:.1f}  >90deg {sum(1 for g in angs if g > 90)/len(angs):.2f}")
