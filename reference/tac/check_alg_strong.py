"""IA: checks the reworded Theorem (Algorithm 1) items (b) and (d).
(b) Gamma_INC returns the shortest word satisfying the certificate A<=B (sufficient, not necessary, for PP-safety under every P_o).
(d) Gamma_PUB with Sigma_o = Sigma returns the shortest admissible word that is PP-safe for EVERY observation map
    (brute force over all Sigma_o subsets up to length LMAX)."""
import random, itertools
from resetopacity import *
R = random.Random(11); LMAX = 5
n_inst = 0; strict = 0; bf_found = 0
for _ in range(4000):
    n = R.randint(2, 5); ev = ['a', 'b', 'c'][:R.randint(1, 3)]
    d = {(q, e): R.randrange(n) for q in range(n) for e in ev if R.random() < 0.65}
    G = DFA(range(n), ev, d)
    Q0 = R.sample(range(n), R.randint(2, n)); k = R.randint(1, len(Q0) - 1); QS = Q0[:k]; QNS = Q0[k:]
    fz = ev[:R.randint(1, len(ev))]
    subsets = [list(s) for r in range(len(ev) + 1) for s in itertools.combinations(ev, r)]
    def universal(w):
        if G.image(Q0, w) is None: return False
        return all(public_safety(G, w, QS, QNS, so)[0] for so in subsets)
    def certificate(w):
        A = G.image(QS, w); B = G.image(QNS, w)
        return A is not None and B is not None and A <= B and G.image(Q0, w) is not None
    best_u = best_c = None
    for L in range(LMAX + 1):
        for w in itertools.product(fz, repeat=L):
            w = list(w)
            if best_c is None and certificate(w): best_c = L
            if best_u is None and universal(w): best_u = L
        if best_u is not None and best_c is not None: break
    inc = synthesize(G, QS, QNS, fz, 'inclusion')[0]
    full = synthesize(G, QS, QNS, fz, 'exact', obs=ev)[0]
    # (b): INC is the shortest certificate word
    li = None if inc is None else len(inc)
    assert (li if (li is None or li <= LMAX) else None) == best_c, ('b', li, best_c)
    if inc is not None: assert universal(inc)
    # (d): Gamma_PUB with full observation is the shortest universally PP-safe word
    lf = None if full is None else len(full)
    assert (lf if (lf is None or lf <= LMAX) else None) == best_u, ('d', lf, best_u)
    if full is not None: assert universal(full)
    n_inst += 1
    if best_u is not None: bf_found += 1
    if lf is not None and (li is None or lf < li): strict += 1
# explicit counterexample of the review: Q={s,n}, no transitions
G = DFA([0, 1], ['a'], {})
assert synthesize(G, [0], [1], ['a'], 'inclusion')[0] is None
assert synthesize(G, [0], [1], ['a'], 'exact', obs=['a'])[0] == []
assert public_safety(G, [], [0], [1], ['a'])[0] and public_safety(G, [], [0], [1], [])[0]
print('instances', n_inst, '| with a universally PP-safe word <=', LMAX, ':', bf_found, '| Gamma_PUB(full obs) strictly better than Gamma_INC:', strict)
print('ALL CHECKS PASSED (alg (b) and (d), counterexample)')
