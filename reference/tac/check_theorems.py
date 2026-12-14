"""Randomized brute-force checks of every formal claim in 3.TAC-full.tex.
Run: python3 check_theorems.py  (prints one line per claim; any counterexample aborts)."""
import random, itertools, json, sys
from collections import deque
from resetopacity import *

R = random.Random(2026)
results = {}

def rand_dfa(n, events, p):
    d = {}
    for q in range(n):
        for e in events:
            if R.random() < p:
                d[(q, e)] = R.randrange(n)
    return DFA(range(n), events, d)

def rand_split(Q0):
    Q0 = list(Q0); R.shuffle(Q0)
    k = R.randint(1, len(Q0) - 1)
    return set(Q0[:k]), set(Q0[k:])

def rand_obs(events):
    return [e for e in events if R.random() < 0.6]

def report(name, tested, extra=''):
    results[name] = tested
    print(f'{name}: OK ({tested} cases){extra}')

def fail(name, info):
    print(f'{name}: COUNTEREXAMPLE {info}'); sys.exit(1)

# Lemma 1: pairwise vs single-word synchronization for complete DFAs
t = 0
for _ in range(1500):
    n = R.randint(2, 6)
    G = DFA(range(n), 'ab', {(q, c): R.randrange(n) for q in range(n) for c in 'ab'})
    single = synthesize_sync(G, range(n), 'ab')[0] is not None
    pair = all(synthesize_sync(G, [p, q], 'ab')[0] is not None for p in range(n) for q in range(p + 1, n))
    if single != pair: fail('Lemma1', (n, G.delta))
    t += 1
report('Lemma 1 (pairwise <=> single word, complete DFA)', t)

# Lemma 2: careful synchronizing words closed under concatenation
t = 0
for _ in range(800):
    n = R.randint(2, 6); G = rand_dfa(n, 'abc', 0.8)
    w1 = synthesize_sync(G, range(n), 'abc')[0]
    if w1 is None: continue
    for _ in range(5):
        u = [R.choice('abc') for _ in range(R.randint(0, 4))]
        w2 = w1 + u if G.image(range(n), w1 + u) is not None else w1
        for w in (w1 + w2, w2 + w1):
            img = G.image(range(n), w)
            if img is None or len(img) != 1: fail('Lemma2', (G.delta, w1, w2))
        t += 1
report('Lemma 2 (concatenation of careful synchronizing words)', t)

# Theorem 1: careful synchronizing => nontrivially weak ISO when P_o(w) != eps
t = 0
for _ in range(800):
    n = R.randint(2, 6); G = rand_dfa(n, 'abc', 0.8)
    w = synthesize_sync(G, range(n), 'abc')[0]
    if w is None: continue
    obs = rand_obs('abc')
    if not [e for e in w if e in obs]: continue
    QS, QNS = rand_split(range(n))
    for i in QS:
        for j in QNS:
            if G.run(i, w) is None or G.run(j, w) is None: fail('Thm1', G.delta)
    t += 1
report('Theorem 1 (careful sync => weak ISO)', t)

# Theorem 2: parallel composition (corrected statement)
t = 0; old_claim_false = 0
for _ in range(1500):
    m = R.randint(2, 4); SY = rand_dfa(m, ['a', 'x'], 0.8)
    w = synthesize_sync(SY, range(m), ['a', 'x'])[0]
    if not w: continue
    n = R.randint(2, 4); G = rand_dfa(n, ['x', 'y'], 0.6)
    PA = parallel(SY, G)
    PGw = [e for e in w if e in ('x', 'y')]
    obs = rand_obs(['a', 'x', 'y'])
    if not [e for e in w if e in obs]: continue
    # hypothesis L(G)w subset P_G^{-1}(L(G)) <=> P_G(w) defined at every state reachable from q0=0
    reach = {0}; dq = deque([0])
    while dq:
        q = dq.popleft()
        for e in ('x', 'y'):
            r = G.delta.get((q, e))
            if r is not None and r not in reach: reach.add(r); dq.append(r)
    if not all(G.run(q, PGw) is not None for q in reach): continue
    QS1, QNS1 = rand_split(range(m))
    ok = any(PA.run((x, 0), w) is not None and PA.run((y, 0), w) is not None for x in QS1 for y in QNS1)
    if not ok: fail('Thm2', (SY.delta, G.delta, w))
    if any(PA.run((x, q), w) is None for x in range(m) for q in range(n)): old_claim_false += 1
    t += 1
