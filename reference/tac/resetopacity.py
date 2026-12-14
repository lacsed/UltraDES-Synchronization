"""Reset-based enforcement of initial-state opacity (ISO) with synchronizing words.

Companion code of "Hiding the Initial State: Synchronizing Words for Publicly and
Privately Safe Enforcement of Initial-State Opacity" (TAC submission).

A partial DFA is a pair (states, delta) with delta: dict[(state, event)] -> state.
Everything is pure Python (no dependencies) so that the results are easy to audit.
"""
from collections import deque
import itertools

class DFA:
    def __init__(self, states, events, delta):
        self.states = list(states)
        self.events = list(events)
        self.delta = dict(delta)

    def step(self, q, e):
        return self.delta.get((q, e))

    def run(self, q, word):
        for e in word:
            q = self.delta.get((q, e))
            if q is None:
                return None
        return q

    def image(self, S, word):
        """delta(S, word) if defined for every state of S (careful), else None."""
        out = set()
        for q in S:
            r = self.run(q, word)
            if r is None:
                return None
            out.add(r)
        return frozenset(out)

    def n_transitions(self):
        return len(self.delta)

# ---------------------------------------------------------------- constructions
def cerny(n, a='a', b='b'):
    """Cerny automaton C_n: a maps 0->1 and fixes the rest, b is the cycle m->m+1 mod n."""
    d = {}
    for m in range(n):
        d[(m, a)] = 1 if m == 0 else m
        d[(m, b)] = (m + 1) % n
    return DFA(range(n), [a, b], d)

def cerny_word(n, a='a', b='b'):
    """Shortest synchronizing word of C_n, (a b^{n-1})^{n-2} a, length (n-1)^2, converges to 1."""
    return ([a] + [b] * (n - 1)) * (n - 2) + [a]

def merge(G, q0, pi=None, a='a', b='b'):
    """Merge(G, C_n): adds the Cerny events to G through a bijection pi: Q_G -> Q_C, pi(q0)=1.
    States of the result are the states of G (v(q) = (q, pi(q)) is just a renaming)."""
    n = len(G.states)
    assert a not in G.events and b not in G.events
    if pi is None:
        others = [q for q in G.states if q != q0]
        rest = [c for c in range(n) if c != 1]
        pi = {q0: 1}
        pi.update(dict(zip(others, rest)))
    inv = {c: q for q, c in pi.items()}
    C = cerny(n, a, b)
    d = dict(G.delta)
    for q in G.states:
        for e in (a, b):
            d[(q, e)] = inv[C.delta[(pi[q], e)]]
    return DFA(G.states, list(G.events) + [a, b], d), pi

def parallel(G1, G2):
    """Accessible-agnostic parallel composition over all pairs of states."""
    E1, E2 = set(G1.events), set(G2.events)
    ev = sorted(E1 | E2, key=str)
    d = {}
    for x in G1.states:
        for y in G2.states:
            for e in ev:
                nx = G1.delta.get((x, e)) if e in E1 else x
                ny = G2.delta.get((y, e)) if e in E2 else y
                if nx is None or ny is None:
                    continue
                d[((x, y), e)] = (nx, ny)
    states = [(x, y) for x in G1.states for y in G2.states]
    return DFA(states, ev, d)

def flatten(state):
    if isinstance(state, tuple):
        out = ()
        for c in state:
            out += flatten(c)
        return out
    return (state,)

def closed_loop(G, w, post=None):
    """G_w: from any initial state the plant first executes w (forced), then behaves as G.
    States ('pre', k, x) for 0 <= k < |w| and ('post', x). Initial state of i is init(i)."""
    d = {}
    L = len(w)
    H = G if post is None else post
    for x in H.states:
        for e, y in ((e, H.delta.get((x, e))) for e in H.events):
            if y is not None:
                d[(('post', x), e)] = ('post', y)
    for k in range(L):
        for x in G.states:
            y = G.delta.get((x, w[k]))
            if y is not None:
                d[(('pre', k, x), w[k])] = ('pre', k + 1, y) if k + 1 < L else ('post', y)
    states = [('post', x) for x in H.states] + [('pre', k, x) for k in range(L) for x in G.states]
    def init(i):
        return ('pre', 0, i) if L > 0 else ('post', i)
    return DFA(states, G.events, d), init

# ---------------------------------------------------------------- language inclusion
def _uclose(G, S, unobs):
    S = set(S); st = list(S)
    while st:
        q = st.pop()
        for e in unobs:
            r = G.delta.get((q, e))
            if r is not None and r not in S:
                S.add(r); st.append(r)
    return frozenset(S)

def proj_inclusion(A, X0, B, Y0, obs):
    """Decide P_o(L(A, X0)) subset of P_o(L(B, Y0)) by joint determinization.
    Returns (True, None) or (False, counterexample observation)."""
    obs = set(obs)
    uA = [e for e in A.events if e not in obs]
    uB = [e for e in B.events if e not in obs]
    oev = sorted(obs & (set(A.events) | set(B.events)), key=str)
    s0 = (_uclose(A, X0, uA), _uclose(B, Y0, uB))
    seen = {s0: ()}
    dq = deque([s0])
    while dq:
        X, Y = dq.popleft()
        if X and not Y:
            return False, seen[(X, Y)]
        for e in oev:
            X2 = frozenset(A.delta[(q, e)] for q in X if (q, e) in A.delta)
            if not X2:
                continue
            Y2 = frozenset(B.delta[(q, e)] for q in Y if (q, e) in B.delta)
            nxt = (_uclose(A, X2, uA), _uclose(B, Y2, uB))
            if nxt not in seen:
                seen[nxt] = seen[(X, Y)] + (e,)
                dq.append(nxt)
    return True, None

