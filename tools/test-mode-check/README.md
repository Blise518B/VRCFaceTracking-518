# test-mode-check

Offline check of the Test mode page's simulated trackers (FORK-NOTES.md, "Test mode"). It
needs no headset, no module and no VRChat, and it sends nothing anywhere.

```
dotnet run --project tools/test-mode-check -c Release
```

It runs four parts and exits with 0 when every check passes:

1. **Each simulated tracker against its real module.** Fixed faces go through each tracker
   and the values are compared with what that module's own mapping gives:
   - **Quest Pro:** lid tightener times cheek raiser comes off openness, the pupil is a
     constant 5 mm, the nose wrinkle comes off upper lip up, and gaze is in radians.
   - **Vive Pro Eye:** the brows are eye wide and eye squeeze, eye squeeze only shows as the
     lids close, and gaze is a normalised vector.
   - **Vive Facial Tracker:** stretch comes from the right sad shape, dimple and cheek squint
     from the smile, and all four funnels from the upper overturn.
   - **Dream Air:** one brow value per eye, lids straight from SRanibro, and gaze as tan(angle).
   - **Babble:** one funnel and pucker value per mouth, no squint or pupil from the eyes, brows
     down sent as 0, and gaze is -1..1.

   It also checks the face itself: strength, both sticks, and the easing.
2. **Every face × tracker × stick extreme** (16 758 combinations). Every value is finite,
   shapes and lids stay in 0..1, and gaze stays in -1..1. Every tracker turns stick right/up
   into +x/+y. Each pupil is inside its own dilation range. Each tracker writes only its own
   slot.
3. **Test mode between real module frames.** Frames go through `VrcftPacketDecoder` and
   `UnifiedLibManager.ApplyTrackingFrame`, with `TestMode.Tick` running on
   `UnifiedTracking.Data`:
   - The host's own split: a face module's frame leaves the eye module's left outer brow
     alone (FORK-NOTES section 12, "The left outer brow").
   - A slot test mode owns ignores module frames, and the head still follows the module.
   - "Your tracker" hands one slot back to the module.
   - Stop puts back the values the slots held when test mode took them.
   - "No tracker" means eyes open and the face at rest.
   - Every simulated frame marks tracking fresh.
   - Auto blink closes the lids and opens them again.
4. **Calibration, dialect detection, `UpdateData`:**
   - Calibration learns nothing while test mode runs, and learns again after Stop.
   - Each simulated eye tracker's module name reads as its real dialect.
   - The tracking-active switches are on for a slot test mode owns, even with no module, and
     go off after Stop.
   - `UnifiedTracking.UpdateData` runs the hook, so the mutated output carries the test face.

Parts 3 and 4 change the process's static state (`TestMode`, `UnifiedTracking.Data`), which is
why this is a program of its own and not part of a test suite that shares a process.
