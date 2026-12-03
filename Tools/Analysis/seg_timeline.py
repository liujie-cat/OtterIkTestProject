"""Timeline of a segment: every n-th row of a few columns.
usage: seg_timeline.py <csv> <seg> <every> col1,col2,..."""
import csv, sys

path, seg, every, cols = sys.argv[1], sys.argv[2], int(sys.argv[3]), sys.argv[4].split(',')
rows = [r for r in csv.DictReader(open(path, newline='', encoding='utf-8')) if r['seg'] == seg]
t0 = float(rows[0]['t'])
def cell(x):
    try:
        return f"{float(x):8.3f}"
    except ValueError:
        return f"{x:>8s}"

print("    t " + " ".join(f"{c:>8s}" for c in cols))
for r in rows[::every]:
    print(f"{float(r['t']) - t0:5.2f} " + " ".join(cell(r[c]) for c in cols))
