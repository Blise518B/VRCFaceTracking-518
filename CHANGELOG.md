# Changelog

Release numbering for **VRCFaceTracking 518 Edition**, a personal fork. These numbers
are the fork's own and start at 1.0.0; they are unrelated to upstream VRCFaceTracking's
version, which is recorded per release as the base it was built from.

Format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

**Cutting a release** (GitHub builds it; nothing is uploaded by hand)
1. Bump `<Fork518Version>` in `Directory.Build.props` and turn `[Unreleased]` below into
   `## [X.Y.Z] - date`. That section becomes the release notes word for word.
   Put the few changes a user would notice at the top of `WhatsNew.Releases`
   (`VRCFaceTracking.Core/Services/Updates/WhatsNew.cs`), under the same version: that is
   what the app shows after updating.
2. Commit and push `master`. The Build workflow builds every push, so check it went green.
3. Tag and push the tag: `git tag 518-vX.Y.Z` then `git push origin 518-vX.Y.Z`.
   GitHub Actions builds again, checks the tag matches `<Fork518Version>` and that this
   file has the section, then publishes the release with `VRCFaceTracking-518-Windows.exe`
   and `VRCFaceTracking-518-Windows.zip`. Running copies offer it within one start.
4. Use **`518-vX.Y.Z`**, not `vX.Y.Z`. The local clone carries upstream's tags
   (`v1.0` … `v4.0.0`), so an unprefixed fork tag would collide with an upstream one.
   Push only the one tag, never `git push --tags`: that would publish all of upstream's.

The two file names never change: the README's download button points at
`releases/latest/download/…`, and the in-app updater looks for the zip by name.
`package.ps1` makes the same two files locally for a test build.

---

## [Unreleased]

## [1.6.0] - 2026-12-19
Based on upstream VRCFaceTracking 5.4.5.

### Added
- **Reset to default.** A new button in Settings for when the app is in a state you can't get
  out of, like deleted or half-removed modules. It asks first and lists exactly what happens.
  Every setting goes back to its default (sources, launch buttons, OSC ports, calibration,
  curves and mutations). Your modules are removed and installed again fresh from the Module
  Registry, including one stuck on "Please Restart VRCFT", and the Virtual Desktop and Steam
  Link modules are added. Modules added from a file are not installed again. Everything is
  moved to `%APPDATA%\VRCFaceTracking-reset-backups` first, so nothing is lost; the last three
  resets are kept. Then the app restarts, and a banner says what came back and where the
  backup is. This replaces upstream's hidden "Reset VRCFT" under Risky Settings, which deleted
  everything with no backup.
- **A new install comes with the Virtual Desktop and Steam Link modules.** The very first start
  of a brand-new install (no settings yet, no module installed) installs both from the Module
  Registry, and the Sources page starts the one your headset connects through. An update, or a
  PC that already had VRCFaceTracking, gets nothing new. If the registry can't be reached, they
  install at the next start.

## [1.5.0] - 2026-12-17
Based on upstream VRCFaceTracking 5.4.5.

### Added
- **Test mode: try an avatar's face tracking on the desktop.** A new Test Mode page in the
  sidebar has 19 fixed faces and two analog sticks: one for the eyes, one for the mouth (up a
  smile, down a frown, left and right). It also has a strength slider, a pupil slider, auto
  blink and a face cycle. It simulates the tracker as well as the face: pick Quest Pro, Vive
  Pro Eye, Dream Air or Babble for the eyes, and Quest Pro, Vive Facial Tracker or Babble for
  the face. Each turns the face into what its real module would send, with the module's own
  mapping, so you get a good idea of how your avatar looks on hardware you don't have. Either
  slot can stay on your real tracker instead. A table shows what each tracker sends for the
  face on screen. No headset or tracker module has to run: test mode also turns on the
  avatar's `EyeTrackingActive`, `ExpressionTrackingActive` and `LipTrackingActive` switches for
  the parts it drives, and turns them off again when it stops. Test mode is off at every start
  and never changes your saved calibration. While it runs, every other page shows a banner
  with a Stop button.

