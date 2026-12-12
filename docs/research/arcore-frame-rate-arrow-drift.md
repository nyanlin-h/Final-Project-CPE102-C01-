# Why do the AR arrows drift on a phone with a steady frame rate and stay put on one with a fluctuating frame rate?

Research date: 2026-12-13. Packages read: AR Foundation 6.0.8 and Google ARCore XR Plugin 6.0.8 (`Library/PackageCache/com.unity.xr.arfoundation@bd63aa043328`, `.../com.unity.xr.arcore@537fb46129e3`), XR Core Utils 2.6.0 (`.../com.unity.xr.core-utils@a8b900321199`). Paths below are relative to the repo root; `ARF/` = the AR Foundation package folder, `ARC/` = the ARCore plugin folder, `CU/` = the Core Utils folder.

Labels used in this document: **[source]** means a document or source file states it. **[inference]** means I reasoned it from the code or the observations, and no source states it.

## Question

The same build runs on two phones:

- **User's phone (OPPO CPH2797, possibly also a Xiaomi 2510ERA8BG).** The frame rate is steady, at 60 fps and also at 30 fps. The arrows slide with the camera, and "Camera in map y" reads 0.1.
- **Friend's phone.** The frame rate fluctuates between 16 and 36 fps. The arrows stay put, and "Camera in map y" reads 1.3.

Both phones log four ALIGN events within about 1 s. On the user's phone, ARCore also took about 17 s to initialise visual-inertial odometry (VIO, the camera-plus-motion-sensor tracking).

The question is why a steady frame rate should break the arrows when a fluctuating one does not.

## TL;DR

- **No primary source links ARCore tracking quality, image pose quality or anchor behaviour to whether the frame rate is steady.** ARCore's docs mention frame rate only for camera configs (30 vs 60 fps) and the blocking/non-blocking update modes [5][6][7]. In this experiment, "steady vs fluctuating" also always means "user's phone vs friend's phone", so the two cannot be told apart. The phone itself, which shows a VIO start-up problem (observation 4), is the more likely cause. **[inference]**
- **The symptom that sets the phones apart is a vertical error of about 1.2 m, not drift.** With `yawOnly`, the map's height comes only from the poster's reported height (`MapAligner.cs` L210-217). If the map floor sits 1.2 m too high, the arrows (drawn 0.25 m above the map floor) float at about 1.45 m, roughly at camera height. Content at eye height that you expect on the floor has the wrong parallax and seems to "slide with the camera". **[inference]**
- **The coordinator's theory, "a steady relock cadence keeps cancelling pending anchors", does not hold up against the package source.** ARCore declares `supportsSynchronousAdd = true` and does not override `TryAddAnchorAsync`. The base class turns the synchronous `TryAddAnchor` into an Awaitable that is already complete [ARC/Runtime/ARCoreAnchorSubsystem.cs L54-58, L121; ARF/Runtime/ARSubsystems/AnchorSubsystem/XRAnchorSubsystem.cs L202-210]. A newer relock needs at least 8 more Unity frames of poster samples, so `poseVersion` cannot change before the anchor result arrives. **[inference from source]**
- **Anchor creation can still *fail*.** ARCore returns `AR_ERROR_NOT_TRACKING` from `ArSession_acquireNewAnchor` [3]. If that happens, the map stays unparented in raw world space and misses ARCore's world corrections. MapAligner reports this only through `Debug.LogWarning` (logcat), never in the on-screen AlignLog. This is a device-dependent failure, not a frame-rate-dependent one.
- **Cheapest decisive test:** force the *friend's* phone to a steady frame rate (`Application.targetFrameRate = 15`, vSync 0, Match Frame Rate off, all from AppUI), and make the *user's* phone fluctuate (random 0-40 ms `Thread.Sleep` in an app-side Update). If the result follows the phone and not the frame-rate pattern, frame-rate steadiness is ruled out as the cause.

## Findings

### a. ARCore Augmented Images: pose quality, physical size, tracking method

