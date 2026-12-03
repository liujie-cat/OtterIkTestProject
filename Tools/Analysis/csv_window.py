"""Print chosen columns of a locomotion CSV between two times: csv_window.py file.csv t0 t1 col,col,..."""
import csv
import sys

rows = list(csv.DictReader(open(sys.argv[1])))
t0, t1 = float(sys.argv[2]), float(sys.argv[3])
cols = sys.argv[4].split(',')
print(' '.join(f'{c[:9]:>9}' for c in ['t'] + cols))
for x in rows:
    if t0 <= float(x['t']) <= t1:
        print(' '.join(f'{x[c][:9]:>9}' for c in ['t'] + cols))
