"""The world of the own-storage simulation: one storage account, PCs and phones, a seeded scheduler that interleaves
them request by request (with crashes, faults, time passing), the truth of what was sent, and the invariants
(docs/testing/own-storage-simulation.md) checked after every request and at quiescence.

    w = World(seed=7, policy=PcPolicy.today())
    w.run(steps=300)          # random actions; violations collected in w.violations
    w.quiesce()               # faults stop, everyone settles; liveness and clean-up checked
"""
import json
import random
import zlib

from . import model
from .model import DAY, RETENTION, PARTIAL_AGE, SLOT_AGE, Pc, Phone, PcPolicy, StorageError, Rejected, InboxReplaced, JsonCrash
from .simstore import Clock, SimStorage

ref = model.ref
EXPECTED = (StorageError, Rejected, InboxReplaced, ValueError, KeyError, JsonCrash)


class Violation:
    def __init__(self, code, message, step, t, detail=None):
        self.code, self.message, self.step, self.t, self.detail = code, message, step, t, detail or {}

    def __repr__(self):
        return "[%s] step %d t=%.0f: %s" % (self.code, self.step, self.t, self.message)


# What each code means and where the spec says it (the table in docs/testing/own-storage-simulation.md).
INVARIANTS = {
    "I1-early-delete": "§6.4/§6.5/§4.6: an object deleted before every phone it waits for has it (not replaced, recalled or expired)",
    "I1-ready-tlm-deleted": "§6.5: the .tlm of an object whose marker is there deleted as half-written",
    "I2-acked-object-stays": "§6.5: at quiescence an object every phone acknowledged (or its acks) still there",
    "I2-expired-stays": "§6.5: past its expiry and still there after the PC's clean-up triggers",
    "I2-orphan-ack": "§6.5: an ack of an object or device no longer there, after the clean-up triggers",
    "I2-half-written-stays": "§6.5: a .tlm without marker older than a day left after the clean-up triggers",
    "I2-slot-stays": "§6.5/§8.3: a pairing slot older than 10 minutes left after the clean-up triggers",
    "I3-ack-unkept": "§6.2 4: a phone acknowledged a valid object for it that it did not keep",
    "I3-not-for-me": "§4.6: a phone downloaded an object whose 'to' does not name it",
    "I3-duplicate": "R4/§5.1: a phone shows the same document (PC, path) twice",
    "I3-mixed-inbox": "§4.4 2: a phone kept an object of another inbox under this one",
    "I3-version-reused": "§5.1 version, R26: the PC sent two different contents under one (doc, version)",
    "I4-not-delivered": "§6.2/§6.4: at quiescence a current phone lacks a document sent for it, still in the inbox",
    "I4-stale-content": "R26: at quiescence a phone shows content the PC no longer has for that version",
    "I4-lost": "§6.4: at quiescence a phone lacks a document sent for it, deleted without reason",
    "I4-recalled-still-shown": "§4.3/§4.6/§6.4: at quiescence a phone still shows a recalled version",
    "I6-start-over-unnoticed": "§6.2 1/§6.3: a phone of an inbox started over did not notice",
    "I6-removal-unnoticed": "§6.3: a removed phone did not notice it was removed",
    "I6-stopped-wrongly": "§6.3: a phone took itself for removed (and stopped) though the PC did not remove it",
    "I6-re-registered-after-removal": "§6.3: a phone removed by the PC registered itself again",
    "I7-other-inbox-deleted": "§6.3/§6.5: a PC whose inbox is no longer the folder's deleted objects of the inbox there now",
    "I7-folder-crossed": "§6/7.0: a PC touched a path outside its own folder",
    "I12-unreadable-file-breaks-pc": "§6.3/§4.4: one device marker that does not parse makes the PC's whole send or device list fail",
    "I10-false-phone-gone": "PhoneReading NotePhones: 'removed on the phone' said of a phone still there",
    "I11-false-no-phone": "PhoneReading: the send said 'no phone' (its upload deleted) while a phone was there",
}


class Task:
    def __init__(self, actor, name, gen, ui):
        self.actor, self.name, self.gen, self.ui = actor, name, gen, ui
        self.result = None
        self.error = None