1. **The poster library specifies a physical size for every poster.** All six entries have `m_SpecifySize: 1` and `m_Size: {x: 0.21, y: 0.297}` (A4) [`Assets/App/Posters/KMUTT_PosterLibrary.asset` L28-80]. The ARCore plugin passes the *width* and derives the height from the aspect ratio [ARC/Documentation~/features/image-tracking.md L26-28]. The project docs require printing at 100% on A4 [`DEVICE_BUILD_STATUS.md` L89, L165]. **[source]**
2. **What ARCore says about pose and size estimates.**
   - "Once ARCore begins tracking an image, it provides estimates for image position and orientation each frame… ARCore continuously refines these estimates as it gathers more data" [1]. **[source]**
   - The overview page says that with a provided size, "ARCore uses the provided size and estimates the image's position and orientation" [1].
   - The C guide says that even with a provided size, "ARCore will still actively estimate the physical size of the image as it is viewed from multiple viewpoints" [2]. **[source]** The two pages are not fully consistent on this.
   - Implication: early pose estimates can differ from later, refined ones. **[inference]**
3. **Docs advice on when to use the pose.** "Do not use the image's pose and size estimates until the image's tracking state is full tracking" [1][9]. **[source]**
4. **Tracking methods (C guide).**
   - A detected image is `TRACKING` + `FULL_TRACKING`.
   - When it leaves view, it stays `TRACKING`, but the method changes to `LAST_KNOWN_POSE`.
   - For moving images, the pose is valid only when `TRACKING` and `FULL_TRACKING` hold together [2][4]. **[source]**
5. **How AR Foundation maps these states.**
   - AR Foundation documents `Limited` as "being tracked, but not as effectively", for example when the image is obscured. It says an image that is `Tracking` "likely changes to `Limited` when the image is not visible" [ARF/Documentation~/features/image-tracking.md L166-178]. **[source]**
   - The exact ARCore-to-Unity mapping (for example `LAST_KNOWN_POSE` → `Limited`) is done in the closed-source native plugin (`ARC/Runtime/ARCoreImageTrackingSubsystem.cs` L61 just calls into native code). No source confirms the mapping. **[not verified]**
   - MapAligner accepts only `TrackingState.Tracking` (`MapAligner.cs` L138). That is correct if the mapping is as AR Foundation describes.
6. **Are updated images reported on Unity frames without a new camera frame?**
   - `ARTrackableManager.Update` calls `subsystem.GetChanges` every Unity frame and raises `trackablesChanged` whenever anything was added or updated [ARF/Runtime/ARFoundation/ARTrackableManager.cs L180-246]. **[source]**
   - ARCore's `ArFrame_getUpdatedTrackables` returns the trackables "changed by the `ArSession_update` call that produced this Frame" [4]. In `LATEST_CAMERA_IMAGE` mode, "If no new camera image is available, then `ArSession_update` will return the most recent `ArFrame` object" [5]. **[source]**
   - Whether the native Unity plugin re-reports the same updated image on a repeated frame is **not documented** (closed native code). The comment in `AppUI.cs` L47-49 assumes it does.
7. **Moving-image cap.** The scene sets `m_MaxNumberOfMovingImages: 0` (`Assets/Scenes/SampleScene.unity` L24750). The ARCore provider reports `currentMaxNumberOfMovingImages = Max(requested, trackedCount)` [ARC/Runtime/ARCoreImageTrackingSubsystem.cs L102]. The setting therefore does not limit ARCore. **[source; minor]**

### b. Session update mode and Match Frame Rate

1. **AR Foundation 6.0.8 `ARSession.matchFrameRateRequested`.** Per its doc comment, when true "the session will block execution until a new AR frame is available". It also sets `Application.targetFrameRate` to the session's rate and sets `QualitySettings.vSyncCount = 0`. When false, "the AR session is updated independently of the Unity frame" [ARF/Runtime/ARFoundation/ARSession.cs L39-71]. **[source]**
   - The frame rate it applies is `subsystem.frameRate` (L399-404). On ARCore that is the current camera configuration's frame rate, or 30 if none is available [ARC/Runtime/ARCoreSessionSubsystem.cs L334-345]. **[source]**
