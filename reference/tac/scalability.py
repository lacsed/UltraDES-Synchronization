"""Scalability experiments (Section VIII). Writes results/scalability.json and figs/*.pdf."""
import json, time, random, statistics, sys
from resetopacity import *
from cell import *
import matplotlib
matplotlib.use('Agg')
import matplotlib.pyplot as plt
plt.rcParams.update({'font.size': 8, 'font.family': 'serif'})
R = random.Random(7)
res = {}
CAP = 60000

# E1: parametric cell, k tables
E1 = []
for k in range(1, 5):
    G = cell(k); Q0, QS, QNS = cell_sets(G, k)
    forcible, unobs = cell_events(k); obs = [e for e in G.events if e not in unobs]
    row = dict(k=k, states=len(G.states), Q0=len(Q0))
    for mode in ('inclusion', 'sync'):
        cap = 200000 if (mode == 'sync' and k <= 2) else CAP
        t0 = time.perf_counter(); w, nodes, done = synthesize(G, QS, QNS, forcible, mode, max_nodes=cap)
        row[mode] = dict(length=None if w is None else len(w), nodes=nodes, time_s=time.perf_counter() - t0, finished=w is not None or done)
    t0 = time.perf_counter()
    wm = []
    for i in range(1, k + 1):
        wm += synthesize_sync(table(i), range(5), [f'rot{i}', f'push{i}'])[0]
    wm += synthesize_sync(robot(), range(4), ['left', 'right'])[0] + synthesize_sync(machine(), ['I', 'B'], ['abort'])[0]
    tm = time.perf_counter() - t0
    t0 = time.perf_counter(); ok = G.image(Q0, wm); tv = time.perf_counter() - t0
    row['modular'] = dict(length=len(wm), time_s=tm, image_singleton=ok is not None and len(ok) == 1, check_time_s=tv)
    if k <= 2:
        w = synthesize(G, QS, QNS, forcible, 'inclusion')[0]
        t0 = time.perf_counter(); row['inclusion']['public'] = public_safety(G, w, QS, QNS, obs)[0]
        row['inclusion']['private'] = private_safety(G, w, QS, QNS, obs)[0]; row['inclusion']['verify_time_s'] = time.perf_counter() - t0
        t0 = time.perf_counter(); row['original_ISO'] = is_strong_iso(G, QS, QNS, obs)[0]; row['iso_check_time_s'] = time.perf_counter() - t0
    print('E1', row, flush=True); E1.append(row)
res['E1_cell'] = E1

# E2: random partial automata, Q0 = half of the states, secret = a third of Q0
E2 = []
for n in (8, 16, 24, 32, 48, 64):
    for sig in (2, 3):
        stats = dict(n=n, sigma=sig, samples=0, sync=0, incl=0, len_sync=[], len_incl=[], t_sync=[], t_incl=[], capped=0)
        for _ in range(50):
            ev = [f'e{j}' for j in range(sig)]
            d = {(q, e): R.randrange(n) for q in range(n) for e in ev if R.random() < 0.9}
            G = DFA(range(n), ev, d)
            Q0 = R.sample(range(n), n // 2); QS = set(Q0[:max(1, len(Q0) // 3)]); QNS = set(Q0) - QS
            stats['samples'] += 1
            t0 = time.perf_counter(); w, nodes, done = synthesize(G, QS, QNS, ev, 'sync', max_nodes=CAP); stats['t_sync'].append(time.perf_counter() - t0)
            if w is not None: stats['sync'] += 1; stats['len_sync'].append(len(w))
            t0 = time.perf_counter(); v, nodes2, done2 = synthesize(G, QS, QNS, ev, 'inclusion', max_nodes=CAP); stats['t_incl'].append(time.perf_counter() - t0)
            if v is not None: stats['incl'] += 1; stats['len_incl'].append(len(v))
            if not done or not done2: stats['capped'] += 1
            if w is not None:
                assert v is not None and len(v) <= len(w)
        for key in ('len_sync', 'len_incl', 't_sync', 't_incl'):
            L = stats[key]; stats[key] = (statistics.mean(L) if L else None)
        print('E2', stats, flush=True); E2.append(stats)
res['E2_random'] = E2

# E3: Merge with Cerny automaton (augmentation)
E3 = []
for n in (10, 20, 40, 80, 120, 160, 200):
    ev = ['x', 'y', 'z']
    G = DFA(range(n), ev, {(q, e): R.randrange(n) for q in range(n) for e in ev if R.random() < 0.6})
    t0 = time.perf_counter(); M, pi = merge(G, 0); tm = time.perf_counter() - t0
    w = cerny_word(n)
    t0 = time.perf_counter(); img = M.image(range(n), w); tv = time.perf_counter() - t0
    row = dict(n=n, merge_time_s=tm, word_length=len(w), check_time_s=tv, singleton=(img == frozenset([0])))
    print('E3', row, flush=True); E3.append(row)
res['E3_merge'] = E3
json.dump(res, open('results/scalability.json', 'w'), indent=1)

# figures
fig, ax = plt.subplots(1, 2, figsize=(7.0, 2.3))
ks = [r['states'] for r in E1]
for mode, mk, lab in (('inclusion', 'o-', 'Alg. 1 (inclusion)'), ('sync', 's-', 'Alg. 1 (sync)')):
    xs = [r['states'] for r in E1 if r[mode]['length'] is not None]; ys = [r[mode]['time_s'] for r in E1 if r[mode]['length'] is not None]
    ax[0].loglog(xs, ys, mk, label=lab, ms=3)
ax[0].loglog(ks, [max(r['modular']['time_s'], 1e-6) for r in E1], '^-', label='modular (Thm. 8)', ms=3)
ax[0].set_xlabel('states of the cell'); ax[0].set_ylabel('synthesis time [s]'); ax[0].legend(frameon=False); ax[0].grid(alpha=.3)
ns = [r['n'] for r in E3]
ax[1].loglog(ns, [r['word_length'] for r in E3], 'd-', label=r'$|w|=(n-1)^2$ (Merge)', ms=3)
ax[1].loglog(ns, [r['check_time_s'] for r in E3], 'x-', label=r'time to check $|\delta(Q,w)|=1$ [s]', ms=3)
ax[1].set_xlabel('$n=|Q|$'); ax[1].legend(frameon=False); ax[1].grid(alpha=.3)
plt.tight_layout(); plt.savefig('../figs/scalability.pdf'); print('figure saved')