# Named topologies: which PCs (name, folder), which phones (app version, the PCs they pair with), and the actions made
# more likely there. Each runs with the same random interleavings (docs/testing/own-storage-simulation.md, section 3).
TOPOLOGIES = {
    # (a) one PC, three phones
    "a-1pc-3phones": dict(pcs=[("PC-A", "Typeleaf Inbox/PC-A/")], phones=[("new", [0]), ("new", [0]), ("new", [0])]),
    # (b) two PCs, separate folders on one account; each phone paired to both (two inboxes pulled in one pull)
    "b-2pcs-both": dict(pcs=[("PC-A", "Typeleaf Inbox/PC-A/"), ("PC-B", "Typeleaf Inbox/PC-B/")],
                        phones=[("new", [0, 1]), ("new", [0, 1])], weights={"send": 12, "pull": 10}),
    # (c) two PCs, one phone on both, one on PC-A only
    "c-2pcs-one-only": dict(pcs=[("PC-A", "Typeleaf Inbox/PC-A/"), ("PC-B", "Typeleaf Inbox/PC-B/")],
                            phones=[("new", [0, 1]), ("new", [0])]),
    # (d) one PC, two installs (MSIX and exe: StorageInbox.DefaultFolder), a phone on both
    "d-two-installs": dict(pcs=[("HP", "Typeleaf Inbox/HP/"), ("HP", "Typeleaf Inbox/HP (exe)/")],
                           phones=[("new", [0, 1]), ("new", [0])]),
    # (e) misconfiguration: two PCs on the SAME folder; the second's setup takes it over (a start over of it)
    "e-same-folder": dict(pcs=[("PC-A", "Typeleaf Inbox/Shared/"), ("PC-B", "Typeleaf Inbox/Shared/")],
                          phones=[("new", [0]), ("new", [0])], late_pcs=[1], weights={"startover": 1.0, "join": 2.0}),
    # (f) start over and pair again: start overs often, phones re-scan
    "f-startover-repair": dict(pcs=[("PC-A", "Typeleaf Inbox/PC-A/")], phones=[("new", [0]), ("new", [0])],
                               weights={"startover": 1.5, "join": 3.0}),
    # (g) phones on different app versions: one from before 'to' (no features in its record) next to a 0.9.19 one
    "g-mixed-versions": dict(pcs=[("PC-A", "Typeleaf Inbox/PC-A/")], phones=[("old", [0]), ("new", [0])],
                             weights={"update": 0.0, "addphone": 0.0}),
    # (g2) all phones new; an old phone joins later (to-objects already in the inbox)
    "g2-old-phone-later": dict(pcs=[("PC-A", "Typeleaf Inbox/PC-A/")], phones=[("new", [0]), ("new", [0])],
                               late_old_phone=True, weights={"update": 0.0}),
    # storage shapes
    "skew": dict(pcs=[("PC-A", "Typeleaf Inbox/PC-A/")], phones=[("new", [0]), ("new", [0])], skew=True),
    # a case-insensitive server (Jianguoyun-like) and two PCs whose folders differ only by case: one folder after all
    # (the second's setup takes it over, as in e)
    "case-insensitive": dict(pcs=[("hp", "Typeleaf Inbox/hp/"), ("HP", "Typeleaf Inbox/HP/")],
                             phones=[("new", [0]), ("new", [0])], late_pcs=[1], case_insensitive=True,
                             weights={"startover": 1.0, "join": 2.0}),
    "atomic-puts": dict(pcs=[("PC-A", "Typeleaf Inbox/PC-A/")], phones=[("new", [0]), ("new", [0]), ("new", [0])],
                        partial_files=False),
}