2. **ARCore update modes.**
   - `AR_UPDATE_MODE_BLOCKING` waits for a new camera image or a 66 ms timeout. `AR_UPDATE_MODE_LATEST_CAMERA_IMAGE` returns immediately, with the previous frame if nothing is new [5].
   - `ArConfig_create` defaults to "blocking update" [5]. The Unity plugin's `ArConfig` comment says the same [ARC/Runtime/ArConfig.cs L27]. **[source]**
   - Which mode the native plugin selects when Match Frame Rate is off is **not visible** in C# source. By its description, Match Frame Rate off behaves like `LATEST_CAMERA_IMAGE`. **[inference]**
3. **The scene's setting.** The scene has `m_MatchFrameRate: 1` and `m_TrackingMode: 2` (PositionAndRotation) [`SampleScene.unity` L37136-37137]. The 60 fps experiment (observation 1) overrode this from AppUI. The current working copy removes that override (`AppUI.cs` L47-49). **[source]**

### c. Camera configs and target FPS

1. **ARCore's documented default.** "On devices that support 60 fps, ARCore will prioritize camera configs that support that frame rate" [6]. The plugin exposes `Fps30`/`Fps60` and notes "Actual camera capture frame rates can be lower than the target frame rate under low light conditions" [ARC/Runtime/ArCameraConfigTargetFps.cs L8-11]. **[source]**
2. **The user's phone used a 30 fps camera config.** With Match Frame Rate on, it locked at about 30 fps (observation 3). AR Foundation sets `targetFrameRate = subsystem.frameRate`, which is the camera config's rate. **[inference]** In observation 1 (60 fps render), Unity therefore drew about two frames per camera image.

### d. Anchors

1. **How the anchor request is converted.** `ARAnchorManager.TryAddAnchorAsync(pose)` takes "The pose, in Unity world space". It converts that pose with `origin.TrackablesParent.InverseTransformPose`, awaits the subsystem, then calls `CreateTrackableImmediate` (a *pending* trackable) [ARF/Runtime/ARFoundation/ARAnchorManager.cs L96-112; ARTrackableManager.cs L296-301]. **[source]**
2. **ARCore adds anchors synchronously.**
   - The ARCore anchor provider overrides only the synchronous `TryAddAnchor` and declares `supportsSynchronousAdd = true` [ARC/Runtime/ARCoreAnchorSubsystem.cs L54-58, L121].
   - The base `Provider.TryAddAnchorAsync` calls `TryAddAnchor` and returns an Awaitable that is already complete (`AwaitableUtils.FromResult`) [ARF/Runtime/ARSubsystems/AnchorSubsystem/XRAnchorSubsystem.cs L202-210; ARF/Runtime/ARSubsystems/Util/AwaitableUtils.cs L11-18]. **[source]**
   - Unity's manual does not say whether awaiting an already-completed Awaitable continues in the same frame [10]. **[source: undocumented]** Either way, the delay is at most one frame. **[inference]**
3. **Anchor creation can fail.** `ArSession_acquireNewAnchor` can return `AR_ERROR_NOT_TRACKING`, `AR_ERROR_SESSION_PAUSED` or `AR_ERROR_RESOURCE_EXHAUSTED` [3]. **[source]** On failure, MapAligner logs a warning and leaves the map unparented (`MapAligner.cs` L298-301).
4. **Anchor poses and cost.**
   - An anchor's pose "may change each time `ArSession_update` is called" and should be used only while `TRACKING` [8]. **[source]**
   - ARCore's anchor guide: "As the anchor pose adapts to world space updates in each frame, the anchor updates the objects' poses accordingly", and "Detach any anchors that you no longer need" [7]. **[source]**
   - MapAligner removes the old anchor on every relock (L269-270), so anchors do not pile up. No source puts a cost on create/remove churn at about 1 Hz. **[source: none found]**
5. **What happens to the map while it is unparented.** Between `SetParent(null)` (L269) and the anchor attach (L312), the map lives in raw Unity world space. It does not follow the XR Origin's `TrackablesParent`, which is re-posed every `OnBeforeRender` to the camera's parent [CU/Runtime/XROrigin.cs L586-613]. It does not follow anchor corrections either. With the synchronous ARCore add, that gap is at most about one frame, *unless the add fails*. **[inference from source]**