### Fixed
- **The left outer eyebrow no longer flickers with separate eye and face trackers.** A bug from
  upstream: the face module's frame also covered the left outer brow, the last of the eye
  tracker's shapes. So with one module for the eyes and another for the face (Dream Air eyes
  and a Babble face, say), that one brow switched between the eye tracker's value and the face
  module's, usually 0, many times a second. Every brow is the eye tracker's now. A module that
  tracks both eyes and face behaves as before.

## [1.4.0] - 2026-11-27
Based on upstream VRCFaceTracking 5.4.5. From this version on, the app tells you what changed
after an update.

### Fixed
- **Face tracking no longer stops after switching avatars quickly.** VRChat doesn't always say
  when you switch avatars: on 2026-11-27 it sent nothing for a switch back to a native face
  tracking avatar, and the app stayed on the avatar before, sending parameters the new one
  doesn't read, until the next switch. The app now asks VRChat every 3 seconds which avatar is
  on and loads it if it isn't the one it has. After a switch it waits 1.5 seconds for VRChat to
  finish setting the avatar up, reads it again while VRChat still shows the old one, and loads
  one avatar at a time, so a quick back-and-forth can't end on the wrong one. The log names
  every avatar it loads and says when VRChat switched without telling.
- **Switching pages no longer waits behind VRChat's parameter stream.** Everything VRChat
  sends back (every avatar parameter change, about 2,000 a second with a native face tracking
  avatar) arrives twice: directly, and through OSC Router 518. The router copy was handled on
  the window's own thread, which woke about 4,000 times a second for it and used a fifth of a
  core while the app sat idle. Clicks such as Module Registry or VRChat Output queued behind
  that, and when Process Lasso lowered the app's priority the window could hang for seconds.
  The router copy is now handled in the background, like the direct one.
- **A stalled tracker no longer freezes a native face tracking avatar's face.** On an avatar
  that uses VRChat's native face tracking, the app kept sending the last face it had after the
  tracker stopped (headset off, Virtual Desktop paused, a tracking app closed). The avatar froze,
  maybe with its eyes shut or mouth open, and VRChat never went back to its own eye movement
  and blinking. Now, about half a second after the last new tracking data, the app sends one
  relaxed face and then nothing until tracking returns, which lets VRChat take the face back.
  If the tracking module stops, it does this at once. The log says when it pauses and
  resumes.

### Added
- **What's new after an update.** The first start after an update opens a short window with
  what changed, one page per version (Back and Next when an update skipped some), and a
  **Take me there** button for changes that have a place in the app. A new install doesn't show
  it. Settings, Updates, **What's new** opens it again.
- **The log says when the window freezes, and why.** A line from `UiWatch` names the page,
  how long the window did not respond and whether it was busy, paused by a garbage collection
  or waiting for CPU at low priority. Once a minute a Debug line says how busy the window's
  thread was.
- **Dream Air Eyes page.** Shows in big letters which eye-tracking variation drives the avatar
  right now and where lids, wide eyes, squint and brows each come from (SRanibro, Babble, ETVR
  or Tobii), with one-click variations and a per-signal switch. Needs the DreamAir eye module
  build with the eye mix. It also warns when the Babble module holds the eye slot and fixes that
  with one button. The page is in the sidebar only on a PC with a Pimax headset or the
  DreamAir eye module.
- **SRanibro as the Dream Air's Tobii bridge**, next to BrokenEye: pick one on the Dream Air Eyes
  page. Only the chosen one is started, before the camera apps.
- **The Tobii bridge starts again on its own.** While the Pimax is connected, a bridge that isn't
  running is started, and one that runs without the eye tracker (it started before Pimax's
  runtime had it) is restarted, up to three times per headset connection. A Restart eye bridge
  button does the same by hand.

## [1.3.0] - 2026-11-19
Based on upstream VRCFaceTracking 5.4.5. Modules built for VRCFaceTracking 6.0, such as
QFTPlus, now load.

### Changed
- Modules now bind against Core/SDK **6.0.0.0**, the same identity as upstream
  VRCFaceTracking 6.0, whose module API this fork matches. Modules built for 6.0 load
  as they are, and every 5.x and older module still does. Settings and crash reports
  still name upstream 5.4.5 as the code base.

