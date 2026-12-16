# Own-storage simulation (WebDAV／S3 inbox) — 自有存储模拟测试

2026-12-05. Prompted by a real gap: two phones acknowledged a document on Jianguoyun and the file stayed, because the PC
cleans up only right after its next send, and no test asked "what if nothing else is sent?". The suite simulates the
PCs, the phones and the storage — their behaviour and their state — with no real service, and checks the protocol's
promises (docs/mobile-protocol.md §6, §4.5, §4.6, §8.3) after every request and at quiescence.

## 1. What it is

| Part | Where | What it runs |
| --- | --- | --- |
| Simulated storage (in-process, Python) | `Tools/MobileProtocol/sim/simstore.py` | Files with bytes and server mtimes; knobs: listing lag (new file unlisted, deleted file still listed → its GET 404s), stale reads after an overwrite, per-request faults (503/429 with Retry-After, connection dropped **before or after** the server applied a write, time-out applied or not, PUT cut off leaving a truncated file), 507 full, server clock skew, case-insensitive names |
| The same over HTTP | `Tools/MobileProtocol/sim/server.py` | WebDAV under `/dav/` (PROPFIND depth 1, 404 for a folder without its `/`, 409 for a missing parent, MKCOL), S3 path style at `/<bucket>/` (ListObjectsV2 with delimiter and continuation), faults as HTTP (503/429 + Retry-After, a closed connection, 507), and a control API `/_sim/` that runs the Python PC on the same storage and checks the invariants with the phones' reported state |
| Model (Python) | `sim/model.py`, `sim/world.py`, `sim/run.py` | A PC that is a line-by-line model of `StorageInbox.cs` and of **when** `PhoneReading(.OwnStorage).cs` calls it (clean-up only after a send; phones from the records that open; the version saved after the upload); phones that are a model of `OwnInbox.kt`, `StorageClient.kt` (hold on 503/429, no retry of a PUT) and the own-storage half of `Sync.kt`/`Library.kt` (0.9.19). Every operation is a generator that yields before each request and at the local points that matter, so the scheduler interleaves actors request by request and crashes any of them anywhere (what was saved survives, memory does not). Objects are real (reference.py's AES-GCM/HKDF, byte-exact markers). Seeded and reproducible; a failing seed is cut to its shortest prefix |
| PC, real code (C#) | `Tests/Typedown.MobileProtocolTests/OwnStorageSim/` | The real `StorageInbox` (Upload, Devices, DeleteObject, RemoveDevice, Create, Cleanup) driven by a port of `UploadOwnAsync`/`SendOnceAsync`'s order and state, against `SimStorage` (a `StorageClient` with the same knobs) and phones that pull/ack/rename/crash between the PC's requests (a hook before each request); seeded |
| Phone, real code (Kotlin) | In the phone app's repository (typeleaf-android): `protocol/src/test/kotlin/uk/typeleaf/protocol/OwnStorageSimTest.kt`, run by its simulation script under `tools/` (the server's address only from `TL_SIM_URL` / `-Dtl.sim.url`); the copy that was here is gone | The real `OwnInbox` and `StorageClient` (OkHttp, WebDAV and S3) with `Sync.kt`'s pull ported around them, against `server.py`; the PC is the Python model through `/_sim/pc` |
| Oracle | `reference.py` | Sealing/opening, markers, `for_me`, `may_delete`, `replaces` (§4.6) for the v2 PC |

**2026-12-05, later: the PC's findings are fixed** (branch feat/proto-v2-pc, see §4.1). `today` is now the PC as it is
after the fixes (all of `fixed`, the second revision, and G3, G4, G5, V2-a/b/c, the clean-up reading `tlm-inbox.json`
first; no recall: the PC has no recall yet); the former code is `before`. The C# harness likewise: `Policy.Today` is the
fixed code's order, `Policy.Old` the former one.

**PC policies** (`run.py`), to tell which change fixes which failure: `today` (the code as it is); `before` (the code
before the fixes, 2026-12-05 morning); `cleanup-on-open`
(also when the Phone reading dialog opens / the app starts); `phones-from-listing` (wait for every listed device id
but the PC's own, readable record or not); `version-first` (the document's id and version saved before the upload);
`fixed` = all of those + clean-up with no phone + `tlm-inbox.json` written first on a start over; `v2` = `fixed` + the
second revision (`to`, replace only when the new list contains the old, recall to the last send's list).

### How to run

```bash
# model (any machine with python3 + cryptography; argon2 not needed): one policy/topology, or everything
cd Tools/MobileProtocol && python3 -m sim.run --policy today --topology a-1pc-3phones --seeds 200
python3 -m sim.run --seed 7 --steps 255 --trace          # one run, its trace
python3 -m sim.run --matrix --seeds 200                  # all policies x topologies (a few minutes per policy with xargs -P 7 on an 8-core machine)

# PC, real C# (dotnet 10)
dotnet test Tests/Typedown.MobileProtocolTests --filter FullyQualifiedName~OwnStorageSim     # SIM_SEEDS=300, SIM_KNOWN=1

# phone, real Kotlin (the Android build machine)
# in the phone app's repository: its simulation script (starts server.py from this repository and runs the ported test)
```

The known gaps and bugs are kept as tests that fail on today's code: C# `KnownGap_*`/`KnownBug_*` and Kotlin
`*_knownBug` are Inconclusive/skipped unless `SIM_KNOWN=1`/`KNOWN=1`; the random C# and Kotlin runs pass as long as
nothing fails but the documented codes, and fail on any new one.

## 2. Invariants (checked after every request; I2/I4/I6 at quiescence)

Quiescence = faults and lag stop; every phone that comes back pulls twice a minute apart; each PC does what triggers
its clean-up under its policy (today: nothing — no new send); again; then checked; then 31 days pass and once more.

| Code | Invariant | Spec |
| --- | --- | --- |
| I1-early-delete | Never delete an object before every current phone that should get it (in `to`, its record listed when it was uploaded) has it or acknowledged it — unless replaced by a newer version, recalled, expired, or the inbox started over | §6.4, §6.5, §4.6 |
| I1-ready-tlm-deleted | Never delete as "half-written" the `.tlm` of an object whose marker is there | §6.5 |
| I2-acked-object-stays | At quiescence no object that every waited-for phone acknowledged remains (nor its marker, acks) | §6.5 |
| I2-expired-stays / I2-half-written-stays / I2-slot-stays / I2-orphan-ack | Past expiry, `.tlm` without marker older than a day, `pair/` slots older than 10 min, acks of objects or devices no longer there: gone after the clean-up triggers | §6.5, §8.3 |
| I3-ack-unkept | A phone never acknowledges a valid object for it that it did not keep | §6.2 4 |
| I3-not-for-me | A phone never downloads an object whose `to` does not name it | §4.6 |
| I3-duplicate | A phone never shows one document (PC folder, file) twice | R4, §5.1 |
| I3-mixed-inbox | A phone never keeps an object of another inbox | §4.4 2 |
| I3-version-reused | The PC never sends two different contents under one (doc, version) | §5.1, R26 |
| I4-not-delivered / I4-lost / I4-stale-content | Liveness: once faults stop, a current phone has every document sent for it (latest content of that version), unless replaced/recalled/expired | §6.2, §6.4 |
| I4-recalled-still-shown | A recalled version is not shown at quiescence | §4.3, §4.6 |
| I6-start-over-unnoticed / I6-stopped-wrongly | A phone of an inbox started over is told to pair again; a phone not removed does not take itself for removed | §6.2 1, §6.3 |
| I6-removal-unnoticed / I6-re-registered-after-removal | A removed phone notices and never registers itself again | §6.3 |
| I7-folder-crossed / I7-other-inbox-deleted | A PC never touches another folder; a PC whose inbox is no longer the folder's never deletes the new inbox's objects | §6, §7.0 |
| I10-false-phone-gone / I11-false-no-phone | The PC never says "removed on the phone" of a phone still there, nor "no phone" (deleting its upload) with a phone there | PhoneReading |
| I12-unreadable-file-breaks-pc | One file that does not parse never makes the whole send or device list fail | §4.4, §6.3 |

## 3. Topologies (each with random interleavings: sends, new versions, recalls, pulls, joins by QR and by code, removals, phones leaving, renames, app updates, start overs, crashes, faults, time)

| Name | Shape |
| --- | --- |
| a-1pc-3phones | 1 PC × 3 phones |
| b-2pcs-both | 2 PCs (separate folders, one account) × 2 phones, each phone on both (two inboxes in one pull); sends and pulls weighted up, so two PCs send while a phone pulls both, with its own crash points |
| c-2pcs-one-only | 2 PCs; one phone on both, one on PC-A only |
| d-two-installs | One PC, two installs (MSIX `Typeleaf Inbox/HP/`, exe `Typeleaf Inbox/HP (exe)/`), a phone on both |
| e-same-folder | Misconfiguration: two PCs on the SAME folder; the second's setup takes it over (a start over of it), the first may take it back |
| f-startover-repair | Start overs often; phones re-scan the new inbox (same device id) |
| g-mixed-versions | A phone from before `to` (record without `features`) next to a 0.9.19 one |
| g2-old-phone-later | All new phones; an old one joins later, when `to` objects are already there |
| skew | PC and phone clocks off (minutes to hours) |
| case-insensitive | Case-insensitive server; two PCs whose folders differ only by case (`hp/`, `HP/`): one folder after all |
| atomic-puts | A server that never leaves a cut-off PUT behind (S3-like) |

### Results per topology (Python model, 200 seeds × 300 steps each, then quiescence; numbers = seeds out of 200 that failed the code)

Totals over the 33 runs (3 policies × 11 topologies): 6600 runs, 1980000 steps, 3785406 storage requests, 49636 sends, 170658 pulls, 29685 crashes, 67868 faulted requests.

| Topology | today's PC | fixed (G1, B1, B2, B5 changes) | v2 as specified (+ fixes) |
| --- | --- | --- | --- |
| a-1pc-3phones | I2-expired-stays 187, I2-acked-object-stays 131, I3-version-reused 107, I3-duplicate 82, I2-orphan-ack 72, I4-stale-content 61, I10-false-phone-gone 53, I2-half-written-stays 30, I2-slot-stays 11, I12-unreadable-file-breaks-pc 7, I1-early-delete 5, I11-false-no-phone 4, I3-ack-unkept 4, I4-lost 4, I4-not-delivered 4, I1-ready-tlm-deleted 3, I6-re-registered-after-removal 3, I6-stopped-wrongly 3, I6-removal-unnoticed 2 | I3-duplicate 13, I1-ready-tlm-deleted 3, I3-ack-unkept 2, I4-not-delivered 2, I6-re-registered-after-removal 2, I6-removal-unnoticed 2, I12-unreadable-file-breaks-pc 1, I4-lost 1 | I3-not-for-me 20, I3-duplicate 9, I4-recalled-still-shown 5, I12-unreadable-file-breaks-pc 4, I6-re-registered-after-removal 2, I6-removal-unnoticed 2, I1-ready-tlm-deleted 1, I3-ack-unkept 1 |
| b-2pcs-both | I2-expired-stays 198, I2-acked-object-stays 172, I3-version-reused 100, I3-duplicate 88, I2-orphan-ack 84, I10-false-phone-gone 71, I4-stale-content 49, I2-half-written-stays 30, I1-early-delete 16, I2-slot-stays 10, I4-lost 9, I11-false-no-phone 8, I3-ack-unkept 5, I1-ready-tlm-deleted 4, I12-unreadable-file-breaks-pc 4, I4-not-delivered 4, I6-re-registered-after-removal 4, I6-removal-unnoticed 3, I6-stopped-wrongly 2 | I1-ready-tlm-deleted 7, I12-unreadable-file-breaks-pc 7, I4-not-delivered 6, I3-ack-unkept 4, I6-re-registered-after-removal 3, I6-removal-unnoticed 3, I3-duplicate 2, I4-lost 2, I2-expired-stays 1, I2-half-written-stays 1, I2-slot-stays 1 | I3-not-for-me 28, I1-ready-tlm-deleted 7, I12-unreadable-file-breaks-pc 6, I4-not-delivered 4, I6-re-registered-after-removal 4, I6-removal-unnoticed 4, I2-expired-stays 2, I2-acked-object-stays 1, I2-orphan-ack 1, I4-recalled-still-shown 1, I6-stopped-wrongly 1 |
| c-2pcs-one-only | I2-expired-stays 197, I2-acked-object-stays 167, I3-version-reused 90, I2-orphan-ack 78, I3-duplicate 68, I10-false-phone-gone 51, I4-stale-content 47, I2-half-written-stays 34, I1-early-delete 16, I11-false-no-phone 14, I2-slot-stays 12, I4-lost 9, I6-re-registered-after-removal 7, I1-ready-tlm-deleted 6, I4-not-delivered 6, I6-removal-unnoticed 6, I6-stopped-wrongly 6, I12-unreadable-file-breaks-pc 4, I3-ack-unkept 4 | I12-unreadable-file-breaks-pc 9, I1-ready-tlm-deleted 7, I6-re-registered-after-removal 5, I6-removal-unnoticed 5, I4-not-delivered 4, I3-duplicate 3, I2-expired-stays 2, I3-ack-unkept 2, I4-lost 1 | I3-not-for-me 23, I12-unreadable-file-breaks-pc 10, I1-ready-tlm-deleted 7, I6-re-registered-after-removal 7, I3-ack-unkept 6, I6-removal-unnoticed 6, I2-expired-stays 4, I4-not-delivered 4, I4-lost 3, I3-duplicate 2, I4-recalled-still-shown 2, I2-acked-object-stays 1, I2-half-written-stays 1, I2-slot-stays 1, I6-stopped-wrongly 1 |
| d-two-installs | I2-expired-stays 199, I2-acked-object-stays 168, I3-version-reused 104, I2-orphan-ack 81, I3-duplicate 78, I10-false-phone-gone 55, I4-stale-content 49, I2-half-written-stays 22, I1-early-delete 19, I11-false-no-phone 19, I12-unreadable-file-breaks-pc 12, I4-lost 10, I2-slot-stays 9, I6-re-registered-after-removal 9, I6-removal-unnoticed 7, I1-ready-tlm-deleted 6, I3-ack-unkept 2, I4-not-delivered 1, I6-stopped-wrongly 1 | I12-unreadable-file-breaks-pc 11, I6-re-registered-after-removal 6, I1-ready-tlm-deleted 5, I3-ack-unkept 5, I6-removal-unnoticed 5, I2-expired-stays 3, I4-lost 3, I4-not-delivered 3, I3-duplicate 2, I2-half-written-stays 1, I2-orphan-ack 1 | I3-not-for-me 28, I1-ready-tlm-deleted 6, I4-recalled-still-shown 6, I12-unreadable-file-breaks-pc 5, I6-re-registered-after-removal 5, I6-removal-unnoticed 4, I2-orphan-ack 3, I3-ack-unkept 3, I3-duplicate 3, I4-not-delivered 3, I2-acked-object-stays 2, I2-expired-stays 2, I6-stopped-wrongly 1 |
| e-same-folder | I2-expired-stays 75, I2-acked-object-stays 53, I10-false-phone-gone 35, I3-version-reused 20, I3-duplicate 16, I2-slot-stays 14, I2-orphan-ack 13, I6-stopped-wrongly 11, I2-half-written-stays 7, I11-false-no-phone 6, I1-early-delete 5, I4-stale-content 5, I4-lost 3, I12-unreadable-file-breaks-pc 2, I6-re-registered-after-removal 2, I6-removal-unnoticed 2 | I7-other-inbox-deleted 12, I3-duplicate 8, I12-unreadable-file-breaks-pc 5, I1-ready-tlm-deleted 1, I6-re-registered-after-removal 1, I6-stopped-wrongly 1 | I7-other-inbox-deleted 27, I1-ready-tlm-deleted 3, I6-stopped-wrongly 3, I12-unreadable-file-breaks-pc 2, I3-not-for-me 2, I1-early-delete 1, I3-duplicate 1, I4-not-delivered 1, I4-recalled-still-shown 1, I6-re-registered-after-removal 1, I6-removal-unnoticed 1 |
| f-startover-repair | I2-expired-stays 123, I2-acked-object-stays 100, I3-duplicate 73, I3-version-reused 60, I2-orphan-ack 31, I10-false-phone-gone 30, I4-stale-content 24, I2-slot-stays 12, I6-stopped-wrongly 11, I2-half-written-stays 9, I11-false-no-phone 8, I1-early-delete 5, I6-re-registered-after-removal 4, I12-unreadable-file-breaks-pc 3, I1-ready-tlm-deleted 2, I3-ack-unkept 2, I4-not-delivered 1 | I3-duplicate 50, I12-unreadable-file-breaks-pc 6, I6-re-registered-after-removal 3, I2-expired-stays 2, I6-removal-unnoticed 2, I1-ready-tlm-deleted 1, I2-slot-stays 1, I6-stopped-wrongly 1 | I3-duplicate 33, I3-not-for-me 14, I12-unreadable-file-breaks-pc 6, I4-recalled-still-shown 2, I6-re-registered-after-removal 2, I1-ready-tlm-deleted 1, I2-expired-stays 1, I2-orphan-ack 1 |
| g-mixed-versions | I2-expired-stays 159, I2-acked-object-stays 114, I3-version-reused 107, I2-orphan-ack 57, I10-false-phone-gone 53, I3-duplicate 53, I4-stale-content 31, I1-early-delete 23, I2-half-written-stays 23, I11-false-no-phone 20, I2-slot-stays 20, I4-lost 8, I6-re-registered-after-removal 6, I1-ready-tlm-deleted 4, I12-unreadable-file-breaks-pc 3, I6-removal-unnoticed 3, I6-stopped-wrongly 3, I3-ack-unkept 1, I4-not-delivered 1 | I3-duplicate 13, I3-ack-unkept 5, I1-ready-tlm-deleted 3, I12-unreadable-file-breaks-pc 3, I6-re-registered-after-removal 3, I6-removal-unnoticed 3, I2-expired-stays 1, I4-lost 1, I4-not-delivered 1 | I3-not-for-me 29, I3-duplicate 7, I6-re-registered-after-removal 6, I6-removal-unnoticed 4, I12-unreadable-file-breaks-pc 3, I1-ready-tlm-deleted 1, I3-ack-unkept 1 |
| g2-old-phone-later | I2-expired-stays 176, I2-acked-object-stays 114, I3-version-reused 102, I2-orphan-ack 64, I3-duplicate 63, I10-false-phone-gone 41, I4-stale-content 40, I2-half-written-stays 16, I2-slot-stays 15, I11-false-no-phone 8, I1-early-delete 7, I1-ready-tlm-deleted 6, I12-unreadable-file-breaks-pc 4, I6-re-registered-after-removal 4, I6-stopped-wrongly 4, I6-removal-unnoticed 3, I3-ack-unkept 1, I4-not-delivered 1 | I3-duplicate 10, I12-unreadable-file-breaks-pc 7, I2-expired-stays 4, I6-re-registered-after-removal 4, I1-ready-tlm-deleted 3, I2-half-written-stays 2, I2-orphan-ack 2, I3-ack-unkept 2, I6-stopped-wrongly 2, I2-slot-stays 1, I4-lost 1 | I3-not-for-me 96, I3-duplicate 7, I12-unreadable-file-breaks-pc 6, I3-ack-unkept 5, I1-ready-tlm-deleted 4, I2-expired-stays 3, I4-not-delivered 3, I4-recalled-still-shown 2, I6-re-registered-after-removal 2, I2-slot-stays 1, I4-lost 1, I6-removal-unnoticed 1, I6-stopped-wrongly 1 |
| skew | I2-expired-stays 179, I2-acked-object-stays 135, I3-version-reused 115, I3-duplicate 70, I2-orphan-ack 67, I4-stale-content 63, I10-false-phone-gone 32, I2-half-written-stays 19, I2-slot-stays 15, I6-re-registered-after-removal 7, I6-removal-unnoticed 6, I1-early-delete 5, I1-ready-tlm-deleted 5, I12-unreadable-file-breaks-pc 5, I3-ack-unkept 5, I11-false-no-phone 4, I4-lost 4, I4-not-delivered 4, I6-stopped-wrongly 3 | I3-duplicate 12, I12-unreadable-file-breaks-pc 7, I1-ready-tlm-deleted 4, I2-expired-stays 4, I6-re-registered-after-removal 4, I6-removal-unnoticed 4, I3-ack-unkept 3, I2-orphan-ack 2, I4-lost 2, I2-half-written-stays 1, I2-slot-stays 1 | I3-not-for-me 22, I3-duplicate 8, I6-re-registered-after-removal 8, I12-unreadable-file-breaks-pc 5, I6-removal-unnoticed 5, I1-ready-tlm-deleted 3, I3-ack-unkept 3, I2-expired-stays 2, I2-orphan-ack 2, I4-recalled-still-shown 2, I2-half-written-stays 1, I4-not-delivered 1 |
| case-insensitive | I2-expired-stays 69, I2-acked-object-stays 56, I10-false-phone-gone 43, I3-duplicate 24, I2-slot-stays 23, I3-version-reused 19, I2-orphan-ack 18, I6-stopped-wrongly 14, I11-false-no-phone 12, I1-early-delete 4, I2-half-written-stays 4, I4-stale-content 3, I12-unreadable-file-breaks-pc 1, I3-ack-unkept 1, I6-re-registered-after-removal 1 | I7-other-inbox-deleted 13, I3-duplicate 7, I1-ready-tlm-deleted 1, I4-not-delivered 1, I6-re-registered-after-removal 1, I6-stopped-wrongly 1 | I7-other-inbox-deleted 20, I12-unreadable-file-breaks-pc 7, I3-duplicate 6, I3-not-for-me 4, I6-re-registered-after-removal 3, I1-ready-tlm-deleted 2, I2-expired-stays 2, I2-half-written-stays 2, I6-stopped-wrongly 2 |
| atomic-puts | I2-expired-stays 179, I2-acked-object-stays 134, I3-version-reused 101, I3-duplicate 77, I2-orphan-ack 61, I10-false-phone-gone 50, I4-stale-content 50, I2-half-written-stays 17, I2-slot-stays 17, I6-re-registered-after-removal 8, I6-stopped-wrongly 6, I1-early-delete 4, I6-removal-unnoticed 3, I1-ready-tlm-deleted 2, I4-lost 2, I11-false-no-phone 1 | I1-ready-tlm-deleted 6, I3-duplicate 5, I6-re-registered-after-removal 5, I6-removal-unnoticed 4, I4-not-delivered 3 | I3-not-for-me 23, I1-ready-tlm-deleted 9, I3-duplicate 5, I4-recalled-still-shown 4, I4-not-delivered 2, I6-re-registered-after-removal 1, I6-removal-unnoticed 1 |

### Results with the real code

- **PC (C#, real `StorageInbox`, the test machine, 2026-12-05):** 300 seeds × 150 steps × {1 PC × 3 phones, 2 PCs × 2 phones}
  × {today, fixed} = 1200 runs. Today: I3-version-reused 190/217 of 300, I2-expired-stays 91/178, I2-acked-object-stays
  75/161, I10-false-phone-gone 71/95, I3-ack-unkept 21/36, I12-unreadable-file-breaks-pc 19/23, I4-stale-content 17/50,
  I11-false-no-phone 8/14, I1-early-delete 7/17, I4-lost 2/2. Fixed: only I12 16/20, I3-ack-unkept 21/40 (the phone
  stand-in refuses a truncated marker as Kotlin does, P2) and I2-expired-stays 2/9 (G3). The five known-gap/bug tests
  fail with SIM_KNOWN=1 (G1, B1, B2, B5, G3/P2); the three "what holds" tests pass; the whole MobileProtocolTests
  project passes (55, 11 skipped).
- **Phone (Kotlin, real `OwnInbox`/`StorageClient` over HTTP, the Android build machine):** 6 seeds × {today, fixed} × {a, b, f} × {WebDAV,
  S3} × 60 steps = 72 scenarios, 4320 steps, plus 4 targeted cases (listed-but-gone skipped, 503 Retry-After hold, ack
  whose answer was lost, folder without "/"): all pass; codes seen are the PC's (today) and the phone's known P1;
  `aTruncatedMarkerIsRefusedForGood_knownBug` fails with KNOWN=1 (P2).

## 4. Findings

Each: what fails, the shortest trace, which implementation, spec section, bug or gap. "Fix shown" means the policy
switch in the model (and the C# harness) makes the codes disappear in every seed.

| # | What fails (codes) | Shortest trace / test | Implementation | Spec | Bug or gap | Fix shown |
| --- | --- | --- | --- | --- | --- | --- |
| **G1** | Two phones acknowledged, nothing else sent: object, marker and acks stay for good; so do expired objects, half-written `.tlm`, stale `pair/` slots and orphan acks (I2-*). With no phone left the PC never cleans at all (`UploadOwnAsync` returns before the clean-up; the dialog does not clean). Today: I2-acked-object-stays in 56–172 of 200 seeds per topology, I2-expired-stays in up to 199 | C# `KnownGap_TwoPhonesAcknowledged_NothingElseSent_TheFilesStay` (send, both pull, dialog opened → still there); model any `--policy today` seed, e.g. seed 0 | PC: `PhoneReading.OwnStorage.cs` (clean-up only in `UploadOwnAsync`) | §6.5 "每次发送成功后顺便清理一遍…不另开定时任务" | **Spec gap** (code does what §6.5 says) | `cleanup-on-open` (dialog open + app start, also with no phone): I2-acked/expired/orphan/slot go away. The extra trigger must first check `tlm-inbox.json` (`CheckId`): without it a PC whose folder was taken over cleans the new inbox (I7-other-inbox-deleted, e-same-folder/case-insensitive with the fix only) |
| **B1** | A phone rewriting its device record (rename, an app update changing `features` — every 0.9.19 phone did once —, a key update; or its marker PUT refused with 503 after the `.tlm` went) is left out by `Devices()` (record ≠ marker); the PC then (a) deletes what the other phones acknowledged though this one never had it (I1-early-delete), (b) says "removed on the phone" (I10), (c) if it was the only phone, deletes the upload it just made and opens pairing ("no phone", I11) | C# `KnownBug_APhoneRewritingItsRecord_IsLeftOut_AndLosesTheDocument`; model `--seed 7 --steps 255` (today, a-1pc-3phones): `PC-A deleted q6ybgy (a.md v2, acknowledged) before phone2 had it` | PC: `StorageInbox.Devices` + `ActivePhones(DevicesOf)` as the set to wait for | §6.4 "当前每一部手机（devices/ 里 phone 的记录）" vs §6.1 "核对不上就当暂时没有这条记录" | **Code bug** (+ spec wording: "absent for display", not "absent for waiting") | `phones-from-listing`: wait for every listed device id but the PC's own: I1/I10/I11 gone in all 2200 seeds |
| **B2** | Any failure after the upload (503 listing devices, the app closed, B6) — the doc id and version are saved only after upload, devices and clean-up: the next send of the file reuses the version with other content (I3-version-reused, 19–115 seeds); phones that had the first keep its text (I4-stale-content); a repeated first send gets a new doc id and shows twice (I3-duplicate) | C# `KnownBug_AFailureAfterTheUpload_ReusesTheVersion`; model `--seed 0 --steps 76 --trace` (a.k.a. today, a-1pc-3phones: the marker's PUT refused, the next send of c.md reuses v2) | PC: `PhoneReading.SendOnceAsync` (state written after `UploadOwnAsync`) | §5.1 `version` "每次发送加 1", R26 | **Code bug** | `version-first` (save doc id + version before the upload): I3-version-reused, I4-stale-content gone |
| **B6** | One device marker that does not parse (a phone's PUT cut off on a server that keeps partial files, any stray file): `ReadyMarker.Check` throws `System.Text.Json.JsonException`, `Devices()` catches only `ProtocolRejectedException` — every send (after its upload → B2) and the device list fail until the phone rewrites it; the clean-up never runs (I12, then I2-* even with the fixes) | Found by the C# random run (real StorageInbox): stack `CanonicalJson.ParseObject ← ReadyMarker.Check ← StorageInbox.Devices`; model b-2pcs-both fixed seed 112 | PC: `Objects.cs ReadyMarker.Check` / `StorageInbox.Devices` | §4.4 1, §6.3 "解不开、核对不上的不算" | **Code bug** | Not in a policy: catch JSON errors in `ReadyMarker.Check` as `ProtocolRejectedException` |
| **B5** | A start over cut off half way (503/crash; S3 deletes key by key): `StorageInbox.Create` deletes objects/, devices/, acks/, pair/ before writing the new `tlm-inbox.json` — the phones find their records gone under the same inbox id and take themselves for **removed**, not "started over" (I6-stopped-wrongly); the PC stays on the old inbox with its documents gone | C# `KnownBug_AStartOverCutOffHalfWay_TellsThePhonesTheyWereRemoved` | PC: `StorageInbox.Create` order | §6.3 (重新开始) | **Code bug** (order) | `startover_id_first` (write `tlm-inbox.json` first): phones then see OTHER and are asked to pair again |
| **G3** | An object marker that does not parse never expires (`Cleanup` cannot read `expires`) — it stays for good | C# `KnownGap_ATruncatedMarker_…` + random runs (I2-expired-stays with the fixes) | PC: `StorageInbox.Cleanup` | §4.2/§6.5 | **Gap** | Fall back to the marker's mtime + 30 days |
| **P2** | The same truncated marker on the phone: `readMarker` throws REFUSED → marked seen and acknowledged → the document is never shown, and the ack lets the PC delete it (I3-ack-unkept, I4-lost) | Kotlin `aTruncatedMarkerIsRefusedForGood_knownBug` (KNOWN=1, real OwnInbox); model a-1pc-3phones fixed seed 164 | Phone: `Storage.kt readMarker` + `Sync.kt` REFUSED branch | §4.4, §6.2 3 ("取不到…下次再试") | **Code bug** (only on servers that leave cut-off PUTs; atomic-puts topology: none) | Treat a marker that does not parse like MARKER (skip, try next time) |
| **P1** | A rename (or new features / key) within 60 s of the last `devices/` listing re-registers without checking: a phone the PC has just removed writes its record back and never learns it was removed (I6-re-registered-after-removal, I6-removal-unnoticed; 1–9 seeds per topology, also with the real Kotlin OwnInbox) | model a-1pc-3phones fixed seed 104 (288 steps); Kotlin random run | Phone: `Sync.kt renameIfNeeded` (skips `registered()` inside the minute) | §6.3 "不自己重新登记" | **Code bug** | Before rewriting the record, check it is still there (GET its own marker) |
| **P3** | A phone that has just joined, on a storage whose listing lags more than a minute, takes itself for removed (its record not listed twice a minute apart) and stops (I6-stopped-wrongly) | model g2-old-phone-later fixed seed 65 (266 steps; lag 600 s) | Phone: `Sync.kt ownChecks` | §6.3 "隔至少 1 分钟再列一次" | **Gap** (only with listing lag > 1 min) | Confirm by GET of its own marker (read-after-write) before deciding |
| **G4** | After a start over the PC forgets its document ids (state `docs` = {}): a phone paired again shows each re-sent document twice (old inbox's copy and the new one) (I3-duplicate: 50 of 200 seeds in f-startover-repair even with the fixes) | model f-startover-repair fixed seed 2 (113 steps) | PC `OpenOwnInboxAsync` (new state) / phone keeps the replaced inbox's documents | §6.3, R4 | **Gap** (UX) | Keep `docs` across a start over (versions go on), or the phone drops/merges the replaced inbox's documents |
| **G5** | A send that stalls more than a day between its `.tlm` and its marker (PC asleep mid-send), with listing lag: the clean-up deletes the `.tlm` as half-written though its marker is there now; phones get 404 until expiry (I1-ready-tlm-deleted, I4-not-delivered; 1–9 seeds) | model atomic-puts fixed seed 27 (32 steps) | PC: `StorageInbox.Cleanup` | §6.5 half-written rule | **Gap** (rare) | GET the marker before deleting a "half-written" `.tlm` |
| **V2-a** | v2: the PC decides "every phone reads `to`" from the records it could open; a record mid-rewrite is skipped, so `to` is used while an old phone is there, which then downloads objects not for it | model g-mixed-versions v2 seed 46 (217 steps): the old phone renamed, the PC opens only phone2's record and sends v5 `to=phone2`; phone1 downloads it | v2 PC design | §4.6 "每部手机的设备记录都声明了 to" | **Spec gap** | A listed device whose record does not open counts as "does not read `to`" |
| **V2-b** | v2: an old phone (no `features`) that joins after `to` objects exist downloads and shows them (I3-not-for-me, 2–96 seeds; most in g2-old-phone-later) | model g2-old-phone-later v2 | v2 design | §4.6 "之后才加入的手机…看不到" (true only for phones that read `to`) | **Documented limitation**, but the spec sentence is wrong for old phones | Say so in §4.6; or the PC stops using `to` (and warns) once an old phone joins |
| **V2-c** | v2: a recall goes to the last send's list only; phones that got earlier versions under other lists keep showing them (I4-recalled-still-shown, 1–6 seeds) | model b-2pcs-both v2 seed 76: b.md v2 to phone2, v3 to phone1, recall `to=phone1` → phone2 still shows v2 | v2 design | §4.6 "撤回指令：名单与…最近一次发送的名单相同" | **Spec gap** | Recall to the union of every list the document was sent to (or no list) |

Nothing else failed: no early deletion with the fixes, no mixed inboxes (I3-mixed-inbox), no PC touching another
folder (I7-folder-crossed), no leftover after quiescence that is not one of the above.


### 4.1 Fixed on the PC and in the spec (2026-12-05, feat/proto-v2-pc)

| # | Fix | Where |
| --- | --- | --- |
| G1 | Clean-up after a send (also with no phone left), when Phone reading opens, a minute after the start, every 30 min while objects wait; `tlm-inbox.json` read first, another inbox's folder left alone | §6.5; `PhoneReading.OwnStorage.cs` (`CleanUpOwnAsync`, `StartCleanupLoop`), `StorageInbox.Cleanup` (`NotOurs`, `Left`) |
| B1 | Wait for every listed device but the PC's own, its record readable or not; shown by the name it had; not "removed on the phone" | §6.3, §6.4; `StorageInbox.Devices(unreadable)`, `DevicesOf`, `WaitedFor` |
| B2 | Doc id and version saved before the upload (relay and own storage) | §6.4; `SendOnceAsync` |
| B5 | `StorageInbox.Create` writes `tlm-inbox.json` first. A start over cut off after it leaves a folder the PC no longer owns: it says so (Start over again) and touches nothing there meanwhile | §6.3 |
| B6 | `CanonicalJson.ParseObject` / `ReadyMarker.Check` refuse a file that does not parse as `ProtocolRejectedException` | §4.4 |
| G3 | A marker that does not parse expires at its file's time + 30 days | §6.5 |
| G4 | The documents' ids and versions carried over a start over (and a switch of relay / storage) | §6.3; `CarriedDocs` |
| G5 | A `.tlm` without a listed marker: its marker GET first, kept if there | §6.5 |
| — | The acks of a `.tlm` deleted as half written go in the same round (found while re-running: I2-orphan-ack) | `StorageInbox.Cleanup` |
| — | A send that fails writing its content or marker deletes what it left (a cut-off marker no phone can read otherwise stays 30 days) | `UploadOwnAsync`; C# `AFailedSend_LeavesNothingBehind` |
| — | A removed phone whose record comes back is judged by the record (2026-12-06; the first version, by "a code is shown", removed a phone that paired again >90 s after its QR code or as the QR code was shown again - the real PC + phone check's BUG1): its `added` (the time it joined, kept by rewrites, §4.5) other than the one it had when removed (or later than the removal) - paired again, kept; the same (a rename that crossed the removal) or not opening - removed again. Only while `tlm-inbox.json` names this inbox. Removed ids kept 180 days or until a start over | §4.5, §6.3; `StorageInbox.RemoveAgain`, `PairedAgain`, `RemoveReturnedAsync`; `reference.remove_again`; C# `ARenameCrossingTheRemoval_IsRemovedAgain_AndThePhoneStops`, `ARemovedPhonePairingAgain_IsKept_HoweverLate` (30 min late; as the QR is re-shown) |
| — | `acks/` made with the inbox (and on a start over): a phone's first ack is one PUT | §6.1; `StorageInbox.Create` |
| V2-a | A listed phone whose record does not open counts as not reading `to` | §4.6; `DevicesOf`, `ChoiceNow` |
| V2-b | Spec: old phones joining later see `to` objects; the PC checks the listing again before writing `to` and stops offering it | §4.6; `UploadOwnAsync` |
| V2-c | Spec: a recall to the union of the lists (the PC has no recall yet) | §4.6; `reference.recall_recipients` |

Left to the phone (being fixed there): P1 (I6-re-registered-after-removal, I6-removal-unnoticed), P2 (I3-ack-unkept and
the I4-lost / I4-not-delivered that follow from it), P3 (I6-stopped-wrongly); and a malformed `to` read as "not for me".

**Results after the fixes (2026-12-05 evening).** Python model, `today`, 200 seeds × 300 steps per topology (the test machine):
every code left is a phone's —

| Topology | Codes (seeds out of 200) |
| --- | --- |
| a-1pc-3phones | I3-ack-unkept 3 (P2), I6-re-registered-after-removal 6, I6-removal-unnoticed 4 (P1) |
| b-2pcs-both | I3-ack-unkept 2, I4-lost 1 (with I3, P2); I6-re-registered 5, I6-removal-unnoticed 4 (P1) |
| c-2pcs-one-only | I3-ack-unkept 3, I4-lost 1 (P2); I6-re-registered 6, I6-removal-unnoticed 3 (P1) |
| d-two-installs | I3-ack-unkept 2, I4-lost 1 (P2); I6-re-registered 6, I6-removal-unnoticed 4 (P1) |
| e-same-folder | I3-ack-unkept 1 (P2); I6-re-registered 1 (P1) |
| f-startover-repair | I3-ack-unkept 1 (P2); I6-re-registered 2, I6-removal-unnoticed 1 (P1); I6-stopped-wrongly 1 (P3) |
| g-mixed-versions | I3-ack-unkept 3, I4-lost 1 (P2); I6-re-registered 5, I6-removal-unnoticed 4 (P1) |
| g2-old-phone-later | I3-ack-unkept 2, I4-lost 1 (P2); I6-re-registered 7, I6-removal-unnoticed 6 (P1); I6-stopped-wrongly 1 (P3) |
| skew | I3-ack-unkept 1 (P2); I6-re-registered 8, I6-removal-unnoticed 6 (P1) |
| case-insensitive | I6-re-registered 2, I6-removal-unnoticed 1 (P1) |
| atomic-puts | I6-re-registered 1, I6-removal-unnoticed 1 (P1); I6-stopped-wrongly 1 (P3) |

No I1, I2, I3-version-reused, I3-duplicate, I4-stale-content, I7, I10, I11 or I12 in any seed. Two invariants were
narrowed to what the PC can keep: I3-not-for-me does not count a phone the PC had not listed when it wrote the object
(V2-b, documented), and a deletion in a folder that another inbox took over meanwhile is not an early one.

**Final (2026-12-06):** the phone as merged in typeleaf-android main (its record's `added` kept over rewrites; on
leaving, its record deleted only while `tlm-inbox.json` still names the inbox it leaves), the model's phone the same;
today's PC: 11 topologies × 200 seeds × 300 steps, 2200 runs, about 1.32 million storage requests - **no violation in
any run.** C# (SIM_SEEDS=300, on the test machine): no violation with the phone as it is; 0.9.19 before P2 only
I3-ack-unkept (5 of 300). (One more invariant narrowed: a PC deleting its own earlier inbox's object - a clean-up begun
before its start over, finishing after it - is not I7.)

**Latest (2026-12-06, after the real PC + phone check's BUG1):** a removed phone's returning record judged by its
`added`, `acks/` made with the inbox, Remove checking `tlm-inbox.json` first (the matrix found a PC whose shared folder
another PC had taken over removing that inbox's record of the same phone). Python model, today's PC and the fixed phone
(which keeps its record's `added` over rewrites), 11 topologies × 200 seeds × 300 steps: **no PC violation**; one seed
in case-insensitive (I6-stopped-wrongly, seed 29) is the phone's: two folders that are one on a case-insensitive server,
the phone joined the new inbox there and then left the old one - its leaving deleted `devices/<own id>`, which is also
its record in the new inbox (a phone fix: before deleting its record on leaving, check that `tlm-inbox.json` still names
the inbox it leaves). C# (SIM_SEEDS=300): with the phone as it will be, no violation in 1 PC × 3 phones nor 2 PCs ×
2 phones; with 0.9.19 before P2, only I3-ack-unkept (5 of 300); the project 77 passed, 7 skipped.

Before that (2026-12-05 night): with the phone fixed and a removed phone's returned record removed again (then by "is a
code shown"), 2200 runs without a violation; earlier five seeds had the rename/removal race, and the first version of
the fix crossed inboxes on a shared folder.

Earlier the same day, C# (real `StorageInbox`, SIM_SEEDS=300, 150 steps): with the phone as it will be (P2 fixed) no violation in 1 PC × 3
phones nor 2 PCs × 2 phones; with today's phone (0.9.19) only I3-ack-unkept (24 of 300, P2); the former PC order
(`Policy.Old`) fails only its known ways. The whole MobileProtocolTests project: 73 passed, 7 skipped (the live-server
tests and the phone's P2). E2E PR50: opening Phone reading cleans up an acknowledged object on the test WsgiDAV.

## 5. Not covered

- The PC's HTTP clients (WebDavClient/S3Client: retry on a new connection, back-off) inside the C# harness: SimStorage
  is a StorageClient below them, so their faults reach StorageInbox directly (the Python model has the client
  semantics; FaultProxyTests/GentleStorageTests cover the HTTP layer).
- The phone app's real Sync.kt/Library.kt (Android-only module): ported into the Kotlin test and the model, not run.
- Packages are JSON rather than ZIP (§5); the pairing slot exchange has no SPAKE2 maths (files and timing only); key
  updates (not written on own storage) and the relay are out of scope.
- Real services (Jianguoyun, Nextcloud, MinIO, R2): the knobs are assumptions from §6 and earlier incidents.
- The Kotlin run interleaves by threads only in its "PC and both phones at once" step, so its seeds are not exactly
  reproducible; the model and the C# runs are.