### e. Is there a documented reason a steady frame rate changes tracking?

**No.** I found no ARCore or Unity primary source saying that frame-time regularity affects VIO, image pose, or anchors. The ARCore pages that mention frame rate cover camera configs [6], update modes [5], and a dropped-frame check by timestamp [4].

Code paths in this project that depend on frames rather than seconds **[inference from source]**:

| Code | Depends on | Effect of a steady vs fluctuating frame rate |
|---|---|---|
| `samplesToLock = 20`, `samplesToRelock = 8` (`MapAligner.cs` L49, L55, L169-174) | Count of `trackablesChanged` calls (one per Unity frame that has an update) | Lock time: 20 frames ≈ 0.33 s at 60 fps, 0.67 s at steady 30, about 0.55-1.25 s at 16-36 fps. Steady 30 and fluctuating ~25 give similar lock times, but only one of them breaks. This path cannot separate observations 2 and 3. |
| Relock → `ApplyPose` → anchor (L191, L264-313) | Every 8 frames while the poster is visible and the change is ≥ 5 cm or ≥ 1° | The anchor add is synchronous (§d.2), so the `poseVersion` discard (L304-309) would need another full 8-sample batch inside one await. That is impossible whether the cadence is steady or not. |
| `mismatchFramesToOverride = 45` (L47, L157-160) | Frame count | 0.75 s at 60 fps vs about 1.8 s at 25 fps before an out-of-gate poster is trusted. Faster override on fast phones, but it only applies once the phone is already aligned. Does not explain the 1.2 m error at first lock. |
| `offRouteTimer += Time.deltaTime` (`NavigationController.cs` L334-339) | Seconds | Frame-rate independent. |
| `ARPathVisualizer.Tick` (L93-120) | `Time.time` / `Time.deltaTime` | Frame-rate independent. Arrows are placed in map-local space under the map, so they move only when the map moves. |

So none of the frame-dependent paths can produce a vertical error that is stable over time.

**Where the map's height comes from.** With `yawOnly`, `mapRot` is pure yaw, so `mapPos.y = imgPos.y − mLocalPos.y` (`MapAligner.cs` L210-217). The map's height therefore depends only on the poster's reported world Y. "Camera in map y" = `map.WorldToMap(cam)` (`DeviceDebugPanel.cs` L153-156). A reading of 0.1 instead of 1.3 means one of two things:

- ARCore reported the poster about 1.2 m higher *relative to the camera* than it is, or
- after the lock, the camera and the unanchored map moved apart vertically by about 1.2 m.

Posters hang with their centre 1.5 m above the floor (`DEVICE_BUILD_STATUS.md` L190), close to camera height. A distance (scale) error along a near-horizontal ray cannot create 1.2 m of vertical error. **[inference]**

**A coincidence worth checking.**
- The scene's XR Origin has `m_RequestedTrackingOriginMode: 0` (NotSpecified) and `m_CameraYOffset: 1.1176` (`SampleScene.unity` L24716-24717). The Camera Offset transform is serialised at y = 0 (L34238).
- `XROrigin.MoveOffsetHeight` moves the Camera Offset to 1.1176 when the input subsystem reports Device or Unbounded mode, to 0 for Floor mode, and leaves it unchanged for other modes [CU/Runtime/XROrigin.cs L223-241, L315-318].
- `TrackablesParent` follows the Camera Offset only in `OnBeforeRender` (L607-613).
- An *anchored* map follows the Camera Offset. An *unanchored* map does not.
- 1.1176 m matches the observed ~1.2 m error at the debug panel's 0.1 m precision.
- What ARCore's input subsystem reports as its tracking origin mode is not documented in the package. **[source: not found]**

### Second question: the manual origin picker (`AlignStandingOnNode`)

The committed version (`git show ee40a09:Assets/App/UI/Scripts/ArScreens.cs` L111-133) lists `App.TransitionNodes()` and calls `Nav.aligner.AlignStandingOnNode(node)`. Its on-screen instruction was "Stand on the spot, face along the corridor, then tap it" (`Localize.uxml` L54-60 at ee40a09).