def is_strong_iso(G, QS, QNS, obs):
    """Definition (strong ISO): P_o(L(G,QS)) subset of P_o(L(G,QNS))."""
    return proj_inclusion(G, QS, G, QNS, obs)

def public_safety(G, w, QS, QNS, obs):
    """R_w publicly safe: the closed loop G_w (known to the intruder) is ISO."""
    Gw, init = closed_loop(G, w)
    return proj_inclusion(Gw, [init(i) for i in QS], Gw, [init(j) for j in QNS], obs)

def private_safety(G, w, QS, QNS, obs):
    """R_w privately safe: P_o(L(G_w, Q0)) subset of L_safe = P_o(L(G, QNS))."""
    Gw, init = closed_loop(G, w)
    return proj_inclusion(Gw, [init(i) for i in list(QS) + list(QNS)], G, QNS, obs)

def admissible(G, w, Q0):
    return all(G.run(i, w) is not None for i in Q0)

def inclusion_condition(G, w, QS, QNS):
    A = G.image(QS, w); B = G.image(QNS, w)
    return A is not None and B is not None and A <= B

# ---------------------------------------------------------------- synthesis (Algorithm 1)
def synthesize(G, QS, QNS, forcible, mode='inclusion', max_nodes=None, obs=None):
    """Breadth-first search over pairs (A,B) = (delta(QS,u), delta(QNS,u)).
    mode='inclusion': target A subset of B;  mode='sync': target |A union B| = 1;
    mode='exact': target "G is ISO w.r.t. (A, B) and P_o" (Theorem 5), requires obs.
    Only events of `forcible` defined at every state of A union B are used (careful).
    Returns (word or None, number of explored nodes, exhausted flag)."""
    start = (frozenset(QS), frozenset(QNS))
    def goal(A, B):
        if mode == 'inclusion':
            return A <= B
        if mode == 'sync':
            return len(A | B) == 1
        return A <= B or proj_inclusion(G, A, G, B, obs)[0]
    if goal(*start):
        return [], 1, True
    parent = {start: None}
    dq = deque([start])
    while dq:
        A, B = dq.popleft()
        for e in forcible:
            A2 = set(); ok = True
            for q in A:
                r = G.delta.get((q, e))
                if r is None: ok = False; break
                A2.add(r)
            if not ok: continue
            B2 = set()
            for q in B:
                r = G.delta.get((q, e))
                if r is None: ok = False; break
                B2.add(r)
            if not ok: continue
            nxt = (frozenset(A2), frozenset(B2))
            if nxt in parent: continue
            parent[nxt] = ((A, B), e)
            if goal(*nxt):
                word = []; cur = nxt
                while parent[cur] is not None:
                    cur, ev = parent[cur][0], parent[cur][1]
                    word.append(ev)
                return word[::-1], len(parent), True
            if max_nodes is not None and len(parent) > max_nodes:
                return None, len(parent), False
            dq.append(nxt)
    return None, len(parent), True

def synthesize_sync(G, Q0, forcible, max_nodes=None):
    """Shortest careful word w with |delta(Q0,w)| = 1 (subset BFS)."""
    start = frozenset(Q0)
    if len(start) == 1:
        return [], 1, True
    parent = {start: None}; dq = deque([start])
    while dq:
        S = dq.popleft()
        for e in forcible:
            T = set(); ok = True
            for q in S:
                r = G.delta.get((q, e))
                if r is None: ok = False; break
                T.add(r)
            if not ok: continue
            T = frozenset(T)
            if T in parent: continue
            parent[T] = (S, e)
            if len(T) == 1:
                word = []; cur = T
                while parent[cur] is not None:
                    cur, ev = parent[cur]; word.append(ev)
                return word[::-1], len(parent), True
            if max_nodes is not None and len(parent) > max_nodes:
                return None, len(parent), False
            dq.append(T)
    return None, len(parent), True

def brute_force_shortest(G, QS, QNS, forcible, Lmax, mode='inclusion'):
    for L in range(Lmax + 1):
        for w in itertools.product(forcible, repeat=L):
            w = list(w)
            A = G.image(QS, w); B = G.image(QNS, w)
            if A is None or B is None: continue
            if (mode == 'inclusion' and A <= B) or (mode == 'sync' and len(A | B) == 1):
                return L
    return None

def synthesize_anonymous(G, QS, QNS, forcible, k, max_nodes=None):
    """Shortest admissible w such that every secret initial state shares its image under w
    with at least k non-secret initial states (BFS over image maps mu_u(i) = delta(i,u))."""
    Q0 = list(QS) + list(QNS); nS = len(QS)
    def goal(mu):
        return all(sum(1 for j in range(nS, len(Q0)) if mu[j] == mu[i]) >= k for i in range(nS))
    start = tuple(Q0)
    if goal(start):
        return [], 1, True
    parent = {start: None}; dq = deque([start])
    while dq:
        mu = dq.popleft()
        for e in forcible:
            nxt = []
            for x in mu:
                y = G.delta.get((x, e))
                if y is None: break
                nxt.append(y)
            else:
                nxt = tuple(nxt)
                if nxt in parent: continue
                parent[nxt] = (mu, e)
                if goal(nxt):
                    word = []; cur = nxt
                    while parent[cur] is not None:
                        cur, ev = parent[cur]; word.append(ev)
                    return word[::-1], len(parent), True
                if max_nodes is not None and len(parent) > max_nodes:
                    return None, len(parent), False
                dq.append(nxt)
    return None, len(parent), True
