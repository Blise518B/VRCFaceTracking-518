# Maintenance notes & backlog

Living list of known debt in this fork, roughly in priority order. Anything
finished moves to **Done** at the bottom with the commit that did it, so the
history of *why* a thing looks the way it does stays with the code.

Priority = (Impact + Risk) x (6 - Effort), each scored 1-5.

---

## Invariants — read before touching the tracking path

These are load-bearing. Breaking one produces a symptom that looks like
"tracking is janky" and takes hours to trace back.

1. **Nothing on the 100Hz path may block.** The send loop is
   `ParameterSenderService.ExecuteAsync` -> `UnifiedTracking.UpdateData` ->
   mutations -> parameters -> `OscSendService`. No file I/O, no process
   enumeration, no sockets with timeouts, no `Task.Run` hops, and no allocations
   at all - not even boxing. Whatever the loop allocates, it eventually starts a
   garbage collection on the tracking thread itself: boxing in `BaseParam.ParamValue`
   (5 KB a tick) did, and showed up as the periodic ~45 ms "parameters" spike. Write
   values with `OscMessage.SetValue<T>`, never the `object` `Value` setter. If you
   need a source name or a module name there, cache it
   (`TrackingSourceDetector.ScanCached`, not `Scan`). PerfWatch's "(GC n ms of it)"
   after "parameters max" says when a collection landed inside the phase.
2. **Handlers on the IPC receive path may not throw.** An exception there used
   to fault the receive task and silently stop *all* tracking. There are now two
   catch-alls (`HandleModulePacket`, `UdpFullDuplex.ListenAsync`); keep both.
3. **`AvailableSandboxModules` is only touched under `lock`.** The IPC thread
   adds to it on handshake while the initialize worker tears it down.
4. **Unhandled exceptions on a plain `Thread` kill the process.** Every
   long-lived thread body here is wrapped. Keep it that way.
5. **Mutation fields must be instance fields to persist.** Newtonsoft ignores
   statics, so a `static` tuning value silently never saves. (Upstream's
   `Filter` mutation still has this bug.)
6. **`ReplyUpdatePacket`'s wire layout is shared by two processes.** Layout is
   `[4B magic][4B type][4B size][16 header floats][EXPRESSION_COUNT floats]`.
   Both sides ship together, but changing the order breaks tracking silently.
   The native face tracking blob is the other fixed layout, and VRChat owns that one:
   `/tracking/face/v1`, exactly 102 bytes (VRChat drops any other size), bytes 14-101 in
   `UnifiedExpressions` enum order. `FaceTrackingBlob` relies on that order, so the enum
   never gets an entry inserted or moved.
7. **No unbounded UI over data that lives all session.** Every live XAML object is
   visited by every garbage collection, and those collections pause the send loop
   too. The Output page once held 5,163 log lines with six behaviours each and made
   every GC a 90 ms - 1.4 s tracking freeze. Cap what a page shows, virtualize the
   list, and detach from static collections on `Unloaded` (a bound `ItemsSource` on a
   static collection keeps the whole page alive). The same goes for anything a page or a
   transient view model hooks on a singleton: pages are created anew on every
   navigation, so a `+=` in a constructor is one more page kept alive per visit.
   Subscribe on `Loaded`, unsubscribe on `Unloaded` (`MainViewModel.Start/Stop`).
8. **A module process must never be left without an update pump.** It kills itself
   after 60 s of silence and the supervisor reads that as a crash. A module that
   initializes nothing goes on standby (`UnifiedLibManager.PutOnStandby`).
9. **A parameter that is dropped must be switched off, not just forgotten.** A
   relevant `BaseParam` is subscribed to the static `OnUnifiedDataUpdated`, which keeps
   it alive and sending every tick. `BinaryBaseParameter` once recreated its bits on
   every reset and dropped the old ones, and after a day each bit went out 108 times a
   tick. Reuse child parameters, or call `Deactivate()` on the ones you let go.
10. **Values are sent on change, so a lost datagram must be repaired by a re-send.**
   VRChat does drop OSC messages. `ParameterSenderService.ResendUnchanged` re-sends
   settled values (100 ms after settling, then about once a second); don't remove it
   to save traffic without measuring confirmation rates first.
11. **A received `OscMessage` lives only as long as its handlers run.** The receive
   loops (`OscRecvService`, `OscRouterClient`) call `Release()` once
   `OnMessageReceived` returns, which frees its native copy and takes it off the
   finalizer queue: VRChat echoes thousands of messages a second, and as finalizable
   objects they kept the GC busy on their own. A handler that needs a value later
   must copy it out (`msg.Value`) while it runs; afterwards `Value` is null.
