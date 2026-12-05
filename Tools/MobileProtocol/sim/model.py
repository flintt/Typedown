"""Actors of the own-storage simulation: the PC (a faithful model of Dev/Typedown.MobileProtocol/StorageInbox.cs and of
WHEN Dev/Typedown/Mobile/PhoneReading(.OwnStorage).cs calls it) and the phones (OwnInbox.kt/StorageClient.kt and the
own-storage half of Sync.kt and Library.kt of Typeleaf Markdown 0.9.19), with their persisted and in-memory state.

Every operation is a generator that yields before each storage request and at the local steps where a crash matters,
so the scheduler (world.py) can interleave actors request by request and crash any of them at any point: a crash drops
the generator and the actor's in-memory state; what it had saved stays.

The objects are real: sealed and opened with reference.py (AES-GCM, HKDF), markers byte for byte as the protocol says.
A package's plaintext is a small JSON (doc, version, content) rather than the ZIP of §5: the ZIP is not what this
simulation is about.
"""
import copy
import hashlib
import json
import os
import sys
import types

from .simstore import Clock, Fault

# reference.py imports argon2 for the QR code's lock, which the simulation does not use: a stand-in when it is missing.
try:
    import argon2  # noqa: F401
except ImportError:
    m = types.ModuleType("argon2")
    m.low_level = types.ModuleType("argon2.low_level")
    m.low_level.Type = type("Type", (), {"ID": 2})
    m.low_level.hash_secret_raw = lambda *a, **k: (_ for _ in ()).throw(RuntimeError("argon2 not installed"))
    sys.modules["argon2"] = m
    sys.modules["argon2.low_level"] = m.low_level
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import reference as ref  # noqa: E402

DAY = 86400.0
RETENTION = 30 * DAY
PARTIAL_AGE = 1 * DAY
SLOT_AGE = 600.0