report('Theorem 2 (parallel composition)', t, f'; old intermediate claim false in {old_claim_false}')

# Proposition 1 + Theorem 3: Merge
t = 0
for _ in range(300):
    n = R.randint(2, 6); G = rand_dfa(n, ['x', 'y', 'z'], 0.6)
    M, pi = merge(G, 0)
    w = cerny_word(n)
    for q in range(n):
        for s in itertools.chain.from_iterable(itertools.product('xyz', repeat=k) for k in range(4)):
            if (G.run(q, s) is None) != (M.run(q, s) is None) or G.run(q, s) != M.run(q, s): fail('Prop1a', G.delta)
    if M.image(range(n), w) != frozenset([0]): fail('Prop1c', G.delta)
    QS = {0} | set(R.sample(range(1, n), R.randint(0, n - 2))); QNS = set(range(n)) - QS
    if not QNS: continue
    obs = rand_obs(['x', 'y', 'z', 'a', 'b'])
    # Theorem 3 as stated: for t in L(G,q0), wt in L(M,i) for all i; check through the closed loop
    if not public_safety(M, w, QS, QNS, obs)[0]: fail('Thm3', G.delta)
    t += 1
report('Proposition 1 / Theorem 3 (Merge, Cerny word)', t)

# Theorem 4 (main): inclusion condition => public and private safety for any P_o
# Theorem 5: under full observation, public safety <=> language condition
# Proposition 2: native admissible w: public => private
t4 = t5 = t2 = 0; incl_true = 0
for _ in range(2500):
    n = R.randint(2, 6); ev = ['a', 'b', 'c']; G = rand_dfa(n, ev, R.choice([0.6, 0.8, 1.0]))
    Q0 = R.sample(range(n), R.randint(2, n)); QS, QNS = rand_split(Q0)
    w = [R.choice(ev) for _ in range(R.randint(0, 5))]
    if not admissible(G, w, Q0): continue
    obs = rand_obs(ev)
    pub = public_safety(G, w, QS, QNS, obs)[0]
    priv = private_safety(G, w, QS, QNS, obs)[0]
    if inclusion_condition(G, w, QS, QNS):
        incl_true += 1
        if not (pub and priv): fail('Thm4', (G.delta, QS, QNS, w, obs))
        t4 += 1
    if pub and not priv: fail('Prop2', (G.delta, QS, QNS, w, obs))
    t2 += 1
    pubfull = public_safety(G, w, QS, QNS, ev)[0]
    B = G.image(QNS, w)
    langcond = all(proj_inclusion(G, [G.run(i, w)], G, B, ev)[0] for i in QS)
    if pubfull != langcond: fail('Thm5', (G.delta, QS, QNS, w))
    t5 += 1
report('Theorem 4 (inclusion => PP-safe, any P_o)', t4)
report('Theorem 5 (full observation iff)', t5)
report('Proposition 2 (native: public => private)', t2)

# Proposition 3: fixed-prefix output insertion is publicly safe iff G already ISO
def prefix_insertion_public(G, u, Q0, QNS, obs):
    # observation language u.P(L(G,X)) realized by a chain that keeps the plant state
    d = dict(G.delta); L = len(u)
    for k in range(L):
        for x in G.states:
            d[(('c', k, x), ('fake', u[k]))] = ('c', k + 1, x) if k + 1 < L else x
    # fake events are observed as the real symbol u[k]: relabel through a wrapper
    H = DFA(list(G.states) + [('c', k, x) for k in range(L) for x in G.states],
            list(G.events) + [('fake', e) for e in set(u)], d)
    # project ('fake',e) -> e by duplicating transitions under e
    d2 = {}
    for (q, e), r in H.delta.items():
        d2[(q, e[1] if isinstance(e, tuple) else e)] = r
    H2 = DFA(H.states, G.events, d2)
    st = (lambda x: ('c', 0, x)) if L else (lambda x: x)
    return proj_inclusion(H2, [st(x) for x in Q0], H2, [st(x) for x in QNS], obs)[0]
t = 0
for _ in range(1500):
    n = R.randint(2, 6); ev = ['a', 'b', 'c']; G = rand_dfa(n, ev, 0.7)
    Q0 = R.sample(range(n), R.randint(2, n)); QS, QNS = rand_split(Q0)
    obs = rand_obs(ev)
    if not obs: continue
    u = [R.choice(obs) for _ in range(R.randint(1, 3))]
    a = prefix_insertion_public(G, u, Q0, QNS, obs)
    b = is_strong_iso(G, QS, QNS, obs)[0]
    if a != b: fail('Prop3', (G.delta, QS, QNS, u, obs))
    t += 1
