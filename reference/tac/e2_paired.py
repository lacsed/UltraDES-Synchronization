"""E2 reproduced with the same seed as scalability.py: paired comparison of the two goals on the instances where both words exist."""
import random, statistics, json
from resetopacity import *
R = random.Random(7)
CAP = 60000
old = json.load(open('results/scalability.json'))['E2_random']
rows = []
for n in (8, 16, 24, 32, 48, 64):
    for sig in (2, 3):
        both = []; ni = ns = 0
        for _ in range(50):
            ev = [f'e{j}' for j in range(sig)]
            d = {(q, e): R.randrange(n) for q in range(n) for e in ev if R.random() < 0.9}
            G = DFA(range(n), ev, d)
            Q0 = R.sample(range(n), n // 2); QS = set(Q0[:max(1, len(Q0) // 3)]); QNS = set(Q0) - QS
            w = synthesize(G, QS, QNS, ev, 'sync', max_nodes=CAP)[0]
            v = synthesize(G, QS, QNS, ev, 'inclusion', max_nodes=CAP)[0]
            ni += v is not None; ns += w is not None
            if w is not None: both.append((len(v), len(w)))
        o = next(r for r in old if r['n'] == n and r['sigma'] == sig)
        assert (ni, ns) == (o['incl'], o['sync']), (n, sig, ni, ns, o['incl'], o['sync'])
        row = dict(n=n, sigma=sig, incl=ni, sync=ns, paired=len(both),
                   avg_incl_on_sync=statistics.mean(b[0] for b in both) if both else None,
                   avg_sync=statistics.mean(b[1] for b in both) if both else None)
        row['ratio'] = row['avg_sync'] / row['avg_incl_on_sync'] if both else None
        rows.append(row); print(row)
json.dump(rows, open('results/e2_paired.json', 'w'), indent=1)
