"""k-anonymity margin (Proposition 9): random checks and case-study trade-off."""
import random, itertools, json
from resetopacity import *
from cell import *
from case_study_helpers import min_estimate
R = random.Random(5); out = {}
def rand_dfa(n, ev, p):
    return DFA(range(n), ev, {(q, e): R.randrange(n) for q in range(n) for e in ev if R.random() < p})
t = 0
for _ in range(600):
    n = R.randint(2, 5); ev = ['a', 'b']; G = rand_dfa(n, ev, 0.85)
    Q0 = R.sample(range(n), R.randint(2, n)); R.shuffle(Q0); c = R.randint(1, len(Q0) - 1)
    QS, QNS = Q0[:c], Q0[c:]; obs = [e for e in ev if R.random() < 0.6]
    k = R.randint(1, len(QNS))
    w = synthesize_anonymous(G, QS, QNS, ev, k)[0]
    # optimality vs brute force up to length 6
    bf = None
    for L in range(7):
        for u in itertools.product(ev, repeat=L):
            u = list(u)
            if not admissible(G, u, Q0): continue
            if all(sum(1 for j in QNS if G.run(j, u) == G.run(i, u)) >= k for i in QS): bf = L; break
        if bf is not None: break
    assert (w is None) == (bf is None) or (w is not None and len(w) > 6), 'anon complete'
    if w is not None and bf is not None: assert len(w) == bf, 'anon shortest'
    if w is not None:
        Gw, init = closed_loop(G, w)
        est = min_estimate(Gw, {i: init(i) for i in Q0}, QS, obs)[0]
        assert est[1] >= k, ('anon margin', est, k)
    t += 1
out['random_cases'] = t; print('k-anonymity checks OK:', t)
T = table(1); T = DFA(T.states, ['rot1', 'push1', 'scan1'], {kk: v for kk, v in T.delta.items() if kk[1] != 'grip'})
rows = []
for k in range(1, 5):
    w, nodes, _ = synthesize_anonymous(T, [2], [0, 1, 3, 4], ['rot1', 'push1'], k)
    rows.append(dict(k=k, length=len(w), word=w, nodes=nodes)); print(k, len(w), w)
out['table_tradeoff'] = rows
# confirm on the full cell for k = 2: estimate nonsecret part >= 2
G = cell(1); Q0, QS, QNS = cell_sets(G, 1); forcible, unobs = cell_events(1); obs = [e for e in G.events if e not in unobs]
w = rows[1]['word']; Gw, init = closed_loop(G, w)
est = min_estimate(Gw, {i: init(i) for i in Q0}, QS, obs)[0]
out['cell_k2_estimate'] = est; print('cell, k=2 word, min estimate (total, nonsecret):', est)
json.dump(out, open('results/anonymity.json', 'w'), indent=1)