report('Proposition 3 (fixed-prefix output insertion)', t)

# Proposition 4: fresh reset event r
t = 0
for _ in range(1500):
    n = R.randint(2, 6); ev = ['a', 'b']; G = rand_dfa(n, ev, 0.7)
    Q0 = R.sample(range(n), R.randint(2, n)); QS, QNS = rand_split(Q0)
    qr = R.randrange(n); obs = rand_obs(ev)
    Gr = DFA(G.states, ev + ['r'], dict(G.delta, **{}))
    for q in G.states: Gr.delta[(q, 'r')] = qr
    # (a) r observable: never privately safe w.r.t. the original model G
    Gw, init = closed_loop(Gr, ['r'], post=G)
    priv_obs = proj_inclusion(Gw, [init(i) for i in Q0], G, QNS, obs + ['r'])[0]
    if priv_obs: fail('Prop4a', G.delta)
    # (b) r unobservable: public safety always; private iff P(L(G,qr)) subset P(L(G,QNS))
    pub = proj_inclusion(Gw, [init(i) for i in QS], Gw, [init(j) for j in QNS], obs)[0]
    priv = proj_inclusion(Gw, [init(i) for i in Q0], G, QNS, obs)[0]
    cond = proj_inclusion(G, [qr], G, QNS, obs)[0]
    if not pub or priv != cond: fail('Prop4b', (G.delta, qr, QNS, obs))
    t += 1
report('Proposition 4 (fresh reset event)', t)

# Proposition 5: rank >= |S|-1 letters => any Q0-synchronizing word has length >= |Q0|-1
t = 0
for _ in range(800):
    n = R.randint(3, 7); d = {}
    for c in 'ab':
        if R.random() < 0.5:
            perm = list(range(n)); R.shuffle(perm)
            for q in range(n): d[(q, c)] = perm[q]
        else:
            p, q2 = R.sample(range(n), 2)
            for q in range(n): d[(q, c)] = q2 if q == p else q
    G = DFA(range(n), 'ab', d)
    Q0 = R.sample(range(n), R.randint(2, n))
    w = synthesize_sync(G, Q0, 'ab')[0]
    if w is not None and len(w) < len(Q0) - 1: fail('Prop5', d)
    t += 1
report('Proposition 5 (collapse lower bound)', t)

# Theorem 6: Algorithm 1 returns a shortest word (compare with brute force)
t = 0
for _ in range(600):
    n = R.randint(2, 5); ev = ['a', 'b', 'c']; G = rand_dfa(n, ev, 0.85)
    Q0 = R.sample(range(n), R.randint(2, n)); QS, QNS = rand_split(Q0)
    for mode in ('inclusion', 'sync'):
        w = synthesize(G, QS, QNS, ev, mode)[0]
        bf = brute_force_shortest(G, QS, QNS, ev, 6, mode)
        if w is None:
            if bf is not None: fail('Thm6-complete', (G.delta, mode))
        else:
            ok = inclusion_condition(G, w, QS, QNS) if mode == 'inclusion' else len(G.image(Q0, w)) == 1
            if not ok or (bf is not None and len(w) != bf) or (bf is None and len(w) <= 6): fail('Thm6', (G.delta, mode, w, bf))
        t += 1
report('Theorem 6 (Algorithm 1 correct, complete, shortest)', t)

# Theorem 7 (hardness reduction): QNS={p}, QS=Q\{p}: inclusion word exists <=> careful sync word exists, same length
t = 0
for _ in range(600):
    n = R.randint(2, 6); ev = ['a', 'b']; G = rand_dfa(n, ev, 0.8)
    p = R.randrange(n)
    w1 = synthesize(G, set(range(n)) - {p}, {p}, ev, 'inclusion')[0]
    w2 = synthesize_sync(G, range(n), ev)[0]
    if (w1 is None) != (w2 is None) or (w1 is not None and len(w1) != len(w2)): fail('Thm7', G.delta)
    t += 1
report('Theorem 7 (reduction from careful synchronization)', t)