**What the code guarantees** (`MapAligner.cs` L223-244, L246-260). Immediately after the tap:

- The chosen node's map position is placed at the camera's horizontal (x, z) position, at the height returned by `FloorHeightBelowCamera()`. That height is the highest horizontal-up ARPlane between 0.6 and 2.2 m below the camera; if there is none, it is the camera's height minus `fallbackEyeHeight` = 1.4 m.
- The node's forward direction (+Z in map space) is turned to match the camera's forward direction, flattened to the horizontal.
- The map, the ARAnchor (created at exactly this pose, L282) and the floor label (`node.floorLevel` → `Aligned` → `NavigationController.CurrentFloor`) all agree with each other.

In this sense the anchor *does* match the computed pose; the anchor is not where the mismatch comes from.

**What it does not guarantee.**

1. **That the user faces the node's +Z.** All nodes have yaw 0 in map space, so the heading is correct only if the phone points along map +Z. The debug panel says map +Z is "*across* the main corridor" (`DeviceDebugPanel.cs` L164), but the app's picker told users to "face *along* the corridor". In the main corridor that yields a heading error of about 90°. The label ("Floor 10, Stairs X") would be correct while the map is rotated about the user. This supports the user's "text matches, map doesn't" hypothesis, with heading rather than anchor as the cause. **[inference from source]**
2. **That the camera is over the node.** The camera position is the phone, typically held 0.3-0.5 m in front of the body. The user's idea of "on the spot" adds more error.
3. **That the floor height is correct.** A table or bench plane 0.6-2.2 m below the camera wins, and the 1.4 m fallback ignores the user's real eye height.
4. **That the pose lasts.** A later poster sighting relocks over the manual pose once it passes the 4 m gate. If it fails the gate, it is ignored for 45 *frames* and then overrides (L152-163). `lastLockName` is cleared (L242), so the same-spot filter does not protect the manual pose.

## Hypotheses (ranked)

### H1. Device confound: VIO/tracking problems on the user's phone, not frame-rate steadiness

- **Mechanism.**
  - ARCore on the OPPO (and maybe the Xiaomi) starts VIO slowly (17 s) and logs repeated `feature_track_ml_depth_provider … NOT_FOUND`. I found no primary source explaining that log line.
  - The poster pose, or the world frame it is expressed in, is wrong by about 1.2 m vertically when MapAligner locks. Later VIO corrections may move the world without moving the map (see H3).
  - Steady frame rates were only ever tested on the user's phone(s); the friend's phone is the only one that fluctuates.
- **Explains:** observations 1, 3, 4 and the difference in observation 2, all with one variable (the device).
- **Fails to explain:** why the error is about 1.2 m specifically.
- **Cheapest falsifier.** From AppUI, on the friend's phone set `ARSession.matchFrameRateRequested = false`, `QualitySettings.vSyncCount = 0`, `Application.targetFrameRate = 15`, which gives a steady 15 fps.
  - If the arrows stay correct, steadiness is not causal.
  - Mirror test on the user's phone: an app-side `Update` that does `Thread.Sleep(Random.Range(0, 40))`. If it still breaks while fluctuating, steadiness is not causal.

### H2. The "slide" is the 1.2 m height error seen as wrong parallax, not drift

- **Mechanism.** The map floor is 1.2 m too high, so arrows at map floor + 0.25 m (`ARPathVisualizer.cs` L23, L105) sit about 1.45 m above the real floor, at camera height. Floor content at the wrong height moves across the image at the wrong rate relative to the real floor, so it looks as if it follows the camera. **[inference]**
- **Explains:** observation 1 ("slide" and "y 0.1" together) and observation 2 (y 1.3, so arrows on the floor).
- **Fails to explain:** why the height is wrong; that is H1, H3 or H5.
- **Cheapest falsifier.** On the user's phone, set the public `visualizer.arrowHeight` from AppUI to `0.25f - 1.2f` and look. If the arrows then sit on the floor and stop sliding, the slide is just the height error.

