"""A simulated WebDAV/S3 account for the own-storage simulation (docs/testing/own-storage-simulation.md).

Explicit state - every file with its bytes and server mtime - plus the misbehaviour real services show, each a knob:

- listing lag (eventual consistency): a new file not listed for a while, a deleted one still listed (a GET of it 404s);
- stale reads after an overwrite: a GET may still return the previous bytes for a while;
- per-request faults: 503/429 with Retry-After, a connection dropped before or AFTER the server applied a write ("did
  my PUT happen?"), a time-out (applied or not), a PUT interrupted half way (a truncated file left), 507 when full;
- clock skew: the server's mtimes are its own clock (sim time + server_skew);
- case-insensitive names (Jianguoyun-like), folders that 404 without their trailing "/" (handled by server.py).

The same object serves the Python model in-process (simstore.SimStorage, driven through model.Client) and real clients
over HTTP (server.py). Deterministic: every random choice comes from the rng it is given.
"""
import hashlib
import random


class Fault(Exception):
    """A request that did not get a normal answer. kind: busy (503/429), drop (no answer), timeout, partial, full.
    applied: whether the server carried the request out anyway (only a write can make that matter)."""

    def __init__(self, kind, status=0, retry_after=None, applied=False, method="", path=""):
        super().__init__("%s %s: %s%s%s" % (method, path, kind, " %d" % status if status else "",
                                             " (applied)" if applied else ""))
        self.kind, self.status, self.retry_after, self.applied = kind, status, retry_after, applied


class Entry:
    __slots__ = ("name", "data", "mtime", "listed_from", "prev", "prev_until")

    def __init__(self, name, data, mtime, listed_from):
        self.name, self.data, self.mtime, self.listed_from = name, data, mtime, listed_from
        self.prev, self.prev_until = None, 0.0


class Clock:
    """Simulation time in seconds (0 = 2026-12-01T00:00:00Z). Actors read it plus their own skew."""
    EPOCH = 1796083200  # 2026-12-01T00:00:00Z

    def __init__(self, t=0.0):
        self.t = float(t)

    def advance(self, seconds):
        self.t += seconds


FAULT_KINDS = ("busy503", "busy429", "drop_before", "drop_after", "timeout", "partial")


