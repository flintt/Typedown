"""Runs the own-storage simulation over many seeds and reports each invariant that failed, with the shortest prefix of
the first seed that shows it (docs/testing/own-storage-simulation.md).

    python3 -m Tools.MobileProtocol.sim.run                       # today's PC, 200 seeds x 300 steps
    python3 -m Tools.MobileProtocol.sim.run --policy fixed --seeds 500
    python3 -m Tools.MobileProtocol.sim.run --seed 17 --steps 120 --trace   # one run, its trace
    python3 -m Tools.MobileProtocol.sim.run --matrix               # every policy and world shape (the suite)

Exit status 0 when nothing but the expected codes failed (--expect), 1 otherwise.
"""
import argparse
import collections
import json
import sys
import time

from .model import PcPolicy
from .world import World, INVARIANTS, TOPOLOGIES

POLICIES = {
    # the PC as it is now (2026-12-05, feat/proto-v2-pc): every fix and the second revision (see PcPolicy.current)
    "today": PcPolicy(cleanup_on=("send", "open", "start"), phones_from="listing", version_first=True, v2=True,
                      cleanup_without_phones=True, startover_id_first=True, current=True),
    # the PC before the fixes: clean-up only after a send, phones from the records that open, the version saved after
    # the upload
    "before": PcPolicy(),
    # one change each, to tell which failure each one fixes
    "cleanup-on-open": PcPolicy(cleanup_on=("send", "open", "start")),
    "phones-from-listing": PcPolicy(cleanup_on=("send", "open", "start"), phones_from="listing"),
    "version-first": PcPolicy(cleanup_on=("send", "open", "start"), version_first=True),
    # all three
    "fixed": PcPolicy(cleanup_on=("send", "open", "start"), phones_from="listing", version_first=True,
                      cleanup_without_phones=True, startover_id_first=True),
    # the second revision as specified (to, replaces, recall), with the fixes
    "v2": PcPolicy(cleanup_on=("send", "open", "start"), phones_from="listing", version_first=True, v2=True,
                   cleanup_without_phones=True, startover_id_first=True),
    "v2-today": PcPolicy(v2=True),
}



def one(seed, steps, policy, shape, quiesce=True):
    w = World(seed=seed, policy=POLICIES[policy], topology=shape)
    w.run(steps)
    if quiesce:
        w.quiesce()
    return w


def shortest(seed, steps, policy, shape, code):
    """The fewest steps of this seed (then quiescence) that still show the code: the same seed's prefix replays the
    same choices, so a binary search over the step count finds it."""
    lo, hi = 0, steps
    while lo < hi:
        mid = (lo + hi) // 2
        if code in one(seed, mid, policy, shape).codes:
            hi = mid
        else:
            lo = mid + 1
    return lo


def sweep(policy, shape, seeds, steps, first_seed=0, minimize=True, out=sys.stdout):
    started = time.time()
    first = {}
    counts = collections.Counter()
    totals = collections.Counter()
    for seed in range(first_seed, first_seed + seeds):
        w = one(seed, steps, policy, shape)
        for k, v in w.stats.items():
            totals[k] += v
        for code in w.codes:
            counts[code] += 1
            first.setdefault(code, (seed, next(v for v in w.violations if v.code == code)))
    result = {"policy": policy, "shape": shape, "seeds": seeds, "steps": steps, "seconds": round(time.time() - started, 1),
              "totals": dict(totals), "failures": {}}
    for code in sorted(counts):
        seed, v = first[code]
        entry = {"seeds_failing": counts[code], "first_seed": seed, "example": v.message, "meaning": INVARIANTS.get(code, "")}
        if minimize:
            n = shortest(seed, steps, policy, shape, code)
            w = one(seed, n, policy, shape)
            entry["min_steps"] = n
            entry["trace"] = trace_for(w, code)
        result["failures"][code] = entry
    return result


def trace_for(w, code, before=40):
    """The trace up to the first violation of code (its last lines)."""
    lines = w.trace
    idx = next((i for i, l in enumerate(lines) if ("!!! " + code + ":") in l), len(lines) - 1)
    return lines[max(0, idx - before): idx + 1]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--policy", default="today", choices=sorted(POLICIES))
    ap.add_argument("--shape", "--topology", dest="shape", default="a-1pc-3phones", choices=sorted(TOPOLOGIES))
    ap.add_argument("--seeds", type=int, default=200)
    ap.add_argument("--first-seed", type=int, default=0)
    ap.add_argument("--steps", type=int, default=300)
    ap.add_argument("--seed", type=int)
    ap.add_argument("--trace", action="store_true")
    ap.add_argument("--matrix", action="store_true")
    ap.add_argument("--no-min", action="store_true")
    ap.add_argument("--json")
    ap.add_argument("--expect", default="", help="comma-separated codes that may fail (known)")
    a = ap.parse_args()
    if a.seed is not None:
        w = one(a.seed, a.steps, a.policy, a.shape)
        if a.trace:
            print("\n".join(w.trace))
        print(json.dumps(w.summary(), indent=1))
        for v in w.violations[:30]:
            print(v)
        return 1 if w.codes else 0
    runs = []
    if a.matrix:
        for policy in ("today", "before", "fixed", "v2"):
            for shape in TOPOLOGIES:
                runs.append(sweep(policy, shape, a.seeds, a.steps, a.first_seed, minimize=not a.no_min))
                report(runs[-1])
    else:
        runs.append(sweep(a.policy, a.shape, a.seeds, a.steps, a.first_seed, minimize=not a.no_min))
        report(runs[-1], full=True)
    if a.json:
        with open(a.json, "w") as f:
            json.dump(runs, f, indent=1, ensure_ascii=False)
    expected = set(filter(None, a.expect.split(",")))
    bad = {c for r in runs for c in r["failures"]} - expected
    return 1 if bad else 0


def report(r, full=False):
    t = r["totals"]
    print("== policy %s, topology %s: %d seeds x %d steps, %d requests, %d sends, %d pulls, %d crashes, %d faults (%.0f s)" % (
        r["policy"], r["shape"], r["seeds"], r["steps"], t.get("requests", 0), t.get("sends", 0), t.get("pulls", 0),
        t.get("crashes", 0), t.get("faults", 0), r["seconds"]))
    for code, e in r["failures"].items():
        print("  %-32s %4d seeds  first seed %d%s: %s" % (code, e["seeds_failing"], e["first_seed"],
                                                        " (%d steps)" % e["min_steps"] if "min_steps" in e else "", e["example"]))
        if full and "trace" in e:
            for l in e["trace"][-25:]:
                print("      " + l)
    if not r["failures"]:
        print("  all invariants held")


if __name__ == "__main__":
    sys.exit(main())