### H3. The anchor add fails (`AR_ERROR_NOT_TRACKING`), so the map stays unanchored and misses ARCore's world corrections

- **Mechanism.**
  - `TryAddAnchorAsync` fails while ARCore's camera tracking is not `TRACKING` [3]. The map keeps its raw world pose (`MapAligner.cs` L298-301).
  - Later VIO corrections, frequent on a phone that struggled to initialise, move the camera relative to the real world but not the map. An unanchored map also ignores any Camera Offset or `TrackablesParent` change (§d.5).
- **Explains:** the device dependence (observations 1, 3, 4) and the drift over time.
- **Fails to explain:** a 1.2 m error present right after the four ALIGNs, unless a correction happened within that second.
- **Cheapest falsifier.**
  - Run `adb logcat -s Unity | grep MapAligner` and look for `TryAddAnchorAsync failed` or `No running ARAnchorManager`.
  - Or show `map.transform.parent?.name` in the debug panel. It should read `BuildingMapAnchor (F10)` after alignment.
  - If the parent is the anchor on the user's phone, H3 is ruled out.

### H4. XR Origin Camera Offset (1.1176 m) changes while the map is unanchored

- **Mechanism.** If the tracking-origin mode reported on the user's phone changes after alignment (Device ↔ Floor), the Camera Offset moves by 1.1176 m [CU/Runtime/XROrigin.cs L223-241]. The camera and `TrackablesParent` move with it, but an unanchored map does not. **[inference]**
- **Explains:** the size of the error (1.12 vs 1.2 ± 0.1).
- **Fails to explain:** the direction requires the offset to *drop* after lock, which needs Floor mode (unusual for a phone). It also only matters when H3 holds (map unanchored).
- **Cheapest falsifier.** Show `xrOrigin.CurrentTrackingOriginMode` and `xrOrigin.CameraFloorOffsetObject.transform.localPosition.y` on the debug panel. If they stay constant, H4 is ruled out. As a fix, setting `RequestedTrackingOriginMode = Floor` (or `CameraYOffset = 0`) from the app side would remove the risk.

### H5. The steady relock cadence cancels pending anchors, or duplicate per-frame samples (coordinator's and AppUI's theories)

- **Mechanism.** Relocks every 8 Unity frames either cancel pending anchors through `poseVersion`, or count the same camera frame twice at 60 fps.
- **Explains:** nothing that H1-H3 do not.
- **Fails to explain:**
  - The anchor add is synchronous on ARCore (§d.2), so cancellation needs another full 8-sample batch within the same await, which cannot happen.
  - Observation 3 (Match Frame Rate on: one Unity frame per camera frame, no duplicates) still breaks.
  - Neither path produces a vertical offset.
- **Cheapest falsifier.** The same `map.transform.parent` readout as H3, sampled 2 s after the last ALIGN. A non-null parent rules out cancellation.

**Also check first (free):** each ALIGN log line includes the poster name (`MapAligner.cs` L280). Confirm both phones locked on the *same* poster. A hand-measured marker height that is wrong for only one poster (`DEVICE_BUILD_STATUS.md` L164) would also produce a phone-independent-looking 1.2 m error.

Fixes that stay outside `Assets/KMUTT_ARNav/` and use only public fields from AppUI:

- `aligner.samplesToLock = 60` and `aligner.samplesToRelock = 30`. This locks later, on refined estimates [1][2].
- `aligner.minCorrection = 0.15f` to reduce relock churn.

Proposals for the map team:

- Gate samples on `ARSession.state == SessionTracking` and on time (seconds) rather than frames.
- Surface anchor-add failures in `AlignLog`.
- Optionally attach the anchor to the image (`ARAnchorManager.AttachAnchor`, ARF/Runtime/ARFoundation/ARAnchorManager.cs L114-138). ARCore recommends anchoring to static images for stability [9].

## What is NOT known