### Fixed
- **A dead VRChat record could take over from the live one.** A crashed or hung VRChat can
  leave its network announcement answering next to the running VRChat's, and the app
  followed whichever announced itself last, so reading the avatar's parameters could go to a
  VRChat that no longer exists. Now it stays with the VRChat it uses for as long as that one
  answers, and moves to another only once the old one stops answering and the new one
  answers. The log says when it ignores a record and when it moves.
- Load compatible QFTPlus modules built against Core/SDK 6.0 by sharing the host's
  tracking types and validating their referenced APIs, without replacing the module.
  Previously the loader failed and the sandbox timed out and restarted once a minute.
  A module built against a later 6.x is checked the same way; one built against a
  newer major version is refused with a message saying which version it needs.
- Stop retrying modules that cannot load until modules are explicitly reinitialized.
  Report load failures and connection timeouts with distinct exit codes, and allow
  early startup failures to exit without crashing the shutdown handler. Output says
  why the module could not load, and a module file that went missing counts as a
  load failure too.

The two module-loading fixes were contributed by @SUPTECGourry in
[#2](https://github.com/Blise518B/VRCFaceTracking-518/pull/2). Thank you!

## [1.2.0] - 2026-11-08

First public release.

### Added
- **Updates itself.** The app checks GitHub once per start for a newer release and shows a
  banner above every page when there is one. **Update now** downloads the portable zip,
  checks its size and the SHA-256 GitHub lists for it, unpacks it, closes the app, copies
  the new version over the old one and starts it again - a few seconds without tracking,
  and only when you click. A hidden helper does the copy: it waits for the app and
  anything else running from its folder to close, backs up every file it replaces and puts
  them back if the copy fails, and logs to `%APPDATA%\VRCFaceTracking\update.log`. The next
  start says whether the update installed. **Skip this version** keeps a release quiet.
  Settings → Updates has the same button, **Check now**, and the switch for the startup
  check. Only packaged builds (with `518-release.json`) replace themselves; a build from
  source, or a copy in a folder it can't write to, opens the download page instead.
- **GitHub builds the releases.** Every push is built and packaged by GitHub Actions; a
  pushed `518-vX.Y.Z` tag publishes the release. The files are now called
  `VRCFaceTracking-518-Windows.exe` and `VRCFaceTracking-518-Windows.zip`, without a
  version, so links to the newest release never go stale.
- **VRChat native face tracking (open beta).** Avatars uploaded with "Use All Tracking
  Keys" get the whole face from one `/tracking/face/v1` message per tick - all 102 Unified
  Expressions keys, eyes and pupils included - and VRChat syncs it itself, so no synced
  parameters are spent on it. Such an avatar gets no v2 parameters or `/tracking/eye`
  messages; the Home page and the lite monitor say when an avatar uses it. The avatar name
  now comes from VRChat's new `/avatar/name`, and the fallback lookup in the OSC config
  JSON no longer resets every parameter a second time on each avatar load.
- **Lost parameter values repair themselves.** VRCFT only sends a value when it changes,
  so a message VRChat drops left that parameter wrong until it happened to change again -
  an eyelid stuck half-closed after a blink, or an expression's sign bit wrong for
  seconds. A value that has settled is now sent once more 100 ms later, and unchanged
  values are refreshed about once a second (spread across ticks, ~135 messages/s for a
  fully still face). VRChat ignores values it already has, so nothing extra is synced
  over the network. `/vrcft/settings/resendUnchanged` (bool) switches it at runtime.
  Measured A/B after the leak fix below, one minute each: without it two values stayed
  wrong for 275 and 355 ms; with it nothing stayed wrong for 100 ms or more.
- **PerfWatch says how much of a hitch was garbage collection.** The once-a-minute line
  now gives the GC share of the longest gap and of the slowest parameters phase, counts
  ticks of 30 ms or more and how many of them were GC, and lists the minute's collections
  by generation with their total pause and the heap size. The stall warning's "GC paused"
  figure now covers that tick only. It used to add up every pause since the last stall or
  summary, so a 152 ms stall could report 214 ms of GC.

### Changed
- **Bug reports go to this fork.** Settings → About's bug report, privacy policy and clone
  links pointed at upstream VRCFaceTracking, whose developers didn't write this build's
  code. They point at this repository now, and PRIVACY.md describes this build: no
  telemetry, and which few requests it makes.

### Fixed
- **Steam Link is recognised as Steam Link, not as "SteamVR is running".** The Steam Link
  source only checked for `vrserver`, which runs on Virtual Desktop days too. With a Steam
  Link module installed, taking the headset off on Virtual Desktop paused its face data,
  the Steam Link module looked like the better match, and the hot-swap replaced Virtual
  Desktop with a module that had nothing to receive. It swapped back once the headset was
  on again, with 20-40 s without tracking each way. Steam Link now counts only while
  SteamVR's headset was created by Steam Link's own driver, `vrlink`, read from the
  headset's parent driver. Everything the headset reports about itself says "oculus" over
  Steam Link too, registered device type included, so none of that can tell it apart from
  Virtual Desktop. Switching between the two still swaps modules by itself, about
  20-30 s after the new headset appears. The lite build has no SteamVR connection, so there
  the Steam Link module needs Always. The "Active headset changed" log line now names the
  driver.
- **The Quest Pro compatibility profile took Steam Link for other hardware.** The Steam
  Link module calls itself "SteamLink", which wasn't on the Quest Pro list, so the profile
  coupled squint into eye openness a second time and closed the lids too far. Steam Link
  counts as Quest Pro now, like Virtual Desktop.
- **Tracking hitched every minute, and after about 20 minutes froze for a quarter of a
  second about once a minute.** Every one of these hitches was the garbage collector
  pausing the whole app, and four things kept it busy:
  - The send loop boxed every parameter value it compared or wrote, about 5 KB per tick,
    so collections often started on the tracking thread itself. That was the ~45 ms
    "parameters" spike PerfWatch showed every other minute.
  - Every OSC message VRChat echoes back (thousands a second, twice with the 518 router)
    became an object with a finalizer, which survives its first collection. At 3,000
    messages/s, over 100,000 of them were waiting for the finalizer at once, and 8 of 9
    collections in five minutes reached gen1 or gen2.
  - The 10 s tracking-source sweep left about 450 undisposed `Process` objects to the
    finalizer each time.
  - Pages leaked. Each visit to Settings or VRChat Output kept that whole page alive for
    the rest of the session, each visit to Home left a view model with a ticking timer
    behind, and the Mutations page most likely leaked too. The more live UI there is, the
    longer every full collection takes: the 16-hour session of 2026-10-21 started with
    ~45 ms pauses and spent the rest of the day with 150-550 ms stalls (about 270 ms on
    average) roughly once a minute.
  The send loop now allocates nothing, received messages are freed as soon as they are
  handled, the sweep disposes what it enumerates, and pages attach to long-lived services
  only while they are shown. Measured offline on the real send path with this avatar's
  parameters, VRChat's echo at 3,000 messages/s and the sweep running, five minutes each:
  the send loop went from 5.2 KB per tick to nothing, and no collection started inside the
  parameters phase any more (3 before; slowest phase 28 ms -> 0.35 ms). Total GC pause
  fell from 202 to 139 ms with the send loop fixed and to 22 ms with the received messages
  freed as well. Collections reaching gen1 or gen2 went from 8 to 2, the longest gap from
  39 to 14 ms, and gaps over 20 ms from 8 to none. That test heap is small; in the app,
  with its UI on the heap, the same collections cost 45 ms and more each.
- **"Ignored an abandoned socket task from connection teardown" six times a minute.** The
  BrokenEye check in the tracking-source sweep gave up on its connect to 127.0.0.1:5555
  after 250 ms and closed the socket with the connect still pending. Windows takes about
  two seconds to refuse a loopback connect, so whenever BrokenEye was not running this
  happened on every sweep: harmless, but 2,685 log lines in a 7.5-hour session. The check
  now cancels its connect and waits for it (29 to 0 in five minutes).
- **Binary-encoded parameters multiplied with every avatar load, until the face
  stuttered and stuck.** Each load created a new set of bit parameters and dropped the
  old set without unsubscribing it, so every set ever made kept computing and sending
  each tick. Two resets run per avatar load: after a day of 54 loads, every bit of an
  OSCm/Binary avatar went out 108 times per tick, 16,000 messages a second. The send
  loop slowed from 97 to 57 ticks/s with gaps up to 90 ms, and VRChat failed to confirm
  about a quarter of the messages that were not duplicated - one sign bit stayed wrong
  for 8 s. Bits are now reused across loads and the ones a new avatar lacks are switched
  off; resets are serialized, since native OSC and the 518 router both trigger them.
  Measured live afterwards: 1,454 messages/s, and VRChat confirms 99.8% of changes.
  `tools/osc-capture` records and checks this without touching VRChat's port.
- **Starting iFacialMocap mid-session restarted tracking three times.** Bringing the
  phone up while VRCFT was already running (desktop mode) got its module started within
  ten seconds, then torn down and started twice more, with two tracking blackouts in
  between, before it settled about a minute later. Two causes: the hot-swap check
  compared the new module set against the last set it had *applied* rather than what was
  actually *running*, so a module the hot-plug check had just started counted as a change
  worth a full re-initialize; and that re-initialize read a stale probe cache that still
  said "port in use" from our own just-killed listener, so the phone looked absent until
  the next hot-plug tick. The hot-swap check now adopts the set when the matching modules
  already run, and every re-initialize looks at the hardware fresh after tearing down.
- **Tracking froze for up to 1.4 s at a time after a few hours.** The "[PerfWatch] Send
  loop stalled" warnings were garbage-collection pauses. The Output page rendered every
  log line it had ever received, each carrying six trigger behaviours, and the log never
  shrank: after seven hours that was 5,163 rendered lines and about 220,000 objects that
  every collection had to visit, so each one paused tracking for 90 ms to 1.4 s. The page
  now shows the newest 2,000 lines in a virtualized list with no behaviours, the full
  buffer stops at 10,000 lines (`latest.log` still keeps everything), and the page lets go
  of the log when you navigate away. Copy and Save no longer rebuild the text once per line.
- **A module that got no tracking slot "crashed" once a minute, all session.** With
  Virtual Desktop providing eyes and face, Project Babble was started, offered nothing,
  and left running without an update pump. Its process heard nothing for 60 s, assumed
  the app was gone and killed itself; the supervisor wrote a crash report and restarted
  it into the same situation - 586 times in one day. Such a module now goes on standby:
  its process is shut down, the Modules page says which module holds the slots, and it
  starts again by itself once a slot it can fill frees up.
- **A module coming up with eyes only marked the face slot free while another module
  owned it.** The next module to start would have been offered a slot that was taken.
  Slots are now only claimed at init, and only released when their owner goes away.
- **Crash (access violation) with the VRChat Output page open.** A send-on-load parameter
  can be queued before its first value is written, and its native value memory was never
  initialized, so reading it followed a garbage string pointer. New messages now start
  with a valid empty value, and the Output tap reads numbers without touching the string.
- **Log flooded with "mDNS send ... failed (AddressNotAvailable)".** The mDNS responder
  kept one sender per address found at startup and used it forever. When an adapter lost
  its address, every query failed on it, about eight times a second - 81% of one
  session's log. A sender whose address is gone is now retired, and the senders follow
  network changes in both directions.

## [1.1.0] - 2026-08-01
Based on upstream VRCFaceTracking 5.4.5.

### Added
- **Neutral Override — panic switches for testing.** Two toggles on the Tracking Debug
  page (and on Tracking Mutations): hold the eyes and/or the face at a calm neutral pose
  while modules keep running underneath. Only the outgoing buffer is overridden, so the
  raw column on the debug page still shows live hardware and switching back is instant.
  Always active and state is persisted, so it can never silently do nothing.
- **Idle animation for held eyes.** Rather than a frozen stare, held eyes glance around
  and blink like an idle avatar: centre-biased fixations of 0.5–3 s, 100–180 ms
  smoothstepped saccades, a whisper of drift, and blinks every few seconds (occasionally
  a double). A checkbox switches back to the static pose.
- **Companion apps are discovered instead of hardcoded.** A running instance's own path
  is used when available, otherwise a bounded search of the usual folders; whatever is
  found is remembered. Unconfigured rows now show a **Set path…** button that opens the
  file picker directly.
- **Restart tracking** button on the Sources page — the manual override that tears
  everything down and re-runs the start decisions immediately.

### Fixed
- **Headset swaps could end with no tracking at all.** Five causes fixed together:
  the merged Dream Air eye module wasn't mapped to the BrokenEye source (it ships
  under the stock ETVR name); a stale probe cache restarted a dead iFacialMocap
  module forever; the module process's 60 s connection timeout shot modules that
  legitimately take longer to initialize; a busy stream port counted as source
  evidence no matter who owned it; and SteamVR's shutdown/restart cycle was ignored,
  so the app got force-killed on SteamVR exit and kept a dead OpenVR handle after
  SteamVR restarts. A **Restart tracking** button on the Sources page is the manual
  override for anything automatic switching ever gets wrong.
