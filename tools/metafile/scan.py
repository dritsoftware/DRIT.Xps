import os, hashlib, sys, collections
sys.path.insert(0, os.path.dirname(__file__))
import metafile_records as m
root = sys.argv[1]
seen = {}
bad = 0
for d, _, fs in os.walk(root):
    for f in fs:
        if f.lower().endswith(('.emf', '.wmf')):
            p = os.path.join(d, f)
            b = open(p, 'rb').read()
            h = hashlib.sha256(b).hexdigest()
            if h in seen: continue
            s = m.summary(b)
            if s is None: bad += 1; continue
            seen[h] = (p, s)
print(len(seen), 'unique', bad, 'unparsed')
c = collections.Counter(v[1]['kind'] for v in seen.values()); print(c)
sig = collections.Counter(); 
for p, s in seen.values():
    sig[(s['kind'], tuple(sorted(set(s['records']))))] += 1
print(len(sig), 'record-set signatures')
