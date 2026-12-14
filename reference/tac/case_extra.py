"""Extra entries of Table I: estimate without mechanism; private safety of a fixed output prefix."""
import json
from resetopacity import *
from cell import *
from case_study_helpers import min_estimate
G = cell(1); Q0, QS, QNS = cell_sets(G, 1); forcible, unobs = cell_events(1)
obs = [e for e in G.events if e not in unobs]
Gw, init = closed_loop(G, [])
est, n = min_estimate(Gw, {i: init(i) for i in Q0}, QS, obs)
# fixed output prefix u = P_o(rot^3 push): observation language u.P_o(L(G,Q0)) versus L_safe
u = ['rot1', 'rot1', 'rot1', 'push1']
d = dict(G.delta); L = len(u)
for k in range(L):
    for x in G.states:
        d[(('c', k, x), u[k])] = ('c', k + 1, x) if k + 1 < L else x
H = DFA(list(G.states) + [('c', k, x) for k in range(L) for x in G.states], G.events, d)
priv = proj_inclusion(H, [('c', 0, x) for x in Q0], G, QNS, obs)[0]
pub = proj_inclusion(H, [('c', 0, x) for x in QS], H, [('c', 0, x) for x in QNS], obs)[0]
out = dict(no_mechanism_min_estimate=est, prefix_private=priv, prefix_public=pub)
print(out); json.dump(out, open('results/case_extra.json', 'w'), indent=1)
