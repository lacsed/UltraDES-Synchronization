"""Manufacturing cell used in the case study and in the scalability experiment."""
from resetopacity import DFA, parallel, flatten

def table(i=1, n=5):
    """Rotary indexing table; state = position of the tagged pallet (0 = pusher station)."""
    rot, push, scan = f'rot{i}', f'push{i}', f'scan{i}'
    d = {}
    for m in range(n):
        d[(m, rot)] = (m + 1) % n             # indexing move (permutation)
        d[(m, push)] = 1 if m == 0 else m     # pusher at station 0 transfers the pallet to slot 1
    d[(1, scan)] = 1                          # RFID reader at slot 1 (sensor event)
    ev = [rot, push, scan]
    if i == 1:
        d[(1, 'grip')] = 1                    # robot picks the part from the pallet at slot 1
        ev.append('grip')
    return DFA(range(n), ev, d)

def robot(p=4):
    """Gantry robot on a linear axis with mechanical end stops."""
    d = {}
    for x in range(p):
        d[(x, 'left')] = max(x - 1, 0)
        d[(x, 'right')] = min(x + 1, p - 1)
    d[(0, 'grip')] = 0
    d[(p - 1, 'drop')] = p - 1
    return DFA(range(p), ['left', 'right', 'grip', 'drop'], d)

def buffer(cap=3):
    d = {}
    for b in range(cap + 1):
        if b < cap: d[(b, 'drop')] = b + 1
        if b > 0: d[(b, 'take')] = b - 1
    return DFA(range(cap + 1), ['drop', 'take'], d)

def machine():
    I, B, D = 'I', 'B', 'D'
    d = {(I, 'take'): B, (B, 'finish'): I, (B, 'fail'): D, (D, 'repair'): I,
         (I, 'abort'): I, (B, 'abort'): I, (D, 'abort'): D}
    return DFA([I, B, D], ['take', 'finish', 'fail', 'repair', 'abort'], d)

def flat(G):
    """Rename product states to flat tuples."""
    m = {q: flatten(q) for q in G.states}
    return DFA([m[q] for q in G.states], G.events, {(m[q], e): m[r] for (q, e), r in G.delta.items()})

def cell(k=1, n=5):
    """k tables || robot || buffer || machine. State = (t_1..t_k, robot, buffer, machine)."""
    G = table(1, n)
    for i in range(2, k + 1):
        G = flat(parallel(G, table(i, n)))
    G = flat(parallel(G, robot()))
    G = flat(parallel(G, buffer()))
    G = flat(parallel(G, machine()))
    return G

def cell_sets(G, k=1, n=5, secret_pos=2):
    Q0 = [q for q in G.states if q[k + 1] == 0 and q[k + 2] in ('I', 'B')]
    QS = [q for q in Q0 if q[0] == secret_pos]
    QNS = [q for q in Q0 if q[0] != secret_pos]
    return Q0, QS, QNS

def cell_events(k=1):
    forcible = []
    for i in range(1, k + 1):
        forcible += [f'rot{i}', f'push{i}']
    forcible += ['left', 'right', 'abort']
    unobs = {'abort'}
    return forcible, unobs
