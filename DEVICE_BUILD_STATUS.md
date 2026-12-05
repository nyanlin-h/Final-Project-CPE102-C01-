# Running on a real phone: status, findings and next steps

> **Who this is for:** teammates, and any AI assistant helping them. Read this before touching the AR / build setup.
> **Branch:** `feature/ar-anchor-plane-managers`
> **Last updated:** 5 Dec 2026
> **Map / navigation docs:** see `README.md`. This file only covers getting the app running on a phone.

---

## 1. Where we are

| Area | Status | Notes |
|---|---|---|
| Android development build (IL2CPP, ARM64) | ✅ Works | Builds in Unity 6000.0.85f1 and installs with `adb` |
| AR camera feed on the phone | ✅ Works | Needed the AR Background Renderer Feature (§4.2) |
| ARCore session and tracking | ✅ Works | Tested on an OPPO/OnePlus phone (model CPH2797) |
| Poster detection → map alignment | ✅ Works | `KMUTT_F10_A` shown on a monitor gives "Aligned: yes (floor 10, from image)" |
| Manual alignment and navigation through the debug panel | ✅ Runs | Not yet checked against the real corridors |
| On-site test in the building | ⏳ Not yet | Next milestone (§7) |
| Poster positions in the map | ⏳ Placeholders | `Poster_F10_A` and `Poster_F11_A` sit at map origin height 1.5 m / 5 m, not where the real posters will hang |
| Room-sign image tracking (`KMUTT_SignLibrary`) | ❌ Cannot work | ARCore rejects the sign photos (§3.1) |
| iOS | ⚠️ Settings only | Player settings and the ARKit loader are set up, but nobody on the team has a Mac, so it is untested |
| Real app UI | ⏳ Waiting | Will come from a designer (Figma). Until then the debug panel (§5) stands in for it |
| Backend / API | ⏳ Separate work | Handled by another teammate, not on this branch |

---

## 2. What changed on this branch

| Change | Where | Why |
|---|---|---|
| `ARPlaneManager` (horizontal) and `ARAnchorManager` on XR Origin | `Assets/Scenes/SampleScene.unity` | `MapAligner` pins the map with an `ARAnchor` (needs the anchor manager) and reads floor height from planes (falls back to 1.4 m without them) |
| `ARTrackedImageManager` now uses `KMUTT_PosterLibrary` instead of `KMUTT_SignLibrary` | `SampleScene.unity` (one line) | The sign library can never build (§3.1) |
| Six A4 calibration posters and their reference image library | `Assets/App/Posters/` | Pass ARCore's image check with scores of 90–100 (§3.2) |
| AR Background Renderer Feature | `Assets/Settings/Mobile_Renderer.asset` | Without it the phone shows the clear colour (yellow) plus the map meshes instead of the camera |
| XR loaders per platform: ARCore for Android, ARKit for iOS | `Assets/XR/XRGeneralSettingsPerBuildTarget.asset`, `ProjectSettings/EditorBuildSettings.asset` | AR does not start on the phone without them |
| Player settings | `ProjectSettings/ProjectSettings.asset` | App ID `com.kmutt.arnav` (Android and iOS); Android min SDK 24 (ARCore needs it); Android graphics API OpenGLES3 only; iOS camera permission text; `UNITY_XR_ARKIT_LOADER_ENABLED` define for iOS |
| `DeviceDebugPanel` | `Assets/DevTools/DeviceDebugPanel/` | Temporary on-phone UI for testing (§5). Compiled only into development builds and the Editor. Delete it once the real UI lands |

Nothing under `Assets/KMUTT_ARNav/` was edited (README §4: that folder belongs to the AR/map team).

---

## 3. Findings

### 3.1 Room signs cannot be used as ARCore images

- ARCore's `arcoreimg` tool rejects all 22 room-sign photos with "Failed to get enough keypoints". Directory photos score 0; `window_1052` scores 40.
- The cause is the sign design: large flat blue areas, few characters, and glossy black glass with reflections. Taking better photos will not fix this.
- **Trap:** when one image fails, the whole library gets no ARCore data, yet Unity still reports **"Build Finished, Result: Success"**. The only signs are red `Error building XRReferenceImageLibrary` lines in the build log, and a "no data" error on the phone.

### 3.2 Printed posters work

