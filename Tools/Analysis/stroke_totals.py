import subprocess, sys, re
for label in ('flips', 'flipspam', 'dive'):
    for d in ('fanold', 'fan1'):
        out = subprocess.run([sys.executable, 'paw_strokes.py', sys.argv[1] + '\\' + d + '\\' + label + '.csv'], capture_output=True, text=True).stdout
        sw, rc, neg, n, palms = 0.0, 0.0, 0, 0, []
        for line in out.splitlines():
            m = re.search(r'reach\+recovery\s+([-+\d.]+)\s+sweep\s+([-+\d.]+)\s+palm\s+(\S+)', line)
            if not m:
                continue
            r, s, p = float(m.group(1)), float(m.group(2)), m.group(3)
            rc += r
            if s == 0.0:
                continue
            n += 1; sw += s; neg += s < 0
            if p != '-':
                palms.append(float(p))
        pm = f'{sum(palms) / len(palms):+.2f} (worst {min(palms):+.2f})' if palms else '-'
        print(f'{label:9} {d:7} sweeps {n:3}  sweep fan {sw:+7.0f}  against-turn sweeps {neg}  reach+recovery {rc:+7.0f}  net {sw + rc:+7.0f}  palm in sweep {pm}')