- How the closed-source native ARCore plugin maps `FULL_TRACKING` / `LAST_KNOWN_POSE` / `PAUSED` to Unity's `TrackingState`, and whether it re-reports an image as "updated" on a Unity frame with no new camera image.
- Which `ArUpdateMode` the native plugin uses when Match Frame Rate is off.
- What `feature_track_ml_depth_provider … NOT_FOUND` means. I found no Google documentation for this log line.
- What ARCore's `XRInputSubsystem` reports as its tracking-origin mode, and whether it can change during a session.
- Whether Unity runs the continuation of an already-completed `Awaitable` in the same frame [10]. Either way it is not enough to matter for H5.
- Which poster each phone locked on in observations 1 and 2.
- Whether the user's phone is affected or the Xiaomi too; the ledger says only "possibly".

## Sources

1. Google, "Augmented Images overview (ARCore)", https://developers.google.com/ar/develop/augmented-images
2. Google, "Augmented Images developer guide for Android NDK (C)", https://developers.google.com/ar/develop/c/augmented-images/guide
3. Google, ARCore C API reference, `ArSession` (`ArSession_update`, `ArSession_acquireNewAnchor`), https://developers.google.com/ar/reference/c/group/ar-session
4. Google, ARCore C API reference, `ArFrame` (`ArFrame_getUpdatedTrackables`, `ArFrame_getTimestamp`) and `ArAugmentedImage` (`getTrackingMethod`, enum values), https://developers.google.com/ar/reference/c/group/ar-frame and https://developers.google.com/ar/reference/c/group/ar-augmented-image
5. Google, ARCore C API reference, `ArConfig` (`ArUpdateMode`), https://developers.google.com/ar/reference/c/group/ar-config
6. Google, "Configuring the camera (C)", https://developers.google.com/ar/develop/c/camera-configs
7. Google, "Working with anchors", https://developers.google.com/ar/develop/anchors
8. Google, ARCore C API reference, `ArAnchor` (`ArAnchor_getPose`, `ArAnchor_getTrackingState`), https://developers.google.com/ar/reference/c/group/ar-anchor
9. Google, "Augmented Images for AR Foundation (Unity)", https://developers.google.com/ar/develop/unity-arf/augmented-images
10. Unity, "Awaitable continuations" (Unity 6000.0 manual), https://docs.unity.com/en-us/engine/6000.0/manual/scripting/programming-distribute-work-threads/async-await-support/async-awaitable-continuations

Package source and project files (line numbers as of this commit, ee40a09 plus the working-copy changes):

- `ARF/Runtime/ARFoundation/ARSession.cs` L39-71, L399-404
- `ARF/Runtime/ARFoundation/ARAnchorManager.cs` L96-112, L114-138, L147-162
- `ARF/Runtime/ARFoundation/ARTrackableManager.cs` L180-246, L296-301, L413-418
- `ARF/Runtime/ARSubsystems/AnchorSubsystem/XRAnchorSubsystem.cs` L202-210
- `ARF/Runtime/ARSubsystems/Util/AwaitableUtils.cs` L11-18
- `ARF/Documentation~/features/image-tracking.md` L166-178
- `ARC/Runtime/ARCoreAnchorSubsystem.cs` L54-58, L121
- `ARC/Runtime/ARCoreSessionSubsystem.cs` L326-345
- `ARC/Runtime/ArConfig.cs` L27
- `ARC/Runtime/ArCameraConfigTargetFps.cs` L8-38
- `ARC/Runtime/ARCoreImageTrackingSubsystem.cs` L61, L102
- `ARC/Documentation~/features/image-tracking.md` L26-28
- `CU/Runtime/XROrigin.cs` L223-241, L315-318, L542-545, L586-613
- `Assets/KMUTT_ARNav/Scripts/Runtime/AR/MapAligner.cs`, `ARPathVisualizer.cs`, `Navigation/NavigationController.cs`
- `Assets/DevTools/DeviceDebugPanel/DeviceDebugPanel.cs` L153-164
- `Assets/Scenes/SampleScene.unity` L24716-24717, L24750, L34238, L37136-37137
- `Assets/App/Posters/KMUTT_PosterLibrary.asset` L28-80
- `DEVICE_BUILD_STATUS.md` L89, L164-165, L190