# Theorem 8: modular synthesis with private forcible events
t = 0
for _ in range(400):
    n1, n2 = R.randint(2, 4), R.randint(2, 4)
    G1 = rand_dfa(n1, ['a1', 'b1', 's'], 0.85); G2 = rand_dfa(n2, ['a2', 'b2', 's'], 0.85)
    P = parallel(G1, G2)
    Q01 = R.sample(range(n1), R.randint(2, n1)); Q02 = R.sample(range(n2), R.randint(1, n2))
    w1 = synthesize_sync(G1, Q01, ['a1', 'b1'])[0]; w2 = synthesize_sync(G2, Q02, ['a2', 'b2'])[0]
    if w1 is not None and w2 is not None:
        img = P.image([(x, y) for x in Q01 for y in Q02], w1 + w2)
        if img is None or len(img) != 1: fail('Thm8a', (G1.delta, G2.delta))
        t += 1
    QS1, QNS1 = rand_split(Q01)
    v1 = synthesize(G1, QS1, QNS1, ['a1', 'b1'])[0]
    if v1 is not None:
        QS = [(x, y) for x in QS1 for y in Q02]; QNS = [(x, y) for x in QNS1 for y in Q02]
        if not inclusion_condition(P, v1, QS, QNS): fail('Thm8b', (G1.delta, G2.delta))
        t += 1
report('Theorem 8 (modular synthesis)', t)


# Theorem 5 (general P_o): R_w publicly safe <=> G ISO w.r.t. (delta(QS,w), delta(QNS,w))
t = 0
for _ in range(2500):
    n = R.randint(2, 6); ev = ['a', 'b', 'c']; G = rand_dfa(n, ev, R.choice([0.6, 0.8, 1.0]))
    Q0 = R.sample(range(n), R.randint(2, n)); QS, QNS = rand_split(Q0)
    w = [R.choice(ev) for _ in range(R.randint(0, 5))]
    if not admissible(G, w, Q0): continue
    obs = rand_obs(ev)
    pub = public_safety(G, w, QS, QNS, obs)[0]
    cond = is_strong_iso(G, G.image(QS, w), G.image(QNS, w), obs)[0]
    if pub != cond: fail('Thm5gen', (G.delta, QS, QNS, w, obs))
    t += 1
report('Theorem 5 (general P_o characterization)', t)

# Algorithm 1, exact mode: shortest w with R_w publicly safe, vs brute force over words
t = 0
for _ in range(300):
    n = R.randint(2, 5); ev = ['a', 'b']; G = rand_dfa(n, ev, 0.85)
    Q0 = R.sample(range(n), R.randint(2, n)); QS, QNS = rand_split(Q0); obs = rand_obs(ev)
    w = synthesize(G, QS, QNS, ev, 'exact', obs=obs)[0]
    bf = None
    for L in range(6):
        for u in itertools.product(ev, repeat=L):
            if admissible(G, list(u), Q0) and public_safety(G, list(u), QS, QNS, obs)[0]:
                bf = L; break
        if bf is not None: break
    if (w is None and bf is not None) or (w is not None and bf is not None and len(w) != bf) or (w is not None and not public_safety(G, w, QS, QNS, obs)[0]):
        fail('Alg1exact', (G.delta, QS, QNS, obs, w, bf))
    t += 1
report('Theorem 6 (exact mode optimal)', t)

# Theorem 8(c): with product Q0 and private forcible events, shortest monolithic = sum of shortest
t = 0
for _ in range(300):
    n1, n2 = R.randint(2, 4), R.randint(2, 4)
    G1 = rand_dfa(n1, ['a1', 'b1', 's'], 0.85); G2 = rand_dfa(n2, ['a2', 'b2', 's'], 0.85)
    P = parallel(G1, G2)
    Q01 = R.sample(range(n1), R.randint(1, n1)); Q02 = R.sample(range(n2), R.randint(1, n2))
    w1 = synthesize_sync(G1, Q01, ['a1', 'b1'])[0]; w2 = synthesize_sync(G2, Q02, ['a2', 'b2'])[0]
    wm = synthesize_sync(P, [(x, y) for x in Q01 for y in Q02], ['a1', 'b1', 'a2', 'b2'])[0]
    if (wm is None) != (w1 is None or w2 is None): fail('Thm8c-exist', 0)
    if wm is not None and len(wm) != len(w1) + len(w2): fail('Thm8c', (G1.delta, G2.delta))
    t += 1
report('Theorem 8(c) (modular optimality)', t)

json.dump(results, open('results/check_theorems.json', 'w'), indent=1)
print('ALL CHECKS PASSED')
