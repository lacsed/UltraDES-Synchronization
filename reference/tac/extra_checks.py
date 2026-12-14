"""Additional checks: extension closure, supervised post-reset operation, table example."""
import random, itertools, json
from resetopacity import *
from cell import table
R = random.Random(99); out = {}
def rand_dfa(n, ev, p):
    return DFA(range(n), ev, {(q, e): R.randrange(n) for q in range(n) for e in ev if R.random() < p})
def split(Q0):
    Q0 = list(Q0); R.shuffle(Q0); k = R.randint(1, len(Q0) - 1); return set(Q0[:k]), set(Q0[k:])
# (1) certificate is extension-closed; PUB is not (search a counterexample)
t = 0; cex = None
for _ in range(4000):
    n = R.randint(2, 5); ev = ['a', 'b']; G = rand_dfa(n, ev, 0.85)
    Q0 = R.sample(range(n), R.randint(2, n)); QS, QNS = split(Q0); obs = [e for e in ev if R.random() < 0.6]
    w = [R.choice(ev) for _ in range(R.randint(0, 3))]; u = [R.choice(ev) for _ in range(R.randint(1, 3))]
    if not admissible(G, w + u, Q0): continue
    if inclusion_condition(G, w, QS, QNS):
        assert inclusion_condition(G, w + u, QS, QNS); t += 1
    if cex is None and public_safety(G, w, QS, QNS, obs)[0] and not public_safety(G, w + u, QS, QNS, obs)[0]:
        cex = dict(delta={f'{k[0]},{k[1]}': v for k, v in G.delta.items()}, QS=sorted(QS), QNS=sorted(QNS), obs=obs, w=w, u=u)
out['extension_certificate_cases'] = t; out['pub_not_extension_closed_cex'] = cex
print('certificate extension-closed:', t, 'cases; PUB counterexample:', cex)
# (2) supervised post-reset operation: H = S || G, S over Sigma with initial state 0
t = 0
for _ in range(1500):
    n = R.randint(2, 5); ev = ['a', 'b', 'c']; G = rand_dfa(n, ev, 0.8); S = rand_dfa(R.randint(1, 3), ev, 0.8)
    H = parallel(S, G)
    Q0 = R.sample(range(n), R.randint(2, n)); QS, QNS = split(Q0); obs = [e for e in ev if R.random() < 0.6]
    w = [R.choice(ev) for _ in range(R.randint(0, 4))]
    if not admissible(G, w, Q0): continue
    # closed loop: chain on G for w, then H from (0, delta(i,w))
    Gw, init = closed_loop(G, w, post=None)
    d = {}
    for (x, e), y in H.delta.items(): d[(('post', x), e)] = ('post', y)
    L = len(w)
    for k in range(L):
        for x in G.states:
            y = G.delta.get((x, w[k]))
            if y is not None: d[(('pre', k, x), w[k])] = ('pre', k + 1, y) if k + 1 < L else ('post', (0, y))
    C = DFA(list(set(q for (q, e) in d) | set(d.values())) or [('post', (0, 0))], ev, d)
    st = (lambda i: ('pre', 0, i)) if L else (lambda i: ('post', (0, i)))
    pub = proj_inclusion(C, [st(i) for i in QS], C, [st(j) for j in QNS], obs)[0]
    priv = proj_inclusion(C, [st(i) for i in Q0], G, QNS, obs)[0]
    A = [(0, x) for x in G.image(QS, w)]; B = [(0, x) for x in G.image(QNS, w)]
    cond = proj_inclusion(H, A, H, B, obs)[0]
    assert pub == cond, 'supervised characterization'
    assert (not pub) or priv, 'supervised pub=>priv'
    t += 1
out['supervised_cases'] = t; print('supervised characterization:', t, 'cases OK')
# (3) table T alone as a running example
T = table(1); T = DFA(T.states, ['rot1', 'push1', 'scan1'], {k: v for k, v in T.delta.items() if k[1] != 'grip'})
QS, QNS = {2}, {0, 1, 3, 4}
for obsname, obs in (('all', ['rot1', 'push1', 'scan1']), ('rot hidden', ['push1', 'scan1']), ('only scan', ['scan1'])):
    iso = is_strong_iso(T, QS, QNS, obs)[0]
    wp = synthesize(T, QS, QNS, ['rot1', 'push1'], 'exact', obs=obs)[0]
    wi = synthesize(T, QS, QNS, ['rot1', 'push1'], 'inclusion')[0]
    ws = synthesize(T, QS, QNS, ['rot1', 'push1'], 'sync')[0]
    out['table_' + obsname] = dict(iso=iso, pub=wp, inc=wi, syn=ws)
    print(obsname, 'ISO:', iso, 'PUB:', wp, 'INC:', wi, 'SYN:', len(ws))
w = ['rot1'] * 3 + ['push1']
print('images', sorted(T.image(QS, w)), sorted(T.image(QNS, w)))
json.dump(out, open('results/extra_checks.json', 'w'), indent=1)