- **Companion-app discovery could pick the wrong program** (it matched
  "EyeTrackVR Firmware Flashing Tool"), and a startup race could leave a module unstarted
  until the supervisor's next sweep.
- **Abandoned socket receives during headset swaps** were written up as crash reports;
  they are now logged as the routine teardown they are.
- Dev builds run from a `bin` folder no longer claim the SteamVR auto-launch
  registration, which is how SteamVR kept resurrecting stale builds.

## [1.0.0] - 2026-07-31
Based on upstream VRCFaceTracking 5.4.5.

First numbered release. Everything below already existed in unnumbered builds shared
privately; it is listed here so the starting point is on the record.

### Added
- **Dream Air support** via a merged eye module: Tobii gaze over BrokenEye, with eye
  expressions from either EyeTrackVR or the Baballonia (Project Babble) alpha, switchable
  at runtime. Hybrid eyelid mode uses the camera for graded openness and the headset's
  own tracker as the blink gate.
- **Tracking Compatibility** — translate the tracking dialect between ecosystems, so an
  avatar authored for Quest Pro or Vive behaves correctly on other hardware.
- **Curve Editor** — draw the response curve for ~100 channels including eye gaze,
  per-eye openness and head pose, with per-source profiles that follow the live hardware.
- **Range Calibration** — per-expression floor/ceiling and sensitivity.
- **Sources page** — starts only the modules whose hardware is actually streaming, each
  decision shown with a readable reason.