12. **Native face tracking stops when tracking stalls.** `NativeFaceTrackingSender`
   sends one neutral blob and then nothing once no module has delivered new data
   for 500 ms (`NativeFrameGate`), so VRChat can take the face back. Repeating the
   last frame instead froze the avatar's face. New data is a frame that changes a
   value its module's slot carries (`ReplyUpdatePacket.TrackingChanged`), never a
   packet arriving: module processes answer every poll with their last values,
   stalled or not. Keep the five-tick grace too. Our own GC pauses stop the receive
   thread with the send loop, and without it each pause over 500 ms would flash a
   neutral face. `tools/native-ft-stall-check` checks all three.
13. **Every avatar load goes through `AvatarSync`.** A load re-maps every parameter
   (`ResetParam`, global state), so two at once race and the last to finish wins, older or
   not. Hand changes to `AvatarSync.Request`; don't call `OscQueryConfigParser.LoadAvatar`
   from anywhere else. And don't rely on `/avatar/change` alone: VRChat skips it now and then,
   which is what the 3 s check is for (FORK-NOTES.md, "Avatar changes").
   `tools/avatar-sync-check` checks it.
14. **Every shape belongs to exactly one slot, and test mode owns a slot whole.** The eye slot
   is the eye data plus shapes `EyeSquintRight` to `BrowOuterUpLeft`. The face slot is every
   shape after that (`ReplyUpdatePacket.FIRST_FACE_SHAPE`; upstream overlapped them on
   `BrowOuterUpLeft`). `NeutralOverride`, the Tracking Debug source column and
   `SimulatedTrackers` all use the same split, so a change to one is a change to all. While
   test mode owns a slot, `ApplyTrackingFrame` skips it. Only `TestMode.Tick` writes it, on the
   send loop before the mutations. While test mode is on, Calibration learns from neither
   slot, a slot left on "Your tracker" included. The tracking-active switches go through
   `TestMode.TrackingActive`, so they are on for a slot test mode owns even with no module.
   `tools/test-mode-check` checks it.
15. **A reset applies before anything touches the data folder.** `ResetToDefault.TryApply`
   runs in the `App` constructor, before the host is built: no service has read a setting,
   loaded a module or opened a file in `%APPDATA%\VRCFaceTracking` yet. Anything new that reads
   or writes there at startup goes after it. `LocalSettingsService.HadSettingsFile` must stay
   the check made at construction, because a new install's starter modules depend on it.
   Queued installs (`pending-modules.json`) run in `ActivationService.StartupAsync`, before
   `_libManager.Initialize()`. `tools/reset-check` checks it.

---

## Backlog

### 1. No automated tests at all — P: 40 (Impact 4, Risk 4, Effort 2)
The fork has zero test coverage; every change is validated by putting on a
headset. The cheapest high-value coverage, in order:
- `ReplyUpdatePacket` encode -> decode round-trip (this serialization was
  rewritten by hand and is only verified by "tracking still works").
- `TrackingCompatibility` Quest Pro / Vive transforms against known input
  vectors — pure math, no hardware.
- `TrackingSourceDetector.Decide()` truth table (Auto/Always/Never x
  detected/not x strong/weak) — pure logic, no probes.
- `ResponseCurve.Evaluate` boundary behaviour.
A `VRCFaceTracking.Tests` xunit project against Core would cover all of it,
runs in CI-less local `dotnet test`, and needs no hardware.

### 2. Global mutable statics make behaviour order-dependent — P: 21 (I 3, R 4, E 3)
`UnifiedTracking.Data`, `UnifiedTracking.OnUnifiedDataUpdated`,
`ParameterSenderService.SendQueue`, `UnifiedLibManager.EyeStatus/ExpressionStatus`
and the static `_sandboxServer` are process-wide singletons. This is inherited
from upstream and is why item 1 is hard. Not worth a big-bang refactor; the
pragmatic path is to introduce interfaces where a test needs a seam and leave
the rest alone.

### 3. Dead receive machinery in `UdpFullDuplex` — P: 20 (I 2, R 2, E 1)
`ReceiveThread()`, `ReceiveCallback()`, `ReceivePackets()` and
`OnReceiveShouldBeQueued` are a `BeginReceive`-based path superseded by
`ListenAsync`. `ReceivePackets()` is still *called* from `ModuleProcessMain`,
but only behind `_shouldCallReceive`, which is only set from the callback that
path would install — so it is unreachable in practice. Confusing rather than
harmful; delete it and the `_shouldCallReceive` plumbing.

### 4. Two overlapping module registries — P: 18 (I 3, R 3, E 3)
`_moduleThreads` and `AvailableSandboxModules` hold overlapping state and are
both torn down (the second pass no-ops because the process has exited). One
list with a clear lifecycle would remove a whole class of "which one is
authoritative?" questions.

### 5. `Initialize()` has no re-entrancy guard — P: 16 (I 2, R 2, E 1)
Nothing stops two initialize workers running at once if `Initialize()` is
called again while one is in flight. `ModuleHotSwapService` guards its own
calls with `_reinitInFlight`, but that protects only that caller. Guard it in
`UnifiedLibManager` itself.