- Generated A4 collage posters (random shapes plus text, fixed seeds) score 90–100 in `arcoreimg eval-img` and build a valid database.
- Files: `Assets/App/Posters/KMUTT_F10_A/B/C.jpg` and `KMUTT_F11_A/B/C.jpg` (1240×1754 px, A4 at 150 dpi).
- `make_posters.py` in the same folder regenerates them byte-for-byte. Seeds: F10-A 1000, F10-B 1001, F10-C 2002, F11-A 1003, F11-B 1004, F11-C 1005.
- `KMUTT_PosterLibrary.asset` lists all six with a physical size of 0.21 × 0.297 m. **Print at 100% scale on A4**, otherwise the map will be placed at the wrong distance.
- `MapAligner` (in the scene) already expects the names `KMUTT_F10_A` → `Poster_F10_A` and `KMUTT_F11_A` → `Poster_F11_A`. B and C have no marker in the map yet.
- Posters need the department's permission before they go on the walls.

### 3.3 OCR fallback, if posters are not allowed

This was tested offline only. No OCR code is in the project.

- Reading the room number off the existing signs with OCR (tested with RapidOCR / PaddleOCR on simulated phone frames) got 21 of 22 signs right at up to 3 m and 40°. It made one mistake (1113 read as 1013), and only under 45° + blur + dim light combined.
- Matching rules that made it work: try an exact match first, then treat "1" and "7" as interchangeable (the sign font's 1 looks like 7, but rooms 1017 and 1117 really contain a 7), then break ties using the room name text.
- `sign_1002` has vertical text and would need a rotated pass.
- OCR only tells you *which* sign it is, not where. The 3D pose would have to come from a raycast onto a vertical AR plane, so `ARPlaneManager` would also need vertical detection.
- On a phone this would mean ML Kit text recognition (Android) or Unity Inference Engine with an OCR model, fed from `ARCameraManager.TryAcquireLatestCpuImage`.

### 3.4 Poster library only builds because of folder order

ARCore's build step (`ARCoreImageLibraryBuildProcessor`) processes every `XRReferenceImageLibrary` in the project in turn and **stops at the first one that throws**.

- `Assets/App/Posters/…` comes before `Assets/KMUTT_ARNav/KMUTT_SignLibrary.asset`, so the poster library gets its data before the sign library fails.
- When the posters were under `Assets/KMUTT_ARNav/Posters/` they came after the sign library, ended up empty (0.5 KB in the build report instead of 42.7 KB), and the phone showed a "no data" error.
- **The proper fix is for the map team to remove or fix `KMUTT_SignLibrary`.** Until then, any new image library must sit in a folder that sorts before `Assets/KMUTT_ARNav/`.
- To check a build, search the Editor log for `PosterLibrary.asset` in the build size report: about 40 KB means good, under 1 KB means empty.

---

## 4. Build and install

### 4.1 Build

1. Unity **6000.0.85f1** with **Android Build Support** (OpenJDK, Android SDK & NDK) installed through Unity Hub.
2. File → Build Profiles → **Android** → Switch Platform.
3. Tick **Development Build**. This is what turns on the debug panel.
4. Build to `Builds/Android/KMUTT_ARNav.apk`. `Builds/` is ignored by git.
5. In the log, check for `Error building XRReferenceImageLibrary`. Today only the sign library error is expected (§3.4).

The first IL2CPP build is heavy. On a 16 GB machine with other apps open, one build crashed the whole PC, so close browsers, Discord, Spotify and so on first. Later builds are fast (about 20–60 s).

### 4.2 Settings that are easy to lose

- **AR Background Renderer Feature** must be in `Mobile_Renderer`. Android and iOS both use the "Mobile" quality level, which uses `Mobile_RPAsset` and therefore `Mobile_Renderer`. Without it you get a yellow screen with floating map meshes.
- **XR Plug-in Management:** ARCore on the Android tab, ARKit on the iOS tab, "Initialize XR on Startup" on.
- **Unity re-saves some files during a build.** It rewrites `Mobile_RPAsset.asset`, `UniversalRenderPipelineGlobalSettings.asset` and `GraphicsSettings.asset` (shader prefiltering) and may fill `preloadedAssets` in `ProjectSettings.asset`. These are build noise; revert them with `git checkout -- <file>` instead of committing.

### 4.3 Install on the phone

1. On the phone, go to Settings → About phone and tap **Build number** 7 times. Then in Developer options, turn on **USB debugging**. On OPPO/OnePlus, also turn on **Install via USB**.
2. Plug in with a cable that carries data, set USB mode to **File transfer**, and accept "Allow USB debugging".
3. Install with the `adb` that comes with Unity:
   - Windows: `"C:\Program Files\Unity\Hub\Editor\6000.0.85f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe" install -r Builds\Android\KMUTT_ARNav.apk`
   - Linux: `~/Unity/Hub/Editor/6000.0.85f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb install -r Builds/Android/KMUTT_ARNav.apk`
4. If you get `INSTALL_FAILED_VERIFICATION_FAILURE`, the phone showed a confirmation popup that nobody tapped. Watch the phone and run the command again.
5. You can also send the APK to the phone and open it there. Allow "install unknown apps" and tap "Install anyway" if Play Protect warns.
6. The phone needs **Google Play Services for AR** (ARCore) from the Play Store.
7. Phone logs: `adb logcat -c` before opening the app, then `adb logcat -d | grep -i unity` afterwards.

---

## 5. Debug panel: testing without the real UI

`Assets/DevTools/DeviceDebugPanel/DeviceDebugPanel.cs` is drawn with IMGUI, so it needs no Canvas or prefab and adds nothing to the scene. It spawns itself in development builds whenever the scene has a `NavigationController`. Release builds never contain it.

- **Status tab:** AR session state, whether the map is aligned (and how: image or manual), navigation state and destination, distance left, the phone's position in map coordinates, and FPS.
- **Align tab:** for testing without posters.
  1. Stand on a spot you can identify (a room door, lift or stairs), face along the corridor, and tap that spot in the list.
  2. Use **rotate** (±5°, ±45°, around where you stand) and **shift** (±0.25 m, relative to where you look) until the arrows follow the real corridor.
  3. "Reset alignment" clears it.
- **Go tab:** pick a destination, or cancel navigation. After a nudge, the route is re-planned automatically.
- The current instruction text is shown at the bottom. "Hide" collapses the panel.

It only uses `NavigationController` and `MapAligner`'s public API (`AlignStandingOnNode`, `ResetAlignment`, `StartNavigation`, `Cancel`, the UnityEvents), as README §9 asks. The nudge buttons move the `BuildingMap` transform directly.

---

## 6. Known risks and open issues

1. **Map drift or the map not staying in place.** `MapAligner.ApplyPose` creates the anchor with `AddComponent<ARAnchor>()`. AR Foundation 6 warns about this and recommends `ARAnchorManager.TryAddAnchorAsync`. If the map slides around on site, check this first. That file belongs to the map team.
2. **Poster markers are placeholders.** Measure where each poster will actually hang, then move `Poster_F10_A` and `Poster_F11_A` and add markers for B and C. Marker axes: +Y points out of the wall towards the viewer, +Z points to the top of the poster.
3. **`KMUTT_SignLibrary` breaks the ARCore build step** (§3.4). It is not used by the scene any more.
4. **iOS has never been built.** That needs a Mac with Xcode.
5. **The repo's own posters** are placeholders designed to be easy for ARCore to track. They can be redesigned (for example with branding), but every new design should be checked with `arcoreimg eval-img` (score ≥ 75) before printing.

---

## 7. Next steps

- [ ] On-site test with manual alignment (debug panel): do the walls and arrows line up on both floors, and how much does the map drift over about 50 m?
- [ ] Get permission for the posters, choose where they hang, measure those spots, and update the markers in the map.
- [ ] On-site poster test: scan, then navigate, including a floor change.
- [ ] Map team: decide what to do with `KMUTT_SignLibrary` (remove it, or move it out of `Assets/`).
- [ ] Map team: consider `TryAddAnchorAsync` if anchors misbehave.
- [ ] When the Figma UI arrives, build it in `Assets/App/` against README §9, then delete `Assets/DevTools/DeviceDebugPanel/`.
- [ ] Optional: OCR fallback (§3.3) if posters are not allowed.
- [ ] iOS build once someone has access to a Mac.

---

## 8. Notes for AI assistants working in this repo

- `Assets/KMUTT_ARNav/` belongs to the map team. Do not edit, move or delete anything there without explicit permission, and that includes `KMUTT_SignLibrary`. App-side assets go in `Assets/App/`, dev-only tools in `Assets/DevTools/`.
- Use only `NavigationController` and `MapAligner`'s public API (README §9).
- A Unity build reporting "Success" does **not** mean the image libraries were built. Check the log (§3.4).
- Do not commit the build noise listed in §4.2, nor `Library/`, `Temp/`, `Logs/`, `UserSettings/` or `Builds/`. Teammates may have local-only changes in `Packages/manifest.json`, `Packages/packages-lock.json` and `ProjectSettings.asset` (for example `runInBackground` or Linux graphics APIs). Stage specific paths and hunks, never `git add .`.
- Don't edit `SampleScene.unity` while someone else is editing it.
