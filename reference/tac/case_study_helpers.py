"""Initial-state estimator used in the case study."""
def min_estimate(Gw, inits, QS, obs):
    """Initial-state estimator of the closed loop: over all observations generated from a
    secret initial state, return the minimum size of the estimate and of its non-secret part."""
    obs = set(obs); un = [e for e in Gw.events if e not in obs]
    def close(P):
        P = set(P); st = list(P)
        while st:
            (i, x) = st.pop()
            for e in un:
                y = Gw.delta.get((x, e))
                if y is not None and (i, y) not in P: P.add((i, y)); st.append((i, y))
        return frozenset(P)
    E0 = close({(i, inits[i]) for i in inits})
    seen = {E0}; dq = [E0]; best = (10**9, 10**9)
    QS = set(QS)
    while dq:
        E = dq.pop()
        est = {i for (i, x) in E}
        if est & QS:
            best = min(best, (len(est), len(est - QS)))
        for e in obs:
            E2 = frozenset((i, Gw.delta[(x, e)]) for (i, x) in E if (x, e) in Gw.delta)
            if not E2: continue
            E2 = close(E2)
            if E2 not in seen: seen.add(E2); dq.append(E2)
    return best, len(seen)

