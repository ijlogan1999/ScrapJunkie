"""Rebuild every model: python3 ArtSource/scripts/build_all.py
Each build runs in its own process (every build resets the Blender scene). Writes ArtSource/reports/summary.json."""
import os, sys, subprocess, json, glob
HERE = os.path.dirname(os.path.abspath(__file__))
SCRIPTS = ['build_volt.py', 'build_crusher.py', 'build_signal.py', 'build_hive.py', 'build_bulwark.py', 'build_glitch.py',
           'build_minions.py', 'build_attachments.py', 'build_scrapyard.py', 'build_arena.py']
fail = False
for s in SCRIPTS:
    r = subprocess.run([sys.executable, os.path.join(HERE, s)], capture_output=True, text=True)
    lines = [l for l in r.stdout.splitlines() if l.startswith('===') or '!!' in l]
    print('\n'.join(lines))
    if r.returncode != 0:
        fail = True
        print('FAILED', s, r.stderr[-2000:])
rep = {}
for f in sorted(glob.glob(os.path.join(HERE, '..', 'reports', '*.json'))):
    if os.path.basename(f) != 'summary.json':
        d = json.load(open(f))
        rep[d['name']] = d
json.dump(rep, open(os.path.join(HERE, '..', 'reports', 'summary.json'), 'w'), indent=1)
bad = [n for n, d in rep.items() if not d['ok']]
print('\n%d models, %d with errors %s' % (len(rep), len(bad), bad))
sys.exit(1 if (fail or bad) else 0)