def rfc3339(t):
    import datetime
    return datetime.datetime.fromtimestamp(Clock.EPOCH + int(t), datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def parse_time(s):
    import datetime
    return datetime.datetime.strptime(s, "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=datetime.timezone.utc).timestamp() - Clock.EPOCH


class StorageError(Exception):
    """What the clients throw (C# StorageException, Kotlin StorageException/StorageUnreachable)."""

    def __init__(self, kind, msg=""):
        super().__init__("%s %s" % (kind, msg))
        self.kind = kind


class Rejected(Exception):
    """ProtocolRejectedException / ProtocolRejected (kind for the phone: REFUSED, MARKER, NO_KEY, NOT_FOR_ME)."""

    def __init__(self, kind, msg=""):
        super().__init__("%s %s" % (kind, msg))
        self.kind = kind


class InboxReplaced(Exception):
    pass


class JsonCrash(Exception):
    """C# ReadyMarker.Check's JSON parser throwing (a System.Text.Json.JsonException), which StorageInbox.Devices does
    not catch: what the PC does with a marker that does not parse."""


# ------------------------------------------------------------------------------------------------------- the clients

class Client:
    """A client of one inbox root. flavour "pc": C# StorageClient.SendAsync (503/429 back-off shared by the process -
    Retry-After clamped to 5 s..1 h, 60 s without; a request with no answer sent once more, every method being
    idempotent for it, PUT included). flavour "phone": Kotlin StorageClient (holds the same way, 1 s..1 h; a failed
    request repeated once only if it was on a reused connection and is GET/HEAD/PROPFIND/DELETE/MKCOL - never a PUT)."""

    def __init__(self, actor, root, flavour):
        self.actor, self.root, self.flavour = actor, root, flavour

    @property
    def store(self):
        return self.actor.world.store

    def _call(self, method, path, *args):
        a = self.actor
        yield ("req", method, path)
        now = a.mono()
        if a.hold_until > now:
            raise StorageError("busy", "held")
        fn = {"GET": self.store.get, "PUT": self.store.put, "DELETE": self.store.delete, "LIST": self.store.list,
              "DELFOLDER": self.store.delete_folder, "MKCOL": self.store.mkcol}[method]
        for attempt in (0, 1):
            try:
                return fn(self.root + path, *args, a.name) if args else fn(self.root + path, a.name)
            except Fault as f:
                if f.kind == "busy":
                    ra = f.retry_after if f.retry_after is not None else 60
                    lo = 5 if self.flavour == "pc" else 1
                    a.hold_until = max(a.hold_until, a.mono() + min(max(ra, lo), 3600))
                    raise StorageError("busy", str(f))
                if f.kind == "full":
                    raise StorageError("full", str(f))
                retry = attempt == 0 and (self.flavour == "pc" or (method in ("GET", "DELETE", "LIST", "MKCOL", "DELFOLDER")
                                                                    and a.world.rng.random() < 0.5))
                if not retry:
                    raise StorageError("unreachable", str(f))
                yield ("retry", method, path)

    def get(self, path):
        return (yield from self._call("GET", path))

    def put(self, path, data):
        return (yield from self._call("PUT", path, data))

    def delete(self, path):
        return (yield from self._call("DELETE", path))

    def list(self, folder):
        return (yield from self._call("LIST", folder))

    def delete_folder(self, folder):
        return (yield from self._call("DELFOLDER", folder))

    def mkcol(self, folder):
        return (yield from self._call("MKCOL", folder))


def marker_check(marker_bytes, object_id, blob, pc=False):
    """ReadyMarker.Check / ObjectCodec.checkMarker: the marker names the object, size and SHA-256 match. pc: as C# does
    it - a marker that is not JSON throws the parser's own exception (JsonCrash), not a ProtocolRejectedException."""
    try:
        m = json.loads(marker_bytes)
    except Exception:
        if pc:
            raise JsonCrash("marker of %s does not parse" % object_id[:6])
        raise Rejected("MARKER", "not JSON")
    if m.get("id") != object_id:
        raise Rejected("REFUSED", "marker of another object")
    if m.get("size") != len(blob) or m.get("sha256") != hashlib.sha256(blob).hexdigest():
        raise Rejected("MARKER", "size or hash")
    return m


def is_id(s):
    try:
        return ref.id_text(ref.id_bytes(s)) == s
    except Exception:
        return False


def split_name(name):
    """objects/devices file name -> (id, ext) as StorageInbox.FileName(), or None."""
    if "." not in name:
        return None
    i, ext = name.split(".", 1)
    return (i, ext) if ext in ("tlm", "json") and len(i) == 26 and is_id(i) else None


def split_ack(name):
    p = ref.parse_ack_name(name)
    return p


# ------------------------------------------------------------------------------------------------------------ the PC

class PcPolicy:
    """What the PC does, as today's code (all defaults) or with one change, to see what each change fixes.

    cleanup_on: when the clean-up of §6.5 runs - today only after a send ("send"); "open" adds the Phone reading
    dialog / device list, "start" the app's start.
    phones_from: "records" (today: the phones whose records were read and opened) or "listing" (every listed device
    id but the PC's own - an unreadable record still counts as a phone).
    version_first: False (today: the document's version is saved after the upload, a failure in between reuses the
    number) or True (saved before).
    v2: the second revision on the PC (to, replaces, recall); today the PC has none of it.
    """

    def __init__(self, cleanup_on=("send",), phones_from="records", version_first=False, v2=False, recall=False,
                 cleanup_without_phones=False, startover_id_first=False, current=False):
        # current: the PC as it is now (2026-12-05, feat/proto-v2-pc): besides the fixes above, every clean-up reads
        # tlm-inbox.json first and leaves another inbox's folder alone; a marker that does not parse expires by its file's
        # time + 30 days (G3); a ".tlm" without a listed marker has its marker looked for before it goes (G5); the
        # documents' ids and versions go on over a start over (G4); "to" only while every listed phone's record opens
        # and says "to", checked again before the send (V2-a, V2-b); a recall to the union of the lists (V2-c).
        self.current = current
        self.cleanup_on = tuple(cleanup_on)
        self.cleanup_without_phones = cleanup_without_phones
        self.startover_id_first = startover_id_first
        self.phones_from = phones_from
        self.version_first = version_first
        self.v2 = v2
        # the PC as it is has no recall (no UI yet): "current" sends none
        self.recall = (recall or v2) and not current

    @classmethod
    def today(cls):
        return cls()

    def describe(self):
        return "cleanup_on=%s phones_from=%s version_first=%s v2=%s without_phones=%s id_first=%s" % (
            "+".join(self.cleanup_on), self.phones_from, self.version_first, self.v2, self.cleanup_without_phones,
            self.startover_id_first)


class Pc:
    """A PC with an inbox in its own folder. saved: the state file and the credential locker (survive a crash)."""

    def __init__(self, world, name, folder, policy, skew=0.0):
        self.world, self.name, self.folder, self.policy, self.skew = world, name, folder, policy, skew
        self.machine = name
        self.last_devices = []
        self.last_unreadable = set()
        self.saved = None          # {"inbox", "pc", "kid", "key"(hex), "docs": {path: {...}}, "phones": [...]}
        self.restart()

    # in memory only
    def restart(self):
        self.hold_until = -1e18
        self.codes_up = 0           # QR codes / pairing codes shown now (memory only)
        self.active_slots = set()
        self.notices = []
        self.last_listed = set()

    def now(self):
        return self.world.clock.t + self.skew

    def mono(self):
        return self.world.clock.t

    def client(self):
        return Client(self, self.folder, "pc")

    def keys(self):
        s = self.saved
        return {ref.id_bytes(s["kid"]): bytes.fromhex(s["key"])}

    def save(self, fn):
        s = copy.deepcopy(self.saved)
        fn(s)
        self.saved = s

    # ------------------------------------------------------------------------- StorageInbox (C#), request by request
    def create(self, inbox):
        """StorageInbox.Create: the folder emptied, tlm-inbox.json written."""
        c = self.client()
        if self.policy.startover_id_first:
            yield from c.put("tlm-inbox.json", ref.inbox_file(inbox, rfc3339(self.now())))
        for f in ("objects/", "devices/", "acks/", "pair/"):
            yield from c.delete_folder(f)
        if not self.policy.startover_id_first:
            yield from c.put("tlm-inbox.json", ref.inbox_file(inbox, rfc3339(self.now())))
        if self.policy.current:
            try:
                yield from c.mkcol("acks/")       # a phone's first ack one PUT (2026-12-06)
            except StorageError:
                pass

    def write_device(self, inbox, device, kid, key):
        c = self.client()
        body = ref.compact_json({"v": 1, "device": device, "kind": "pc", "name": self.name, "added": rfc3339(self.now())})
        blob = ref.seal_object("device", ref.id_bytes(inbox), ref.id_bytes(device), ref.id_bytes(kid), key,
                               self.world.rand(16), self.world.rand(12), body)
        yield from c.put("devices/%s.tlm" % device, blob)
        yield from c.put("devices/%s.json" % device, ref.ready_marker(ref.id_bytes(device), blob, rfc3339(self.now()),
                                                                       rfc3339(self.now() + 3650 * DAY)))

    def device_ids(self):
        out = set()
        for (name, size, mtime, is_dir) in (yield from self.client().list("devices/")):
            p = split_name(name)
            if p and p[1] == "json":
                out.add(p[0])
        self.last_listed = out
        return out

    def devices(self):
        """StorageInbox.Devices: listed ids whose record opens; a StorageError propagates. last_unreadable: the others."""
        c = self.client()
        out = []
        unreadable = set()
        inbox = self.saved["inbox"]
        for i in sorted((yield from self.device_ids())):
            marker = yield from c.get("devices/%s.json" % i)
            blob = yield from c.get("devices/%s.tlm" % i)
            if marker is None or blob is None:
                unreadable.add(i)
                continue
            try:
                marker_check(marker, i, blob, pc=not self.policy.current)   # B6 fixed now: refused like any other
                kind, _, _, plain = ref.open_object(blob, self.keys(), ref.id_bytes(inbox), ref.id_bytes(i))
            except (Rejected, ref.Rejected, ValueError):
                unreadable.add(i)
                continue
            if kind != "device":
                unreadable.add(i)
                continue
            o = json.loads(plain)
            if o.get("device") != i:
                continue
            out.append({"device": i, "kind": o.get("kind", ""), "name": o.get("name", ""), "features": o.get("features", []),
                        "added": o.get("added")})
        if self.policy.current:
            again, rejoined = self.returned_removed(set(d["device"] for d in out) | unreadable,
                                                    {d["device"]: d.get("added") for d in out})
            if rejoined:
                self.forget_removed(rejoined)           # paired again: a phone of the inbox
            if again:
                # only in our own inbox: a folder taken over holds another inbox's phones (perhaps the same one)
                found = yield from c.get("tlm-inbox.json")
                try:
                    if (json.loads(found)["inbox"] if found else None) != inbox:
                        again = set()
                except (ValueError, KeyError, TypeError):
                    again = set()
            for i in sorted(again):
                try:
                    yield from self.remove_device(i)        # §6.3: removed again
                    self.world.event("pc-removed-again", pc=self.name, device=i)
                except StorageError:
                    pass
            out = [d for d in out if d["device"] not in again]
            unreadable -= again
            self.last_listed -= again
        self.last_devices = out
        self.last_unreadable = unreadable - {self.saved["pc"]}
        return out

    def returned_removed(self, listed, records):
        """§6.3 (2026-12-06): the phones this PC removed (180 days) listed again, decided by their records' 'added'."""
        removed = {d: (v["at"], v.get("added")) for d, v in (self.saved.get("removed") or {}).items() if self.now() - v["at"] < 180 * DAY}
        return ref.remove_again(listed, removed, records)

    def forget_removed(self, devices):
        if self.saved and self.saved.get("removed"):
            self.save(lambda st: [st["removed"].pop(d, None) for d in devices])

    def reads_to_everywhere(self):
        """V2-a: every listed phone's record opened and says 'to' (an unreadable one counts as not)."""
        phones = [d for d in self.last_devices if d["kind"] == "phone"]
        opened = {d["device"] for d in self.last_devices}
        unopened = self.last_unreadable | {i for i in self.last_listed if i not in opened and i != self.saved["pc"]}
        return bool(phones) and not unopened and all("to" in (d.get("features") or []) for d in phones)

    def acks(self):
        acks = {}
        for (name, size, mtime, is_dir) in (yield from self.client().list("acks/")):
            p = split_ack(name)
            if p:
                acks.setdefault(p[0], set()).add(p[1])
        return acks

    def delete_object(self, oid, acked_by=None, why=""):
        c = self.client()
        self.world.deleting(self, oid, why)
        yield from c.delete("objects/%s.json" % oid)
        yield from c.delete("objects/%s.tlm" % oid)
        by = acked_by if acked_by is not None else (yield from self.acks()).get(oid, set())
        for d in sorted(by):
            yield from c.delete("acks/%s.%s.json" % (oid, d))

    def remove_device(self, device):
        c = self.client()
        yield from c.delete("devices/%s.json" % device)
        yield from c.delete("devices/%s.tlm" % device)
        for obj, by in sorted((yield from self.acks()).items()):
            if device in by:
                yield from c.delete("acks/%s.%s.json" % (obj, device))

    def cleanup(self, phones, now, keep_slots, markers_to=None):
        """StorageInbox.Cleanup, line by line (plus §4.6's rule when the PC is v2: markers_to)."""
        c = self.client()
        if self.policy.current:
            found = yield from c.get("tlm-inbox.json")
            try:
                fid = json.loads(found)["inbox"] if found else None
            except (ValueError, KeyError, TypeError):
                fid = None
            if fid != self.saved["inbox"]:
                return
        entries = yield from c.list("objects/")
        markers, contents, marker_times = set(), {}, {}
        for (name, size, mtime, is_dir) in entries:
            p = split_name(name)
            if not p:
                continue
            if p[1] == "json":
                markers.add(p[0])
                marker_times[p[0]] = mtime
            else:
                contents[p[0]] = mtime
        acks = yield from self.acks()
        devices = yield from self.device_ids()
        for oid in sorted(markers):
            by = acks.get(oid)
            to = None
            raw = None
            if self.policy.v2:
                try:
                    raw = yield from c.get("objects/%s.json" % oid)
                except StorageError:
                    raw = None
                try:
                    to = json.loads(raw).get("to") if raw else None
                except ValueError:
                    to = None
                done = ref.may_delete(to, phones, by or set())
            else:
                done = len(phones) > 0 and by is not None and all(p in by for p in phones)
            if not done:
                try:
                    if raw is None:
                        raw = yield from c.get("objects/%s.json" % oid)
                except StorageError:
                    raw = None
                try:
                    exp = json.loads(raw)["expires"] if raw else None
                    unparsable = False
                except Exception:
                    exp = None
                    unparsable = raw is not None
                done = exp is not None and parse_time(exp) < now
                if not done and self.policy.current and unparsable and marker_times.get(oid) is not None:
                    done = marker_times[oid] + RETENTION < now      # G3
                why = "expired"
            else:
                why = "acknowledged"
            if done:
                try:
                    yield from self.delete_object(oid, by or set(), why=why)
                    acks.pop(oid, None)
                    contents.pop(oid, None)
                except StorageError:
                    pass
        gone_now = set()
        for oid, mtime in sorted(contents.items()):
            if oid not in markers and mtime is not None and now - mtime > PARTIAL_AGE:
                if self.policy.current:
                    try:
                        if (yield from c.get("objects/%s.json" % oid)) is not None:
                            continue                               # G5: ready, its marker not listed yet
                    except StorageError:
                        continue
                try:
                    self.world.deleting(self, oid, "half-written")
                    yield from c.delete("objects/%s.tlm" % oid)
                    if self.policy.current:
                        gone_now.add(oid)                          # its acks go in the same round
                except StorageError:
                    pass
        present = (markers | set(contents)) - gone_now
        for obj, by in sorted(acks.items()):
            for d in sorted(by):
                if obj not in present or d not in devices:
                    try:
                        yield from c.delete("acks/%s.%s.json" % (obj, d))
                    except StorageError:
                        pass
        for (name, size, mtime, is_dir) in (yield from c.list("pair/")):
            if not is_dir or name in keep_slots:
                continue
            files = yield from c.list("pair/%s/" % name)
            times = [f[2] for f in files if f[2] is not None]
            newest = max(times) if times else None
            if newest is None or now - newest > SLOT_AGE:
                try:
                    yield from c.delete_folder("pair/%s/" % name)
                except StorageError:
                    pass

    # ------------------------------------------------------------------------ PhoneReading (when the PC does what)
    def setup(self):
        """OpenOwnInboxAsync (first use, or a start over): a new inbox in the folder, then the state saved."""
        inbox, pc, kid = self.world.new_id(), self.world.new_id(), self.world.new_id()
        key = self.world.rand(32)
        yield ("local", "setup")
        yield from self.create(inbox)
        yield from self.write_device(inbox, pc, kid, key)
        yield ("local", "before saving the new inbox")
        docs = {}
        if self.policy.current and self.saved:
            # G4: the documents' ids and versions go on; their objects stay with the old inbox
            docs = {p: {"doc": d["doc"], "version": d["version"]} for p, d in self.saved.get("docs", {}).items() if d.get("doc")}
        self.saved = {"inbox": inbox, "pc": pc, "kid": kid, "key": key.hex(), "docs": docs, "phones": [], "seq": 0}
        self.world.event("pc-inbox", pc=self.name, inbox=inbox)

    def phones_now(self, devices):
        """The phones the PC waits for: today from the opened records; 'listing': every listed device but itself."""
        if self.policy.phones_from == "listing":
            ids = yield from self.device_ids()
            return sorted(i for i in ids if i != self.saved["pc"])
        return sorted(d["device"] for d in devices if d["kind"] == "phone")

    def note_phones(self, phones):
        """NotePhones: phones known before but not now -> the 'removed on the phone' notice; the list saved."""
        before = set(self.saved.get("phones", []))
        gone = sorted(before - set(phones))
        if gone:
            self.notices.append(("phone-gone", gone))
            self.world.phone_gone_notice(self, gone)
        self.save(lambda s: s.__setitem__("phones", list(phones)))

    def devices_of(self):
        devices = yield from self.devices()
        phones = yield from self.phones_now(devices)
        return devices, phones

    def send(self, path, content, to_choice=None):
        """SendAsync -> SendOnceAsync -> UploadOwnAsync, then the state; a cleanup task started in the background.
        Returns "sent", "no-phone" or raises (the send failed: the user is told)."""
        if self.saved is None:
            return "no-inbox"
        s = self.saved
        if not s.get("phones"):
            devices, phones = yield from self.devices_of()
            self.note_phones(phones)
            if not phones:
                self.world.no_phone_said(self)
                return "no-phone"
        known = s["docs"].get(path)
        doc = known["doc"] if known else self.world.new_id()
        prev = known["version"] if known else 0
        version = prev + 1
        if self.policy.version_first:
            self.save(lambda st: st["docs"].__setitem__(path, dict(known or {}, doc=doc, version=version)))
        oid = self.world.new_id()
        inbox = s["inbox"]
        to = None
        if self.policy.v2 and to_choice is not None:
            to = to_choice
        plain = ref.compact_json({"doc": doc, "version": version, "content": content, "path": path, "from": self.machine})
        blob = ref.seal_object("package", ref.id_bytes(inbox), ref.id_bytes(oid), ref.id_bytes(s["kid"]),
                               bytes.fromhex(s["key"]), self.world.rand(16), self.world.rand(12), plain)
        yield ("local", "sealed")
        # UploadOwnAsync
        c = self.client()
        found = yield from c.get("tlm-inbox.json")
        fid = json.loads(found)["inbox"] if found else None
        if fid != inbox:
            raise InboxReplaced(fid)
        if to and self.policy.current:
            # V2-b: checked again against the listing now; a phone that does not read 'to' (or whose record does not
            # open) is there: no choice - the send is refused, as the PC's dialog says
            yield from self.devices_of()
            if not self.reads_to_everywhere():
                return "no-choice"
        self.world.sending(self, oid, doc, version, content, path, to)
        marker = ref.marker_v2(ref.id_bytes(oid), blob, rfc3339(self.now()), rfc3339(self.now() + RETENTION), to) \
            if to else ref.ready_marker(ref.id_bytes(oid), blob, rfc3339(self.now()), rfc3339(self.now() + RETENTION))
        try:
            yield from c.put("objects/%s.tlm" % oid, blob)
            yield from c.put("objects/%s.json" % oid, marker)
        except StorageError:
            if self.policy.current:
                # the failed send's leftovers deleted where it can (a cut-off marker no phone can read)
                try:
                    yield from self.delete_object(oid, set(), why="failed-send")
                except StorageError:
                    pass
            raise
        self.world.uploaded(self, oid)
        devices, phones = yield from self.devices_of()
        self.note_phones(phones)
        if not phones:
            try:
                yield from self.delete_object(oid, set(), why="no-phone")
            except StorageError:
                pass
            self.world.no_phone_said(self)
            return "no-phone"
        previous = known.get("object") if known else None
        if previous and previous != oid and (not self.policy.v2 or ref.replaces(known.get("to"), to)):
            try:
                yield from self.delete_object(previous, None, why="replaced:%s" % oid)
            except StorageError:
                pass
        if "send" in self.policy.cleanup_on:
            self.world.spawn(self, "cleanup", self.cleanup_task(phones))
        yield ("local", "before saving the version")
        sha = hashlib.sha256(content.encode()).hexdigest()
        tos = list((known or {}).get("tos") or []) + [to or []]
        self.save(lambda st: st["docs"].__setitem__(path, {"doc": doc, "version": version, "sha": sha, "object": oid, "to": to,
                                                             "tos": tos[-20:]}))
        self.world.event("pc-sent", pc=self.name, oid=oid, doc=doc, version=version)
        return "sent"

    def cleanup_task(self, phones):
        try:
            yield from self.cleanup(phones, self.now(), set(self.active_slots))
        except StorageError:
            pass

    def open_dialog(self):
        """The Phone reading dialog (or, with the policy, the app's start): the devices listed; no clean-up today."""
        if self.saved is None:
            return
        devices, phones = yield from self.devices_of()
        self.note_phones(phones)
        if "open" in self.policy.cleanup_on and (phones or self.policy.cleanup_without_phones):
            yield from self.cleanup_task(phones)

    def remove_phone(self, device):
        """RemoveOwnPhoneAsync."""
        if self.policy.current:
            found = yield from self.client().get("tlm-inbox.json")
            fid = json.loads(found)["inbox"] if found else None
            if fid != self.saved["inbox"]:
                raise InboxReplaced(fid)          # another inbox's folder now: not touched
        yield from self.remove_device(device)
        self.save(lambda st: st.__setitem__("phones", [d for d in st["phones"] if d != device]))
        if self.policy.current:
            now = self.now()
            then = next((d.get("added") for d in self.last_devices if d["device"] == device), None)
            self.save(lambda st: st.setdefault("removed", {}).__setitem__(device, {"at": now, "added": then}))
        self.world.event("pc-removed", pc=self.name, device=device)

    def recall(self, path):
        """§6.4 recall (no UI on the PC yet): the command (to: the last send's list), the package deleted."""
        s = self.saved
        known = s["docs"].get(path)
        if not known:
            return
        oid = self.world.new_id()
        to = known.get("to")
        if self.policy.current:
            found = yield from self.client().get("tlm-inbox.json")
            if (json.loads(found)["inbox"] if found else None) != s["inbox"]:
                raise InboxReplaced(None)
            to = ref.recall_recipients(known.get("tos") or [to or []]) or None     # V2-c
        plain = ref.compact_json({"v": 1, "cmd": "recall", "doc": known["doc"], "up_to": known["version"], "at": rfc3339(self.now())})
        blob = ref.seal_object("command", ref.id_bytes(s["inbox"]), ref.id_bytes(oid), ref.id_bytes(s["kid"]),
                               bytes.fromhex(s["key"]), self.world.rand(16), self.world.rand(12), plain)
        c = self.client()
        self.world.sending(self, oid, known["doc"], known["version"], None, path, to, recall=True)
        yield from c.put("objects/%s.tlm" % oid, blob)
        yield from c.put("objects/%s.json" % oid, ref.marker_v2(ref.id_bytes(oid), blob, rfc3339(self.now()), rfc3339(self.now() + RETENTION), to))
        self.world.uploaded(self, oid)
        if known.get("object"):
            try:
                yield from self.delete_object(known["object"], None, why="recalled")
            except StorageError:
                pass
        self.save(lambda st: st["docs"].__setitem__(path, dict(known, object=None, recalled=known["version"])))

    def pair_by_code(self, slot):
        """PairOwnByCodeAsync / StoragePairing.RunPcAsync on the PC's side (no SPAKE2 maths: the files and their timing
        are the point): the slot made, a, b, ca, cb, k, the new device waited for; finally the slot deleted (a failure
        of that delete left for the clean-up) and the slot no longer this PC's."""
        c = self.client()
        if (yield from c.list("pair/%s/" % slot)):
            return "busy"
        yield from c.mkcol("pair/%s/" % slot)
        self.active_slots.add(slot)
        failure = None
        self.codes_up += 1
        try:
            yield from self._pair_steps(c, slot)
        except StorageError as e:
            failure = e
        finally:
            self.codes_up -= 1
        try:
            yield from c.delete_folder("pair/%s/" % slot)
        except StorageError:
            pass
        self.active_slots.discard(slot)
        if failure is not None:
            raise failure
        return "done"

    def _pair_steps(self, c, slot):
        until = self.mono() + SLOT_AGE
        while (yield from c.get("pair/%s/a" % slot)) is None:
            if self.mono() > until:
                return
            yield ("wait", 5)
        yield from c.put("pair/%s/b" % slot, b"pB")
        while (yield from c.get("pair/%s/ca" % slot)) is None:
            if self.mono() > until:
                return
            yield ("wait", 2)
        yield from c.put("pair/%s/cb" % slot, b"cB")
        before = yield from self.device_ids()
        s = self.saved
        yield from c.put("pair/%s/k" % slot, json.dumps({"inbox": s["inbox"], "kid": s["kid"], "key": s["key"]}).encode())
        while True:
            fresh = (yield from self.device_ids()) - before
            if fresh:
                return fresh
            if self.mono() > until:
                return
            yield ("wait", 2)

    def qr(self):
        s = self.saved
        return None if s is None else {"inbox": s["inbox"], "kid": s["kid"], "key": s["key"], "root": self.folder, "pc": self.name}


# --------------------------------------------------------------------------------------------------------- the phone

class Library:
    """Library.kt's state: seen object ids, the highest version per document, recalls, the documents shown."""

    def __init__(self):
        self.seen = set()
        self.highest = {}
        self.recalled = {}
        self.docs = {}          # doc -> {"version", "inbox", "content", "path", "from", "oid"}

    def store(self, meta, inbox, oid):
        doc, version = meta["doc"], meta["version"]
        if version <= self.highest.get(doc, 0) or version <= self.recalled.get(doc, 0):
            return False
        self.docs[doc] = {"version": version, "inbox": inbox, "content": meta["content"], "path": meta.get("path"),
                          "from": meta.get("from"), "oid": oid}
        self.highest[doc] = version
        return True

    def recall(self, doc, up_to):
        d = self.docs.get(doc)
        if d and d["version"] <= up_to:
            del self.docs[doc]
        self.recalled[doc] = max(self.recalled.get(doc, 0), up_to)


class Phone:
    """A phone (Typeleaf Markdown 0.9.19 by default; features=[] is a phone from before §4.6, which ignores 'to')."""

    def __init__(self, world, name, features=("to",), skew=0.0):
        self.world, self.name, self.skew = world, name, skew
        self.features = sorted(features)
        self.device = world.new_id()
        self.display = name
        # saved
        self.vault = {}         # inbox -> {"kid": {kid: keyhex}, "root", "pc"}
        self.gone = {}          # "<inbox>" removed, "<inbox>/restarted", "<inbox>/missing" -> since
        self.records = {}       # inbox -> print of the record written
        self.joined_at = {}     # inbox -> the 'added' its record says (when it joined; kept by rewrites)
        self.library = Library()
        self.parked = {}
        self.dormant = False    # never comes back
        self.restart()

    def restart(self):
        self.hold_until = -1e18
        self.devices_listed = {}

    def wall(self):
        return self.world.clock.t + self.skew

    def mono(self):
        return self.world.clock.t

    def client(self, inbox):
        return Client(self, self.vault[inbox]["root"], "phone")

    def removed_by_pc(self, inbox):
        return self.gone.get(inbox) is True or self.gone.get(inbox + "/restarted") is True

    def keys(self, inbox):
        return {ref.id_bytes(k): bytes.fromhex(v) for k, v in self.vault[inbox]["kid"].items()}

    def print_for(self, kid):
        return hashlib.sha256(("%s\n%s\n%s" % (kid, self.display, ",".join(self.features))).encode()).hexdigest()

    # ------------------------------------------------------------------------------------------- OwnInbox (Kotlin)
    def check_root(self, c, inbox):
        raw = yield from c.get("tlm-inbox.json")
        if raw is None:
            folder = yield from c.list("")
            return "MISSING" if folder else "NO_FOLDER"
        return "SAME" if json.loads(raw).get("inbox") == inbox else "OTHER"

    def register(self, c, inbox, kid, key, joining=False):
        """The device record. 'added' is when it joined this inbox: a rewrite (rename, features, key) keeps it (§4.5,
        2026-12-06), a join (again) takes the time now."""
        if joining or inbox not in self.joined_at:
            self.joined_at[inbox] = rfc3339(self.wall())
        body = ref.device_record_body(self.device, "phone", self.display, self.joined_at[inbox], self.features or None)
        blob = ref.seal_object("device", ref.id_bytes(inbox), ref.id_bytes(self.device), ref.id_bytes(kid), key,
                               self.world.rand(16), self.world.rand(12), body)
        yield from c.put("devices/%s.tlm" % self.device, blob)
        yield from c.put("devices/%s.json" % self.device, ref.ready_marker(ref.id_bytes(self.device), blob,
                                                                            rfc3339(self.wall()), rfc3339(self.wall() + 3650 * DAY)))

    def registered(self, c):
        return any((not d) and n == self.device + ".json" for (n, s, m, d) in (yield from c.list("devices/")))

    def ready(self, c):
        names = {n for (n, s, m, d) in (yield from c.list("objects/")) if not d}
        ids = sorted(n[:-5] for n in names if n.endswith(".json") and len(n) == 31 and is_id(n[:-5]))
        if not ids:
            return []
        acked = set()
        for (n, s, m, d) in (yield from c.list("acks/")):
            p = split_ack(n)
            if p and p[1] == self.device:
                acked.add(p[0])
        return [(i, i in acked) for i in ids]

    def download(self, c, oid):
        raw = yield from c.get("objects/%s.json" % oid)
        if raw is None:
            return None
        try:
            m = json.loads(raw)
        except Exception:
            return None                 # 0.9.19 fixed (P2): a marker cut off is as one not there yet - next time
        if not isinstance(m, dict):
            return None
        if m.get("id") != oid:
            raise Rejected("REFUSED", "marker of another object")
        if "to" in self.features and not ref.for_me(m, self.device):
            raise Rejected("NOT_FOR_ME")
        blob = yield from c.get("objects/%s.tlm" % oid)
        if blob is None:
            return None
        return blob, m

    # ------------------------------------------------------------------------------------------------ Sync.kt
    def join(self, qr):
        """joinOwn: already here -> nothing; the root checked; the record written; the vault saved (Joins: another
        inbox in the same folder replaced)."""
        inbox = qr["inbox"]
        if inbox in self.vault and not self.removed_by_pc(inbox):
            return "already"
        c = Client(self, qr["root"], "phone")
        root = yield from self.check_root(c, inbox)
        if root != "SAME":
            return "root-" + root
        yield from self.register(c, inbox, qr["kid"], bytes.fromhex(qr["key"]), joining=True)
        yield ("local", "registered, vault not saved")
        for other in [i for i, v in self.vault.items() if v["root"] == qr["root"] and i != inbox]:
            del self.vault[other]
            for k in (other, other + "/restarted", other + "/missing"):
                self.gone.pop(k, None)
            self.records.pop(other, None)
        self.vault[inbox] = {"kid": {qr["kid"]: qr["key"]}, "root": qr["root"], "pc": qr["pc"]}
        self.records[inbox] = self.print_for(qr["kid"])
        for k in (inbox, inbox + "/restarted", inbox + "/missing"):
            self.gone.pop(k, None)
        self.world.event("phone-joined", phone=self.name, inbox=inbox)
        return "joined"

    def own_checks(self, c, inbox):
        root = yield from self.check_root(c, inbox)
        if root == "OTHER":
            self.gone[inbox + "/restarted"] = True
            self.world.event("phone-restarted-seen", phone=self.name, inbox=inbox)
            return False
        if root != "SAME":
            return False
        mk = inbox + "/missing"
        listed_at = self.devices_listed.get(inbox)
        if listed_at is not None and self.mono() - listed_at < 60:
            return (yield from self.rename_if_needed(c, inbox))
        self.devices_listed[inbox] = self.mono()
        # 0.9.19 fixed (OwnInbox.stillHere, P1/P3): listed and not missing -> here; otherwise its own marker asked for
        # (read after write, not the listing): there -> here, absent -> the missing timer
        if (yield from self.registered(c)) and mk not in self.gone:
            return (yield from self.rename_if_needed(c, inbox))
        if not (yield from self.still_here(c, inbox)):
            return mk in self.gone
        return (yield from self.rename_if_needed(c, inbox))

    def still_here(self, c, inbox):
        """GET devices/<own>.json: there -> the missing timer cleared, True; absent -> the timer started (or removed when
        it has run 60 s), False."""
        mk = inbox + "/missing"
        if (yield from c.get("devices/%s.json" % self.device)) is not None:
            self.gone.pop(mk, None)
            return True
        now = self.wall()
        since = self.gone.get(mk, 0)
        if since == 0 or now < since:
            self.gone[mk] = now
        elif now - since >= 60:
            self.gone.pop(mk, None)
            self.gone[inbox] = True
            self.world.event("phone-removed-seen", phone=self.name, inbox=inbox)
        return False

    def rename_if_needed(self, c, inbox):
        if (inbox + "/missing") in self.gone:
            return True
        kid = list(self.vault[inbox]["kid"])[-1]
        p = self.print_for(kid)
        if self.records.get(inbox) != p:
            # 0.9.19 fixed (P1): its record still there before it is written again - a phone the PC removed does not
            # register itself back
            if not (yield from self.still_here(c, inbox)):
                return inbox not in self.gone
            yield from self.register(c, inbox, kid, bytes.fromhex(self.vault[inbox]["kid"][kid]))
            self.records[inbox] = p
        return True

    def pull(self):
        """pullAll for the own-storage inboxes."""
        for inbox in sorted(self.vault):
            if self.removed_by_pc(inbox) or inbox not in self.vault:
                continue
            c = self.client(inbox)
            try:
                if not (yield from self.own_checks(c, inbox)):
                    continue
                items = yield from self.ready(c)
                for oid, acked in items:
                    if acked:
                        continue
                    if oid in self.library.seen:
                        yield from self.ack(c, inbox, oid, "seen")
                        continue
                    if self.parked.get(inbox + "/" + oid) == "other":
                        continue
                    try:
                        got = yield from self.download(c, oid)
                        if got is None:
                            continue
                        blob, m = got
                        if m.get("size") != len(blob) or m.get("sha256") != hashlib.sha256(blob).hexdigest():
                            raise Rejected("MARKER")
                        try:
                            kind, _, _, plain = ref.open_object(blob, self.keys(inbox), ref.id_bytes(inbox), ref.id_bytes(oid))
                        except ref.Rejected as e:
                            raise Rejected("NO_KEY" if "no such key" in str(e) else "REFUSED", str(e))
                        self.world.phone_opened(self, inbox, oid)
                        if kind == "package":
                            meta = json.loads(plain)
                            yield ("local", "before store")
                            if self.library.store(meta, inbox, oid):
                                self.world.phone_stored(self, inbox, oid, meta)
                        elif kind == "command":
                            cmd = json.loads(plain)
                            if cmd.get("cmd") == "recall":
                                yield ("local", "before recall")
                                self.library.recall(cmd["doc"], cmd["up_to"])
                        yield ("local", "kept, not marked seen")
                        self.library.seen.add(oid)
                        yield ("local", "seen, not acknowledged")
                        yield from self.ack(c, inbox, oid, "kept")
                    except Rejected as e:
                        if e.kind == "REFUSED":
                            self.library.seen.add(oid)
                            yield from self.ack(c, inbox, oid, "refused")
                            self.world.event("phone-refused", phone=self.name, oid=oid, why=str(e))
                        elif e.kind == "NO_KEY":
                            self.parked[inbox + "/" + oid] = "keys"
                        elif e.kind == "NOT_FOR_ME":
                            self.parked[inbox + "/" + oid] = "other"
                        # MARKER: tried again next time
            except StorageError:
                continue

    def ack(self, c, inbox, oid, why):
        self.world.phone_acking(self, inbox, oid, why)
        yield from c.put("acks/%s.%s.json" % (oid, self.device), ref.ack_file(rfc3339(self.wall())))

    def leave(self, inbox):
        """The user removes this PC on the phone: its record deleted (best effort), the inbox forgotten."""
        # MainActivity: the inbox forgotten at once; Sync.leave (deleting the record) best effort in the background
        c = self.client(inbox)
        self.vault.pop(inbox, None)
        self.records.pop(inbox, None)
        self.world.event("phone-left", phone=self.name, inbox=inbox)
        # 0.9.19 (5a7a1dc): only while the folder still holds the inbox it leaves - on a case-insensitive server, or
        # after a start over, the same file may be its record in the inbox it is in now
        found = yield from c.get("tlm-inbox.json")
        try:
            if (json.loads(found)["inbox"] if found else None) != inbox:
                return
        except (ValueError, KeyError, TypeError):
            return
        yield from c.delete("devices/%s.json" % self.device)
        yield from c.delete("devices/%s.tlm" % self.device)

    def pair_by_code(self, slot, root):
        """OwnInbox.pairByCode (side A), then joinOwn with the bundle."""
        c = Client(self, root, "phone")
        if (yield from c.get("pair/%s/a" % slot)) is not None:
            return "used"
        yield from c.put("pair/%s/a" % slot, b"pA")
        until = self.mono() + 180
        while (yield from c.get("pair/%s/b" % slot)) is None:
            if self.mono() > until:
                return "timeout"
            yield ("wait", 2)
        yield from c.put("pair/%s/ca" % slot, b"cA")
        while (yield from c.get("pair/%s/cb" % slot)) is None:
            if self.mono() > until:
                return "timeout"
            yield ("wait", 2)
        k = None
        while k is None:
            k = yield from c.get("pair/%s/k" % slot)
            if k is None:
                if self.mono() > until:
                    return "timeout"
                yield ("wait", 2)
        b = json.loads(k)
        return (yield from self.join({"inbox": b["inbox"], "kid": b["kid"], "key": b["key"], "root": root, "pc": "?"}))