class World:
    def __init__(self, seed=0, policy=None, topology="a-1pc-3phones", *, faults=True, lag=True, quiet=True):
        topo = TOPOLOGIES[topology]
        self.topology = topology
        self.topo = topo
        self.seed = seed
        # each topology its own sequence for a seed (zlib.crc32: stable across runs, unlike hash())
        self.rng = random.Random(seed * 1000003 + zlib.crc32(topology.encode()))
        self.clock = Clock(0)
        self.store = SimStorage(self.clock, random.Random(seed * 7919 + 1), case_insensitive=topo.get("case_insensitive", False))
        self.store.partial_leaves_file = topo.get("partial_files", True)
        self.store.observers.append(self.observe)
        self.policy = policy or PcPolicy.today()
        self.allow_faults, self.allow_lag, self.allow_skew = faults, lag, topo.get("skew", False)
        self.weights = dict(topo.get("weights", {}))
        self.late_old_phone = topo.get("late_old_phone", False)
        self.quiet = quiet
        self.step_no = 0
        self.tasks = []
        self.trace = []
        self.violations = []
        self.codes = set()
        self.objects = {}        # oid -> truth
        self.versions = {}       # (pc inbox, doc, version) -> content
        self.removed = {}        # (inbox, device) -> True: removed by the PC, not joined again since
        self.joining = set()     # phones in a join
        self.stats = {"steps": 0, "requests": 0, "sends": 0, "pulls": 0, "crashes": 0, "faults": 0}
        self.pcs = []
        self.phones = []
        self.late_pcs = []
        for i, (name, folder) in enumerate(topo["pcs"]):
            label = name if sum(1 for n, _ in topo["pcs"] if n == name) == 1 else "%s[%d]" % (name, i)
            pc = Pc(self, label, folder, self.policy, skew=self.rng.choice([0, 0, 300, -300, 3 * 3600]) if self.allow_skew else 0)
            pc.machine = name
            self.pcs.append(pc)
            if i in topo.get("late_pcs", []):
                self.late_pcs.append(pc)
            else:
                self.run_now(pc, "setup", pc.setup())
        for kind, pcs in topo["phones"]:
            ph = self.add_phone(old=kind == "old")
            for i in pcs:
                if self.pcs[i].saved is not None:
                    self.run_now(ph, "join", self.join(ph, self.pcs[i]))
        self.stats["requests"] = 0

    # ------------------------------------------------------------------------------------------------ helpers
    def rand(self, n):
        return self.rng.randbytes(n)

    def new_id(self):
        return ref.id_text(self.rand(16))

    def add_phone(self, old=False):
        ph = Phone(self, "phone%d" % (len(self.phones) + 1), features=() if old else ("to",),
                   skew=self.rng.choice([0, 0, 120, -600, 2 * 3600]) if self.allow_skew else 0)
        self.phones.append(ph)
        return ph

    def log(self, text):
        self.trace.append("%5d t=%9.0f %s" % (self.step_no, self.clock.t, text))
        if len(self.trace) > 6000:
            del self.trace[:3000]

    def event(self, kind, **kw):
        self.log("  . %s %s" % (kind, " ".join("%s=%s" % (k, (v[:6] if isinstance(v, str) and len(v) == 26 else v)) for k, v in kw.items())))
        if kind == "pc-removed":
            inbox = self.pc_by_name(kw["pc"]).saved["inbox"]
            self.removed[(inbox, kw["device"])] = True
        if kind == "phone-joined":
            ph = self.phone_by_name(kw["phone"])
            self.removed.pop((kw["inbox"], ph.device), None)

    def violate(self, code, message, **detail):
        v = Violation(code, message, self.step_no, self.clock.t, detail)
        self.violations.append(v)
        first = code not in self.codes
        self.codes.add(code)
        self.log("!!! %s: %s" % (code, message))
        return first

    def pc_by_name(self, name):
        return next(p for p in self.pcs if p.name == name)

    def phone_by_name(self, name):
        return next(p for p in self.phones if p.name == name)

    def folder_inbox(self, folder):
        e = self.store.files.get(self.store.key(folder + "tlm-inbox.json"))
        try:
            return json.loads(e.data)["inbox"] if e else None
        except ValueError:
            return None

    def owner(self, folder):
        """The PC whose inbox the folder holds now (two PCs on one folder: the one that took it last)."""
        k = self.store.key(folder)
        cands = [pc for pc in self.pcs if self.store.key(pc.folder) == k and pc.saved is not None]
        cur = self.folder_inbox(folder)
        for pc in cands:
            if pc.saved["inbox"] == cur:
                return pc
        if self.policy.current:
            # an inbox no PC has (a start over that wrote tlm-inbox.json, then failed): the PC is told the folder holds
            # another inbox and asked to start over; it touches nothing there meanwhile
            return None
        return cands[0] if cands else None

    def pc_of_path(self, path):
        k = self.store.key(path)
        for pc in self.pcs:
            if k.startswith(self.store.key(pc.folder)):
                return self.owner(pc.folder) or pc
        return None

    # ------------------------------------------------------------------------------------------------- truth
    def record_present(self, pc, device):
        """The device's record and marker are in the PC's folder and match (the truth, no lag)."""
        snap_m = self.store.files.get(self.store.key(pc.folder + "devices/%s.json" % device))
        snap_b = self.store.files.get(self.store.key(pc.folder + "devices/%s.tlm" % device))
        if not snap_m or not snap_b:
            return False
        try:
            model.marker_check(snap_m.data, device, snap_b.data)
            ref.open_object(snap_b.data, pc.keys(), ref.id_bytes(pc.saved["inbox"]), ref.id_bytes(device))
            return True
        except Exception:
            return False

    def record_listed(self, pc, device):
        return any(n == device + ".json" for (n, s, m, d) in self.store._list(pc.folder + "devices/"))

    def current_phones(self, pc):
        """Phones that are in the PC's inbox now: their record there (marker at least) and the inbox in their vault,
        not told they are removed."""
        if pc.saved is None:
            return []
        inbox = pc.saved["inbox"]
        out = []
        for ph in self.phones:
            present = self.store.files.get(self.store.key(pc.folder + "devices/%s.json" % ph.device)) is not None
            if present and inbox in ph.vault and not ph.removed_by_pc(inbox):
                out.append(ph)
        return out

    def got(self, ph, o):
        """The phone has this object's content (or newer of the document), or applied the recall."""
        if o["recall"]:
            return ph.library.recalled.get(o["doc"], 0) >= o["version"]
        return ph.library.highest.get(o["doc"], 0) >= o["version"] or ph.library.recalled.get(o["doc"], 0) >= o["version"]

    def ack_present(self, pc, oid, ph):
        return self.store.files.get(self.store.key(pc.folder + "acks/%s.%s.json" % (oid, ph.device))) is not None

    # --------------------------------------------------------------------------------------------- the hooks
    def sending(self, pc, oid, doc, version, content, path, to, recall=False):
        self.objects[oid] = {"pc": pc, "inbox": pc.saved["inbox"], "doc": doc, "version": version, "content": content,
                             "path": path, "to": to, "recall": recall, "eligible": None, "deleted": None, "t": self.clock.t}
        if not recall:
            self.stats["sends"] += 1
            k = (pc.saved["inbox"], doc, version)
            if k in self.versions and self.versions[k] != content:
                self.violate("I3-version-reused", "%s sent %s v%d again with other content (object %s)" % (pc.name, doc[:6], version, oid[:6]))
            self.versions[k] = content
        self.log("  > %s %s %s v%d %s%s" % (pc.name, "recall" if recall else "send", path, version, oid[:6],
                                             " to=" + ",".join(self.phone_of(d) for d in to) if to else ""))

    def phone_of(self, device):
        for ph in self.phones:
            if ph.device == device:
                return ph.name
        return device[:6]

    def uploaded(self, pc, oid):
        pass

    def observe(self, who, method, path, outcome):
        self.stats["requests"] += 1
        applied = outcome.startswith("20") or outcome.endswith("(applied)") or "entries" in outcome
        if not applied and outcome not in ("404",):
            self.stats["faults"] += 1
        pc = self.pc_of_path(path)
        actor_pc = next((p for p in self.pcs if p.name == who), None)
        if actor_pc is not None and not self.store.key(path).startswith(self.store.key(actor_pc.folder)):
            self.violate("I7-folder-crossed", "%s %s %s outside %s" % (who, method, path, actor_pc.folder))
        if pc is None or pc.saved is None:
            return
        rel = path[len(pc.folder):] if self.store.key(path).startswith(self.store.key(pc.folder)) else path
        if method == "DELETE" and applied and rel.startswith("devices/") and rel.endswith(".json"):
            # a device's record gone (removed by the PC, or the phone left): nothing waits for it from now on
            d = rel[8:-5]
            if actor_pc is pc:
                self.removed[(pc.saved["inbox"], d)] = True
            ph = next((p for p in self.phones if p.device == d), None)
            if ph is not None:
                for o in self.objects.values():
                    if o["pc"] is pc and o["eligible"]:
                        o["eligible"].discard(ph.name)
        if method == "DELETE" and applied and rel == "objects/" and actor_pc is pc:
            for o in self.objects.values():
                if o["pc"] is pc and o["deleted"] is None:
                    o["deleted"] = "start-over"
        if method == "PUT" and applied and rel.startswith("objects/") and rel.endswith(".json"):
            oid = rel[8:-5]
            o = self.objects.get(oid)
            if o is not None and o["eligible"] is None:
                eligible, present = set(), set()
                for ph in self.current_phones(pc):
                    if self.record_listed(pc, ph.device):
                        present.add(ph.name)
                        if not o["to"] or ph.device in o["to"]:
                            eligible.add(ph.name)
                o["eligible"] = eligible
                # what the PC could know of when it chose 'to': the phones it listed last (a phone whose record was not
                # listed to it yet joined, as far as it can tell, after)
                o["present"] = {ph.name for ph in self.current_phones(pc) if ph.device in pc.last_listed}
        phone = next((p for p in self.phones if p.name == who), None)
        if phone is not None:
            if method == "GET" and rel.startswith("objects/") and rel.endswith(".tlm") and outcome == "200":
                o = self.objects.get(rel[8:-4])
                if o is not None and o["to"] and phone.device not in o["to"] \
                        and not (self.policy.current and phone.name not in (o.get("present") or ())):
                    # (§4.6, V2-b: a phone the PC had not listed when it wrote the object - an old one that joined after
                    # takes it: documented, the PC no longer offers "to" once it is there - is not the PC's to keep out)
                    self.violate("I3-not-for-me", "%s (features %s) downloaded %s meant for %s" % (
                        phone.name, phone.features or "none", rel[8:14], ",".join(self.phone_of(d) for d in o["to"])))
            if method == "PUT" and applied and rel.startswith("devices/") and rel.endswith(".json") \
                    and (pc.saved["inbox"], phone.device) in self.removed and phone.name not in self.joining \
                    and not self.policy.current:
                # (the PC as it is removes such a record again, §6.3: what counts then is the outcome, I6-removal-unnoticed)
                self.violate("I6-re-registered-after-removal", "%s wrote its record again after %s removed it" % (phone.name, pc.name))

    def deleting(self, pc, oid, why):
        """The PC is about to delete an object (marker first): is that allowed (§6.4, §6.5, §4.6)?"""
        o = self.objects.get(oid)
        self.log("  x %s deletes %s (%s)" % (pc.name, oid[:6], why))
        if o is not None and pc.saved is not None and o["inbox"] != pc.saved["inbox"] and self.owner(pc.folder) is not pc \
                and not (self.policy.current and o["pc"] is pc):
            # (a clean-up begun before its own start over finishing after it deletes that PC's own earlier inbox's
            # objects - which the start over deletes anyway - not another inbox's)
            self.violate("I7-other-inbox-deleted", "%s deleted %s of %s's inbox %s (its own is %s)" % (
                pc.name, oid[:6], o["pc"].name, o["inbox"][:6], pc.saved["inbox"][:6]))
        if o is not None:
            pc = o["pc"]
        if why == "half-written":
            if self.store.files.get(self.store.key(pc.folder + "objects/%s.json" % oid)) is not None:
                self.violate("I1-ready-tlm-deleted", "%s deleted %s.tlm as half-written while its marker is there" % (pc.name, oid[:6]))
            return
        if o is None or o["deleted"] is not None:
            return
        o["deleted"] = why
        if o["eligible"] is None:
            return
        if why in ("expired", "recalled", "failed-send"):
            return
        if self.policy.current and self.folder_inbox(pc.folder) != o["inbox"]:
            return      # the folder was started over meanwhile (another inbox's now): nobody can take the old one
        if why.startswith("replaced:"):
            new = self.objects.get(why.split(":", 1)[1])
            if new is not None and self.store.files.get(self.store.key(pc.folder + "objects/%s.json" % why.split(":", 1)[1])):
                return
        missing = []
        for ph in self.current_phones(pc):
            if ph.name in o["eligible"] and not self.got(ph, o) and not self.ack_present(pc, oid, ph):
                missing.append(ph.name)
        if missing:
            self.violate("I1-early-delete", "%s deleted %s (%s v%d, %s) before %s had it" % (
                pc.name, oid[:6], o["path"], o["version"], why, ",".join(missing)), oid=oid, why=why)

    def phone_opened(self, ph, inbox, oid):
        o = self.objects.get(oid)
        if o is not None and o["inbox"] != inbox:
            self.violate("I3-mixed-inbox", "%s opened %s of inbox %s as %s" % (ph.name, oid[:6], o["inbox"][:6], inbox[:6]))

    def phone_stored(self, ph, inbox, oid, meta):
        self.log("  < %s keeps %s v%d (%s)" % (ph.name, meta.get("path"), meta["version"], oid[:6]))
        ph.library.docs[meta["doc"]]["root"] = ph.vault[inbox]["root"]
        seen = {}
        for doc, d in ph.library.docs.items():
            k = (d.get("root"), d.get("from"), d.get("path"))
            if k in seen:
                self.violate("I3-duplicate", "%s shows %s from %s (%s) twice (documents %s and %s)" % (ph.name, k[2], k[1], k[0], seen[k][:6], doc[:6]))
            seen[k] = doc

    def phone_acking(self, ph, inbox, oid, why):
        self.log("  a %s acks %s (%s)" % (ph.name, oid[:6], why))
        if why == "refused":
            o = self.objects.get(oid)
            if o is not None and o["inbox"] == inbox:
                self.violate("I3-ack-unkept", "%s refused and acknowledged %s (%s v%d), a valid object for it" % (
                    ph.name, oid[:6], o["path"], o["version"]))

    def phone_gone_notice(self, pc, gone):
        for d in gone:
            ph = next((p for p in self.phones if p.device == d), None)
            # listed by the PC itself, the phone still in the inbox: dropped only because its record did not open then
            if ph is not None and d in pc.last_listed and pc.saved["inbox"] in ph.vault and not ph.removed_by_pc(pc.saved["inbox"]) \
                    and (pc.saved["inbox"], d) not in self.removed:
                self.violate("I10-false-phone-gone", "%s said %s was removed on the phone; it was not" % (pc.name, ph.name))

    def no_phone_said(self, pc):
        there = [ph.name for ph in self.current_phones(pc) if ph.device in pc.last_listed]
        if there:
            self.violate("I11-false-no-phone", "%s said 'no phone' (its upload deleted) with %s in the inbox" % (pc.name, ",".join(there)))

    # --------------------------------------------------------------------------------------------- the tasks
    def spawn(self, actor, name, gen, ui=False):
        t = Task(actor, name, gen, ui)
        self.tasks.append(t)
        return t

    def busy(self, actor, ui=True):
        return any(t.actor is actor and (t.ui or not ui) for t in self.tasks)

    def advance(self, task):
        """One step of a task: to its next request or local point. False when it is done."""
        try:
            point = next(task.gen)
            if point[0] == "wait":
                pass
            return True
        except StopIteration as s:
            task.result = s.value
            self.tasks.remove(task)
            if task.name in ("send", "recall") or task.result not in (None, "done"):
                self.log("  = %s %s -> %s" % (task.actor.name, task.name, task.result))
            if task.name == "join" and isinstance(task.actor, Phone):
                self.joining.discard(task.actor.name)
            return False
        except EXPECTED as e:
            task.error = e
            self.tasks.remove(task)
            if isinstance(e, JsonCrash):
                self.violate("I12-unreadable-file-breaks-pc", "%s %s failed on a file that does not parse: %s" % (task.actor.name, task.name, e))
            self.log("  = %s %s failed: %s" % (task.actor.name, task.name, str(e)[:100]))
            if task.name == "join" and isinstance(task.actor, Phone):
                self.joining.discard(task.actor.name)
            return False

    def run_now(self, actor, name, gen):
        t = self.spawn(actor, name, gen, ui=True)
        n = 0
        while t in self.tasks:
            self.advance(t)
            n += 1
            if n > 5000:
                self.clock.advance(2)
        return t

    def crash(self, actor):
        killed = [t for t in self.tasks if t.actor is actor]
        for t in killed:
            self.tasks.remove(t)
            t.gen.close()
        actor.restart()
        self.joining.discard(actor.name)
        self.stats["crashes"] += 1
        self.log("CRASH %s (%s)" % (actor.name, ", ".join(t.name for t in killed)))

    # ----------------------------------------------------------------------------------------- the actions
    def join(self, ph, pc):
        self.joining.add(ph.name)
        pc.codes_up += 1                 # the PC shows its QR code meanwhile
        try:
            r = yield from ph.join(pc.qr())
        finally:
            pc.codes_up -= 1
        self.joining.discard(ph.name)
        return r

    def pair_code(self, ph, pc):
        slot = "".join(self.rng.choice("ABCDEFGHJKLMNPQRSTUVWXYZ") for _ in range(3))
        self.spawn(pc, "pair", pc.pair_by_code(slot), ui=True)
        self.joining.add(ph.name)
        self.spawn(ph, "join", ph.pair_by_code(slot, pc.folder), ui=True)

    def choose_to(self, pc):
        """v2: the PC offers ticking phones only when every phone's record says it reads 'to' (§4.6)."""
        if not self.policy.v2 or pc.saved is None:
            return None
        # what the PC read last from the records (as its dialog would show them), not the truth
        phones = [d for d in pc.last_devices if d["kind"] == "phone"]
        if not phones or any("to" not in (d.get("features") or []) for d in phones) or self.rng.random() < 0.4:
            return None
        if self.policy.current and not pc.reads_to_everywhere():
            return None     # V2-a: a listed phone whose record does not open counts as not reading 'to'
        k = self.rng.randint(1, len(phones))
        return ref.normalize_recipients([d["device"] for d in self.rng.sample(phones, k)])

    def act(self):
        """One random action (or a few steps of the running tasks)."""
        r = self.rng
        self.step_no += 1
        self.stats["steps"] += 1
        choices = [("advance", 30), ("send", 8), ("pull", 9), ("time", 5), ("open", 2), ("join", 1.2), ("pair", 0.5),
                   ("remove", 0.7), ("leave", 0.3), ("rename", 0.8), ("update", 0.3), ("startover", 0.25),
                   ("crash", 1.0), ("faults", 1.0), ("dormant", 0.1), ("addphone", 0.4)]
        if self.policy.recall:
            choices.append(("recall", 0.6))
        choices = [(what, self.weights.get(what, wt)) for what, wt in choices]
        total = sum(w for _, w in choices)
        x = r.uniform(0, total)
        for what, w in choices:
            x -= w
            if x <= 0:
                break
        getattr(self, "do_" + what)()

    def do_advance(self):
        for _ in range(self.rng.randint(1, 6)):
            if not self.tasks:
                return
            self.advance(self.rng.choice(self.tasks))

    def do_send(self):
        pc = self.rng.choice(self.pcs)
        if pc.saved is None or self.busy(pc):
            return
        path = self.rng.choice(["D:\\Notes\\a.md", "D:\\Notes\\b.md", "D:\\Notes\\c.md"])
        content = "text %d" % self.rng.randint(0, 10 ** 6)
        self.log("%s send %s" % (pc.name, path))
        self.spawn(pc, "send", pc.send(path, content, self.choose_to(pc)), ui=True)

    def do_recall(self):
        pc = self.rng.choice(self.pcs)
        if pc.saved is None or self.busy(pc) or not pc.saved["docs"]:
            return
        path = self.rng.choice(sorted(pc.saved["docs"]))
        self.log("%s recall %s" % (pc.name, path))
        self.spawn(pc, "recall", pc.recall(path), ui=True)

    def do_pull(self):
        ph = self.rng.choice(self.phones)
        if ph.dormant or self.busy(ph):
            return
        self.stats["pulls"] += 1
        self.log("%s pull" % ph.name)
        self.spawn(ph, "pull", ph.pull(), ui=True)

    def do_time(self):
        dt = self.rng.choice([1, 5, 30, 61, 61, 600, 700, 3600, DAY / 2, 1.1 * DAY, 2 * DAY] + ([31 * DAY] if self.rng.random() < 0.05 else []))
        self.clock.advance(dt)
        self.log("time +%ds" % dt)

    def do_open(self):
        pc = self.rng.choice(self.pcs)
        if pc.saved is None or self.busy(pc):
            return
        self.log("%s open dialog" % pc.name)
        self.spawn(pc, "open", pc.open_dialog(), ui=True)

    def do_join(self):
        ph = self.rng.choice(self.phones)
        pc = self.rng.choice(self.pcs)
        if ph.dormant or self.busy(ph) or pc.saved is None or (pc.saved["inbox"] in ph.vault and not ph.removed_by_pc(pc.saved["inbox"])):
            return
        self.log("%s scans %s's QR code" % (ph.name, pc.name))
        self.spawn(ph, "join", self.join(ph, pc), ui=True)

    def do_pair(self):
        ph = self.rng.choice(self.phones)
        pc = self.rng.choice(self.pcs)
        if ph.dormant or self.busy(ph) or self.busy(pc) or pc.saved is None:
            return
        self.log("%s pairs by code with %s" % (ph.name, pc.name))
        self.pair_code(ph, pc)

    def do_addphone(self):
        if len(self.phones) >= 6:
            return
        ph = self.add_phone(old=self.late_old_phone or self.rng.random() < 0.2)
        pc = self.rng.choice(self.pcs)
        if pc.saved is None:
            return
        self.log("new %s (%s) scans %s's QR code" % (ph.name, "old app" if not ph.features else "0.9.19", pc.name))
        self.spawn(ph, "join", self.join(ph, pc), ui=True)

    def do_remove(self):
        pc = self.rng.choice(self.pcs)
        if pc.saved is None or self.busy(pc):
            return
        # the phones its dialog lists (the records it opened last), not the truth
        listed = {d["device"] for d in pc.last_devices if d["kind"] == "phone"}
        phones = [ph for ph in self.phones if ph.device in listed]
        if not phones:
            return
        ph = self.rng.choice(phones)
        self.log("%s removes %s" % (pc.name, ph.name))
        self.spawn(pc, "remove", pc.remove_phone(ph.device), ui=True)

    def do_leave(self):
        ph = self.rng.choice(self.phones)
        if self.busy(ph) or not ph.vault:
            return
        inbox = self.rng.choice(sorted(ph.vault))
        self.log("%s removes the PC of inbox %s" % (ph.name, inbox[:6]))
        self.spawn(ph, "leave", ph.leave(inbox), ui=True)

    def do_rename(self):
        ph = self.rng.choice(self.phones)
        ph.display = ph.name + "-" + str(self.rng.randint(1, 99))
        self.log("%s renamed to %s" % (ph.name, ph.display))

    def do_update(self):
        olds = [ph for ph in self.phones if not ph.features]
        if olds:
            ph = self.rng.choice(olds)
            ph.features = ["to"]
            self.log("%s app updated (features to)" % ph.name)

    def do_startover(self):
        pc = self.rng.choice(self.pcs)
        if self.busy(pc):
            return
        self.log("%s starts over" % pc.name)
        self.spawn(pc, "startover", pc.setup(), ui=True)

    def do_crash(self):
        actors = sorted({t.actor.name for t in self.tasks})
        if not actors:
            return
        name = self.rng.choice(actors)
        actor = next(a for a in self.pcs + self.phones if a.name == name)
        self.crash(actor)
        if isinstance(actor, Pc) and "start" in self.policy.cleanup_on and actor.saved:
            self.spawn(actor, "open", actor.open_dialog(), ui=True)

    def do_faults(self):
        s = self.store
        if self.allow_faults:
            s.fault_rate = self.rng.choice([0, 0, 0.03, 0.1, 0.25])
        if self.allow_lag:
            s.list_lag = self.rng.choice([0, 0, 5, 60, 600])
            s.ghost_lag = self.rng.choice([0, 0, 5, 60, 600])
            s.stale_lag = self.rng.choice([0, 0, 5, 60])
        self.log("storage: faults %.2f, lag %s/%s, stale %s" % (s.fault_rate, s.list_lag, s.ghost_lag, s.stale_lag))

    def do_dormant(self):
        ph = self.rng.choice(self.phones)
        if not ph.dormant:
            ph.dormant = True
            self.crash(ph)
            self.log("%s never comes back" % ph.name)

    def run(self, steps):
        for _ in range(steps):
            self.act()

    # ------------------------------------------------------------------------------------------- quiescence
    def drain(self, limit=20000):
        n = 0
        while self.tasks and n < limit:
            self.advance(self.tasks[n % len(self.tasks)] if self.tasks else None)
            n += 1
            if n % 50 == 0:
                self.clock.advance(2)

    def settle_round(self):
        """Every phone that comes back pulls (twice, a minute apart: removal is noticed so); the PCs do what triggers
        their clean-up (policy); all of it run to the end."""
        for _ in range(2):
            self.clock.advance(61)
            for ph in self.phones:
                if not ph.dormant:
                    self.run_now(ph, "pull", ph.pull())
        for pc in self.pcs:
            if pc.saved is None:
                continue
            if "open" in self.policy.cleanup_on or "start" in self.policy.cleanup_on:
                self.run_now(pc, "open", pc.open_dialog())
            self.drain()
        for ph in self.phones:
            if not ph.dormant:
                self.run_now(ph, "pull", ph.pull())

    def quiesce(self):
        """Faults stop, lag runs out, everyone settles; then liveness and clean-up checked, and again 31 days later."""
        self.step_no += 1
        self.log("--- quiescence")
        self.store.calm()
        self.drain()
        self.store.settle()
        for _ in range(2):
            self.settle_round()
        self.check_quiet(after_expiry=False)
        self.clock.advance(31 * DAY)
        self.log("--- 31 days later")
        self.settle_round()
        self.check_quiet(after_expiry=True)

    def check_quiet(self, after_expiry):
        for pc in self.pcs:
            if pc.saved is None or self.owner(pc.folder) is not pc:
                continue
            snap = self.store.snapshot(pc.folder)
            rel = {p[len(pc.folder):]: d for p, d in snap.items()}
            inbox = pc.saved["inbox"]
            devices = {p[8:-5] for p in rel if p.startswith("devices/") and p.endswith(".json")}
            markers = {p[8:-5] for p in rel if p.startswith("objects/") and p.endswith(".json")}
            contents = {p[8:-4] for p in rel if p.startswith("objects/") and p.endswith(".tlm")}
            current = self.current_phones(pc)
            for oid in sorted(markers):
                o = self.objects.get(oid)
                try:
                    m = json.loads(rel["objects/%s.json" % oid])
                except ValueError:
                    m = {}
                to = m.get("to")
                waiting = [ph for ph in current if not to or ph.device in to]
                phone_devices = {d for d in devices if d != pc.saved["pc"]}
                waiting_ids = (set(to) & phone_devices) if to else phone_devices
                acked = {d for d in waiting_ids if ("acks/%s.%s.json" % (oid, d)) in rel}
                if waiting_ids and acked == waiting_ids:
                    code = "I2-acked-object-stays"
                    self.violate(code, "%s: %s (%s v%s) acknowledged by every phone (%s) and still there" % (
                        pc.name, oid[:6], o and o["path"], o and o["version"], ",".join(self.phone_of(d) for d in sorted(acked))))
                if after_expiry and "expires" in m and model.parse_time(m["expires"]) < pc.now():
                    self.violate("I2-expired-stays", "%s: %s past its expiry and still there" % (pc.name, oid[:6]))
                del waiting
            for p in rel:
                if p.startswith("acks/"):
                    a = ref.parse_ack_name(p[5:])
                    if a and (a[0] not in markers and a[0] not in contents or a[1] not in devices):
                        self.violate("I2-orphan-ack", "%s: %s left (object or device gone)" % (pc.name, p))
            for oid in contents - markers:
                mt = self.store.mtime(pc.folder + "objects/%s.tlm" % oid)
                if pc.now() - mt > PARTIAL_AGE:
                    self.violate("I2-half-written-stays", "%s: objects/%s.tlm without marker, %.1f days old" % (pc.name, oid[:6], (pc.now() - mt) / DAY))
            slots = {}
            for p in rel:
                if p.startswith("pair/") and p.count("/") >= 2:
                    mt = self.store.mtime(pc.folder + p)
                    slot = p.split("/")[1]
                    slots[slot] = max(slots.get(slot, -1e18), mt if mt is not None else -1e18)
            for slot, newest in slots.items():
                if pc.now() - newest > SLOT_AGE:
                    self.violate("I2-slot-stays", "%s: pair/%s/ left, its newest file %.0f min old" % (pc.name, slot, (pc.now() - newest) / 60))
            # liveness, phones
            for ph in current:
                if ph.dormant:
                    continue
                for oid, o in self.objects.items():
                    if o["pc"] is not pc or o["inbox"] != inbox or not o["eligible"] or ph.name not in o["eligible"]:
                        continue
                    if self.got(ph, o):
                        continue
                    if o["recall"]:
                        if oid in markers:
                            self.violate("I4-not-delivered", "%s lacks the recall %s" % (ph.name, oid[:6]))
                        continue
                    if pc.saved["docs"].get(o["path"], {}).get("recalled", 0) >= o["version"]:
                        continue
                    if oid in markers:
                        try:
                            readable = isinstance(json.loads(rel["objects/%s.json" % oid]), dict)
                        except ValueError:
                            readable = False
                        if not readable and self.policy.current:
                            # a marker cut off by a send that failed (the user was told) and whose clean-up of it failed
                            # too: no phone can read it; it expires by its file's time (G3)
                            continue
                        self.violate("I4-not-delivered", "%s lacks %s v%d (%s), still in the inbox" % (ph.name, o["path"], o["version"], oid[:6]))
                    elif o["deleted"] in (None, "acknowledged", "no-phone", "half-written") and not after_expiry:
                        # deleted for no reason the spec gives: I1 said so when it happened; liveness lost here too
                        newer = [x for x in self.objects.values() if x["doc"] == o["doc"] and x["version"] > o["version"] and not x["recall"]]
                        if not any(self.got(ph, x) for x in newer):
                            self.violate("I4-lost", "%s never got %s v%d (%s, deleted: %s)" % (ph.name, o["path"], o["version"], oid[:6], o["deleted"]))
                for doc, d in ph.library.docs.items():
                    k = (d["inbox"], doc, d["version"])
                    if k in self.versions and d["inbox"] == inbox:
                        # the PC's last content for this version vs what the phone shows
                        latest = [x for x in self.objects.values() if x["inbox"] == inbox and x["doc"] == doc and x["version"] == d["version"] and not x["recall"]]
                        if latest and latest[-1]["content"] != d["content"]:
                            self.violate("I4-stale-content", "%s shows %s v%d with content the PC replaced under the same version" % (ph.name, d["path"], d["version"]))
                    r = pc.saved["docs"].get(d.get("path"), {})
                    if d["inbox"] == inbox and r.get("doc") == doc and r.get("recalled", 0) >= d["version"]:
                        self.violate("I4-recalled-still-shown", "%s still shows %s v%d, recalled up to %d" % (ph.name, d["path"], d["version"], r["recalled"]))
        # phones of an inbox started over, or removed
        for ph in self.phones:
            if ph.dormant:
                continue
            for inbox, v in ph.vault.items():
                pc = self.owner(v["root"])
                if pc is None or pc.saved is None:
                    continue
                if pc.saved["inbox"] != inbox and not ph.removed_by_pc(inbox):
                    self.violate("I6-start-over-unnoticed", "%s still takes %s's old inbox %s" % (ph.name, pc.name, inbox[:6]))
                if (inbox, ph.device) in self.removed and not ph.removed_by_pc(inbox) and pc.saved["inbox"] == inbox:
                    self.violate("I6-removal-unnoticed", "%s does not know %s removed it" % (ph.name, pc.name))
                if ph.gone.get(inbox) is True and pc.saved["inbox"] == inbox and (inbox, ph.device) not in self.removed:
                    self.violate("I6-stopped-wrongly", "%s stopped taking %s's inbox as removed; the PC did not remove it" % (ph.name, pc.name))

    def summary(self):
        return {"seed": self.seed, "violations": sorted(self.codes), "stats": dict(self.stats)}