class SimStorage:
    """One storage account: keys are paths from the account's root ("Typeleaf Inbox/PC/objects/x.tlm")."""

    def __init__(self, clock=None, rng=None, *, case_insensitive=False, server_skew=0.0, quota=None):
        self.clock = clock or Clock()
        self.rng = rng or random.Random(0)
        self.case_insensitive = case_insensitive
        self.server_skew = server_skew
        self.quota = quota                  # bytes, or None
        self.files = {}                     # key (case-folded if insensitive) -> Entry
        self.ghosts = {}                    # key -> (name, size, mtime, until): deleted, still listed
        self.dirs = set()                   # WebDAV folders made explicitly (MKCOL), as keys ending in "/"
        # knobs
        self.list_lag = 0.0                 # seconds a new file may stay unlisted
        self.ghost_lag = 0.0                # seconds a deleted file may stay listed
        self.stale_lag = 0.0                # seconds a GET after an overwrite may return the old bytes
        self.fault_rate = 0.0               # per request
        self.fault_kinds = list(FAULT_KINDS)
        self.partial_leaves_file = True     # a PUT cut off half way leaves a truncated file (some WebDAV servers)
        self.scheduled = []                 # one-shot faults: (predicate(method, path, who), Fault factory)
        self.log = []                       # (t, who, method, path, outcome)
        self.requests = 0
        self.observers = []                 # called with (who, method, path, outcome) after each request

    # ------------------------------------------------------------------------------------------------- helpers
    def key(self, path):
        return path.lower() if self.case_insensitive else path

    def now(self):
        return self.clock.t + self.server_skew

    def used(self):
        return sum(len(e.data) for e in self.files.values())

    def calm(self):
        """Faults and lag off from now on (what 'faults eventually stop' means); pending lag still runs out."""
        self.fault_rate = 0.0
        self.scheduled.clear()
        self.list_lag = self.ghost_lag = self.stale_lag = 0.0

    def settle(self):
        """Every lag over: listings and reads are exact again."""
        for e in self.files.values():
            e.listed_from = 0.0
            e.prev, e.prev_until = None, 0.0
        self.ghosts.clear()

    def _record(self, who, method, path, outcome):
        self.requests += 1
        self.log.append((round(self.clock.t, 3), who, method, path, outcome))
        if len(self.log) > 4000:
            del self.log[:2000]
        for o in self.observers:
            o(who, method, path, outcome)

    def _fault(self, method, path, who):
        for i, (pred, make) in enumerate(self.scheduled):
            if pred(method, path, who):
                del self.scheduled[i]
                return make(method, path)
        if self.fault_rate and self.rng.random() < self.fault_rate:
            kind = self.rng.choice(self.fault_kinds)
            if kind == "partial" and method != "PUT":
                kind = "drop_before"
            if kind in ("busy503", "busy429"):
                return Fault("busy", 503 if kind == "busy503" else 429,
                             retry_after=self.rng.choice([None, 5, 30, 120]), method=method, path=path)
            if kind == "drop_before":
                return Fault("drop", applied=False, method=method, path=path)
            if kind == "drop_after":
                return Fault("drop", applied=True, method=method, path=path)
            if kind == "timeout":
                return Fault("timeout", applied=self.rng.random() < 0.5, method=method, path=path)
            if kind == "partial":
                return Fault("partial", applied=self.partial_leaves_file, method=method, path=path)
        return None

    def _begin(self, method, path, who):
        f = self._fault(method, path, who)
        if f is not None and not f.applied:
            self._record(who, method, path, f.kind + (" %d" % f.status if f.status else ""))
            raise f
        return f

    def _end(self, f, who, method, path, ok):
        if f is not None:
            self._record(who, method, path, f.kind + " (applied)")
            raise f
        self._record(who, method, path, ok)

    # ------------------------------------------------------------------------------------------------ requests
    def get(self, path, who="?"):
        f = self._begin("GET", path, who)
        e = self.files.get(self.key(path))
        if e is None:
            out = None
        elif e.prev is not None and self.clock.t < e.prev_until and self.rng.random() < 0.5:
            out = e.prev
        else:
            out = e.data
        self._end(f, who, "GET", path, "200" if out is not None else "404")
        return out

    def put(self, path, data, who="?"):
        data = bytes(data)
        if self.quota is not None and self.used() + len(data) - len(self.files.get(self.key(path), Entry("", b"", 0, 0)).data) > self.quota:
            self._record(who, "PUT", path, "507")
            raise Fault("full", 507, method="PUT", path=path)
        f = self._begin("PUT", path, who)
        if f is not None and f.kind == "partial":
            data = data[: len(data) // 2]
        self._write(path, data)
        self._end(f, who, "PUT", path, "201")

    def _write(self, path, data):
        k = self.key(path)
        old = self.files.get(k)
        now = self.clock.t
        if old is None:
            lag = self.rng.uniform(0, self.list_lag) if self.list_lag else 0.0
            self.files[k] = Entry(path if not self.case_insensitive else path, data, self.now(), now + lag)
            self.ghosts.pop(k, None)
        else:
            if self.stale_lag:
                old.prev, old.prev_until = old.data, now + self.rng.uniform(0, self.stale_lag)
            old.data, old.mtime = data, self.now()

    def delete(self, path, who="?"):
        f = self._begin("DELETE", path, who)
        k = self.key(path)
        e = self.files.pop(k, None)
        if e is not None and self.ghost_lag and e.listed_from <= self.clock.t:
            self.ghosts[k] = (e.name, len(e.data), e.mtime, self.clock.t + self.rng.uniform(0, self.ghost_lag))
        self._end(f, who, "DELETE", path, "204" if e is not None else "404")
        return e is not None

    def delete_folder(self, prefix, who="?"):
        """Everything under prefix (ends in "/"): one request (WebDAV DELETE of a collection; S3 a batch, simplified)."""
        f = self._begin("DELETE", prefix, who)
        kp = self.key(prefix)
        for k in [k for k in self.files if k.startswith(kp)]:
            e = self.files.pop(k)
            if self.ghost_lag and e.listed_from <= self.clock.t:
                self.ghosts[k] = (e.name, len(e.data), e.mtime, self.clock.t + self.rng.uniform(0, self.ghost_lag))
        self.dirs = {d for d in self.dirs if not d.startswith(kp)}
        self._end(f, who, "DELETE", prefix, "204")

    def mkcol(self, folder, who="?"):
        f = self._begin("MKCOL", folder, who)
        self.dirs.add(self.key(folder))
        self._end(f, who, "MKCOL", folder, "201")

    def list(self, folder, who="?"):
        """Entries directly under folder (ends in "/" or is ""): [(name, size, mtime, is_dir)] - with the lag."""
        f = self._begin("LIST", folder, who)
        out = self._list(folder)
        self._end(f, who, "LIST", folder, "%d entries" % len(out))
        return out

    def _list(self, folder, exact=False):
        kp = self.key(folder)
        now = self.clock.t
        seen, out = set(), []

        def add(key, name, size, mtime, is_dir=False):
            rest = key[len(kp):]
            if "/" in rest:
                d = rest.split("/", 1)[0]
                if d and d not in seen:
                    seen.add(d)
                    out.append((name[len(folder):].split("/", 1)[0], 0, None, True))
                return
            if rest and rest not in seen:
                seen.add(rest)
                out.append((name[len(folder):], size, mtime, is_dir))

        for k, e in self.files.items():
            if k.startswith(kp) and (exact or e.listed_from <= now):
                add(k, e.name, len(e.data), e.mtime)
        if not exact:
            for k, (name, size, mtime, until) in list(self.ghosts.items()):
                if until <= now:
                    del self.ghosts[k]
                elif k.startswith(kp):
                    add(k, name, size, mtime)
        for d in self.dirs:
            if d.startswith(kp) and d != kp:
                rest = d[len(kp):].split("/", 1)[0]
                if rest and rest not in seen:
                    seen.add(rest)
                    out.append((rest, 0, None, True))
        return sorted(out)

    def exists_dir(self, folder):
        kp = self.key(folder)
        return kp == "" or kp in self.dirs or any(k.startswith(kp) for k in self.files)

    # ---------------------------------------------------------------------------------------------- inspection
    def snapshot(self, prefix=""):
        """The true state (no lag): path -> bytes."""
        kp = self.key(prefix)
        return {e.name: e.data for k, e in self.files.items() if k.startswith(kp)}

    def mtime(self, path):
        e = self.files.get(self.key(path))
        return None if e is None else e.mtime

    def digest(self):
        h = hashlib.sha256()
        for k in sorted(self.files):
            h.update(k.encode() + b"\0" + hashlib.sha256(self.files[k].data).digest())
        return h.hexdigest()[:16]
