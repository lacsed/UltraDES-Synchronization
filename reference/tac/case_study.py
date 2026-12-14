"""Case study: manufacturing cell (Section VII). Writes results/case_study.json."""
import json, time
from resetopacity import *
from cell import *

def accessible(G, X0):
    S = set(X0); st = list(X0)
    while st:
        q = st.pop()
        for e in G.events:
            r = G.delta.get((q, e))
            if r is not None and r not in S: S.add(r); st.append(r)
    return S

from case_study_helpers import min_estimate

out = {}
G = cell(1)
Q0, QS, QNS = cell_sets(G, 1)
forcible, unobs = cell_events(1)
obs = [e for e in G.events if e not in unobs]
out['states'] = len(G.states); out['transitions'] = G.n_transitions()
out['accessible_from_Q0'] = len(accessible(G, Q0))
out['Q0'] = len(Q0); out['QS'] = len(QS); out['QNS'] = len(QNS)
out['events'] = G.events; out['observable'] = obs; out['forcible'] = forcible

iso, cex = is_strong_iso(G, QS, QNS, obs)
out['original_ISO'] = iso; out['original_counterexample'] = list(cex) if cex else None

for mode in ('exact', 'inclusion', 'sync'):
    t0 = time.perf_counter(); w, nodes, _ = synthesize(G, QS, QNS, forcible, mode, obs=obs); dt = time.perf_counter() - t0
    t1 = time.perf_counter()
    pub = public_safety(G, w, QS, QNS, obs)[0]; priv = private_safety(G, w, QS, QNS, obs)[0]
    pubfull = public_safety(G, w, QS, QNS, G.events)[0]
    dtv = time.perf_counter() - t1
    Gw, init = closed_loop(G, w)
    est, nest = min_estimate(Gw, {i: init(i) for i in Q0}, QS, obs)
    img = G.image(Q0, w)
    out[mode] = dict(word=w, length=len(w), nodes=nodes, time_s=dt, public=pub, private=priv,
                     public_full_obs=pubfull, admissible=admissible(G, w, Q0), verify_time_s=dtv,
                     image_size=len(img), min_estimate=est[0], min_estimate_nonsecret=est[1],
                     estimator_states=nest)

# modular synthesis: one word per component, concatenated
t0 = time.perf_counter()
wT = synthesize_sync(table(1), range(5), ['rot1', 'push1'])[0]
wR = synthesize_sync(robot(), range(4), ['left', 'right'])[0]
wM = synthesize_sync(machine(), ['I', 'B'], ['abort'])[0]
dt = time.perf_counter() - t0
wmod = wT + wR + wM
out['modular'] = dict(word=wmod, length=len(wmod), time_s=dt, sync=len(G.image(Q0, wmod)) == 1,
                      table_word=wT, cerny_length=(5 - 1) ** 2)

# fixed-prefix output insertion (Ji et al. style) of P_o(w_incl): publicly safe iff G already ISO
out['prefix_output_insertion_public'] = iso
# IA: private safety of the same fixed output prefix u = P_o(w_incl): f_u(P_o(L(G,i))) must lie in P_o(L(G,QNS)).
# Model: the plant runs unchanged and the observer sees u followed by the plant's observation.
_u = [e for e in out['inclusion']['word'] if e in obs]
_d = {((('post', x)), e): ('post', y) for (x, e), y in G.delta.items()}
for _k, _e in enumerate(_u):
    for _x in G.states:
        _d[(('pre', _k, _x), _e)] = ('pre', _k + 1, _x) if _k + 1 < len(_u) else ('post', _x)
_H = DFA([('post', x) for x in G.states] + [('pre', k, x) for k in range(len(_u)) for x in G.states], G.events, _d)
_priv, _cex = proj_inclusion(_H, [('pre', 0, q) for q in Q0], G, QNS, obs)
out['prefix_output_insertion_private'] = _priv
out['prefix_output_insertion_private_counterexample'] = list(_cex) if _cex else None

# IA: strong problem (PP-safe for EVERY observation map) = Gamma_PUB with Sigma_o = Sigma (full observation)
t0 = time.perf_counter(); _w, _nodes, _ = synthesize(G, QS, QNS, forcible, 'exact', obs=G.events); _dt = time.perf_counter() - t0
out['strong_problem_full_obs'] = dict(word=_w, length=len(_w), nodes=_nodes, time_s=_dt,
    public_full_obs=public_safety(G, _w, QS, QNS, G.events)[0], inclusion_length=out['inclusion']['length'])

# fresh reset event r to a nonsecret state
qr = (1, 0, 0, 'I')
Gr = DFA(G.states, G.events + ['r'], dict(G.delta))
for q in G.states: Gr.delta[(q, 'r')] = qr
Gw, init = closed_loop(Gr, ['r'], post=G)
out['fresh_reset_observable_private'] = proj_inclusion(Gw, [init(i) for i in Q0], G, QNS, obs + ['r'])[0]
out['fresh_reset_unobservable_public'] = proj_inclusion(Gw, [init(i) for i in QS], Gw, [init(j) for j in QNS], obs)[0]
out['fresh_reset_unobservable_private'] = proj_inclusion(Gw, [init(i) for i in Q0], G, QNS, obs)[0]

# Merge with a Cerny automaton of |Q| states (augmentation, for comparison)
out['merge_word_length'] = (len(G.states) - 1) ** 2
json.dump(out, open('results/case_study.json', 'w'), indent=1, default=str)
for k, v in out.items():
    print(k, ':', v)