### 6. `ModuleProcessMain` polls with `Thread.Sleep(1)` — P: 15 (I 1, R 2, E 1)
1000 wakeups/sec per module process purely to check a queue. Correct but
wasteful on a laptop; a `ManualResetEventSlim` would idle properly.

### 7. `OscMessage` owns native memory with no `Dispose` — P: 12 (I 2, R 2, E 3)
The `(address, type)` constructor `AllocHGlobal`s and only the *parse*
constructor's pointer is freed in the finalizer, so those allocations are never
released. In practice this is a fixed ~600-message allocation made once at
startup and reused forever, so it does not grow — but it is a leak by
construction and would bite if parameters were ever rebuilt per avatar.
Make it `IDisposable` and free `_meta.Value`.

### 8. Three empty `catch {}` blocks — P: 12 (I 2, R 2, E 1)
Each should either log at Debug or carry a comment saying why silence is
correct. Silent swallowing is how the IPC bug stayed invisible for so long.

### 9. `Encode`/`Decode` still route through `Task.Run` in `OscMessage` — P: 9
`OscMessage.Encode` is now unused by the hot path (the send service calls the
native function directly) but still exists with its old signature. Retire it or
make it synchronous so nobody reintroduces the hop.

### 10. Every avatar change resets all parameters twice — P: 16 (I 2, R 2, E 2)
Native OSC and the 518 router both deliver `/avatar/change`, so `HandleNewAvatar` runs
twice (every avatar load is in the log twice). Each run resets all ~600 VRCFT
parameters from the OSCQuery tree, and each reset regex-matches every parameter against
the avatar's ~800. Drop a repeated `/avatar/change` for the same id within a second.
(Half of this went with `78842d1`: the name lookup through `AvatarConfigParser.ParseAvatar`
reset everything a second time per run; the name now comes from `/avatar/name`, or from a
lookup that resets nothing.)

### 11. Module IPC allocates ~3 KB per frame — P: 8 (I 1, R 1, E 2)
`VrcftPacketDecoder` makes a new `ReplyUpdatePacket` (two float arrays) for every
datagram, on top of `UdpReceiveResult`'s own buffer: ~250 KB/s at 72-90 Hz. It dies
young, so each collection stays cheap, but since the send loop and the received OSC
messages were fixed it is the largest steady allocator left. A reused packet per
decoder and a reused receive buffer would remove it. Measure before and after.

### 12. `OscQueryService` assigns `OnMessageReceived` instead of adding to it — P: 10 (I 1, R 1, E 1)
`recvService.OnMessageReceived = HandleNewMessage` wipes every handler attached
before `InitializeAsync`. The lite build works around it; in the full app a Home
page that loaded first counts no incoming messages. Use `+=`.

---

## Done

- **Sentry reporting to upstream's project removed** (`e43082a`). The fork
  shipped upstream's hardcoded DSN in `App.xaml.cs` (x2) and
  `appsettings.json`, so every crash — including ones in fork-only code — was
  filed into the upstream maintainer's error tracker, and every user's crash
  telemetry went to a third party they never agreed to. `CrashReportService`
  writes better local reports anyway.
- **IPC packet handler could kill all tracking silently** (`bdf17e1`). Indexing
  the module list with a `-1` "not found" sentinel threw into the UDP receive
  loop, faulting it permanently. Also fixed: teardown iterating a live
  collection (process-killing `InvalidOperationException` on the initialize
  worker) and a `NullReferenceException` in the teardown failure path. The
  220-line lambda inside `Initialize()` became named handler methods.
- **Periodic ~430ms tracking freeze** (`6ff5c47`). Curve-profile auto-switch ran
  a blocking source scan on the tracking thread every 5s. Added
  `ScanCached()`, moved the sweep out of the cache lock, and streamlined the
  100Hz path (no threadpool hops, reused buffers, no per-frame LINQ). Also
  fixed a leaked 100Hz UI handler, 100ms added OSC receive latency, and an
  unsynchronized queue in the module process.
- **Loop ran at 64Hz instead of 100Hz** (`5c38b5f`). Windows 11 ignores
  `timeBeginPeriod` for minimized/occluded windows — i.e. the whole VR session.
  Opted out via `PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION`.
- **Send-loop gaps and the ~45 ms "parameters" spike were GC** (`abd1396`). The
  loop boxed ~5 KB per tick, so collections started on the tracking thread itself.
  Received OSC messages were finalizable, and the source sweep left ~450 `Process`
  objects per pass, so collections came often and went deep. Settings, VRChat Output,
  Home's view model and probably Mutations leaked once per visit, and full collections
  got slower as the session went on (the 16 h log of 2026-10-21: ~270 ms stalls once a
  minute after the first 20 minutes). Invariants 1, 7 and 11. Also fixed: the BrokenEye
  probe's abandoned connect behind "Ignored an abandoned socket task" (~6/min).
  PerfWatch now separates GC from scheduling per tick.