- **Launch Apps page** — start BrokenEye / EyeTrackVR / Babble from inside the app, or
  automatically, gated on which headset SteamVR reports.
- **Tracking Debug page** — live values for all 88 unified shapes plus eye signals,
  before and after mutations, with source attribution and update ages.
- **VRChat Output page** — what is actually on the wire, read from the real send path.
- **Crash auto-restart** for both modules and the app, with local crash reports written
  to `Documents\VRCFaceTracking\crashes\`.
- **Lite Console** mode and a Neon518 theme.
- **PipelineWatch** — always-on performance instrumentation: per-stage timings, loop
  cadence, and a stall watchdog that logs where the time went.

### Fixed
- **Tracking froze for ~0.5 s every few seconds.** Curve-profile auto-switching ran a
  blocking tracking-source scan (~430 ms measured) on the 100 Hz tracking thread every
  time its 5 s cache expired.
- **A single malformed IPC packet could stop all tracking silently.** The module packet
  handler indexed its module list with a `-1` "not found" sentinel; the resulting
  exception faulted the UDP receive loop permanently, with nothing in the log.
- **Crashes during headset swaps.** Module teardown iterated a collection the IPC thread
  could modify, on a thread with no exception handler — which kills the process.
- **Update loop ran at 64 Hz instead of 100 Hz.** Windows 11 ignores `timeBeginPeriod`
  for minimized or occluded windows, i.e. for the entire VR session.
- Latency and leaks: 100 ms of avoidable delay on every inbound OSC message, a 100 Hz UI
  handler leaked on each visit to Settings, and per-frame allocations throughout the
  send path.

### Changed
- **No crash telemetry.** Upstream's Sentry DSN was still compiled in, which meant this
  fork's crashes were being filed into the upstream maintainer's error tracker and users'
  crash data went to a third party. Removed; crash reports are local-only.
- Distributed files are now version-stamped
  (`VRCFaceTracking-518-Edition-v1.0.0.exe` / `.zip`).
- The app reports its fork version everywhere a version is shown, always alongside the
  upstream release it is based on, so a report from this build is never mistaken for one
  against stock VRCFaceTracking.

[1.1.0]: https://github.com/Blise518B/VRCFaceTracking-518/releases/tag/518-v1.1.0
[1.0.0]: https://github.com/Blise518B/VRCFaceTracking-518/releases/tag/518-v1.0.0
