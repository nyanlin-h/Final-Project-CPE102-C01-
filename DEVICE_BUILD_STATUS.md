# Running on a real phone: status, findings and next steps

> **Who this is for:** teammates, and any AI assistant helping them. Read this before touching the AR / build setup.
> **Branch:** `main` (phone setup from PR #3; poster anchors from commit `9adb3e4`)
> **Last updated:** 12 Dec 2026
> **Map / navigation docs:** see `README.md`. This file only covers getting the app running on a phone.

---

## 1. Where we are

| Area | Status | Notes |
|---|---|---|
| Android development build (IL2CPP, ARM64) | ✅ Works | Builds in Unity 6000.0.85f1 and installs with `adb` |
| AR camera feed on the phone | ✅ Works | Needed the AR Background Renderer Feature (§4.2) |
| ARCore session and tracking | ✅ Works | Tested on an OPPO/OnePlus phone (model CPH2797) |
| Poster detection → map alignment | ✅ Works | All 6 posters (`KMUTT_F10_A/B/C`, `KMUTT_F11_A/B/C`) shown on a monitor align the map to the right floor and lobby/corridor (tested 6 Dec) |
| Map pinned with an ARAnchor | ✅ Works | `MapAligner` now uses `ARAnchorManager.TryAddAnchorAsync` (commit `9adb3e4`) |
| Manual alignment and navigation through the debug panel | ✅ Runs | Not yet checked against the real corridors |
| On-site test in the building | ⏳ Not yet | Next milestone (§7) |
| Routes end at the room door | ✅ In the code | 23 rooms have door points; the route goes to the nearest door and the arrived card says which side the room is on (map team `b48d59e` and `bd1e207`, §2.3). Door positions can be corrected on site with the debug panel's Door tab (§5). Not yet walked on site |
| Poster positions in the map | ✅ Measured | All 6 markers moved to the spots measured on site on 10 Dec (map team, commit `eafbab8`), `"confirmed": true` in the JSON. Centres are 1.56–1.63 m above the floor |
| Permission to hang posters | ✅ Done | All 6 posters are up, with the department's permission |
| Room-sign image tracking | ❌ Dropped | ARCore rejects the sign photos (§3.1). `KMUTT_SignLibrary` was deleted in `9adb3e4` |
| iOS | ⚠️ Settings only | Player settings and the ARKit loader are set up, but nobody on the team has a Mac, so it is untested |
| Real app UI | ✅ In the app | Figma design built with UI Toolkit in `Assets/App/UI/` (`4f5d317`, `7ed7172`). The debug panel (§5) is still in development builds |
| Backend / API | ⏳ Separate work | Handled by another teammate, not on this branch |

---

## 2. What changed

### 2.1 Phone setup (PR #3)

| Change | Where | Why |
|---|---|---|
| `ARPlaneManager` (horizontal) and `ARAnchorManager` on XR Origin | `Assets/Scenes/SampleScene.unity` | `MapAligner` pins the map with an `ARAnchor` (needs the anchor manager) and reads floor height from planes (falls back to 1.4 m without them) |
| `ARTrackedImageManager` now uses `KMUTT_PosterLibrary` instead of `KMUTT_SignLibrary` | `SampleScene.unity` (one line) | The sign library can never build (§3.1) |
| Six A4 calibration posters and their reference image library | `Assets/App/Posters/` | Pass ARCore's image check with scores of 90–100 (§3.2) |
| AR Background Renderer Feature | `Assets/Settings/Mobile_Renderer.asset` | Without it the phone shows the clear colour (yellow) plus the map meshes instead of the camera |
| XR loaders per platform: ARCore for Android, ARKit for iOS | `Assets/XR/XRGeneralSettingsPerBuildTarget.asset`, `ProjectSettings/EditorBuildSettings.asset` | AR does not start on the phone without them |
| Player settings | `ProjectSettings/ProjectSettings.asset` | App ID `com.kmutt.arnav` (Android and iOS); Android min SDK 24 (ARCore needs it); Android graphics API OpenGLES3 only; iOS camera permission text; `UNITY_XR_ARKIT_LOADER_ENABLED` define for iOS |
| `DeviceDebugPanel` | `Assets/DevTools/DeviceDebugPanel/` | Temporary on-phone UI for testing (§5). Compiled only into development builds and the Editor. Delete it once the real UI lands |

PR #3 edited nothing under `Assets/KMUTT_ARNav/` (README §4: that folder belongs to the AR/map team).

### 2.2 Poster anchors (map team, commit `9adb3e4`)

| Change | Where |
|---|---|
| The 25 room-sign/directory anchors replaced by the 6 poster anchors (kind `Poster`) | `Assets/KMUTT_ARNav/Data/kmutt_cpe_floors.json` (`anchors` list), imported into `SampleScene.unity` under `Floor_xx/Anchors` |
| Picture of the poster spots (measured 10 Dec) | `Assets/KMUTT_ARNav/Data/poster_positions.png` |
| `KMUTT_SignLibrary` deleted | `Assets/KMUTT_ARNav/` |
| Anchor created with `TryAddAnchorAsync`; the map moves at once and is parented to the anchor when ARCore confirms it | `Scripts/Runtime/AR/MapAligner.cs` |
| **Import Poster Anchors** button | `Scripts/Editor/ARMapToolsWindow.cs` |
| Poster table and rules | `README.md`, "Virtual anchors (printed posters)" |

### 2.3 Routes end at the room door (map team `b48d59e` and `bd1e207` / PR #6, 12 Dec)

Rooms are stored at their centre, which is 5–11 m inside the room (about 9 m in the middle case). Now the route stops at the door instead.

| Change | Where |
|---|---|
| `entrances` list on each room (points in the corridor just outside each door); 23 rooms have them. Picture: `Data/room_entrances.png` | `kmutt_cpe_floors.json`, `NavNode.entrances`, re-imported into `SampleScene.unity` |
| `PlanRoute` routes to whichever door is cheapest to reach and ends exactly on it (rooms without entrances still end at the room node). You have arrived within `doorArriveRadius` 2.5 m of the door, and the message becomes *"You have arrived. Room 1114 - Classroom is on your left"*. The side is left out when the room centre is more than 12 m away (e.g. a hall) | `NavigationController.cs` |
| App: the Route/Preview distance and ETA, and the AR progress total, come from the same `nav.PlanRoute`, so they match the AR route (before `b48d59e` they were about 9 m too long) | `Assets/App/UI/Scripts/RoutePlanner.cs` |
| Debug panel **Door** tab: mark a room's real door on site (§5) | `Assets/DevTools/DeviceDebugPanel/DeviceDebugPanel.cs` |
| App: the arrived card shows the side from that message (`CB4 / S2 • Floor 11 • On your left`) | `Assets/App/UI/Scripts/ArScreens.cs` |

Checked in the Editor on 12 Dec: all 23 rooms from 3 starting points (69 routes) end on a door point, and every door point is within 0.5 m of a walkable node, so the last straight step never crosses a wall.

If the Editor had `SampleScene` open before you pulled `b48d59e`, reload it from disk (File → Open Scene) before saving. The open copy has no door points, and saving it would delete them.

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
- Each image name maps to a marker: `KMUTT_F10_A` → `Poster_F10_A`, and so on for all six.
- Posters need the department's permission before they go on the walls.

### 3.3 OCR fallback, if posters are not allowed

This was tested offline only. No OCR code is in the project.

- Reading the room number off the existing signs with OCR (tested with RapidOCR / PaddleOCR on simulated phone frames) got 21 of 22 signs right at up to 3 m and 40°. It made one mistake (1113 read as 1013), and only under 45° + blur + dim light combined.
- Matching rules that made it work: try an exact match first, then treat "1" and "7" as interchangeable (the sign font's 1 looks like 7, but rooms 1017 and 1117 really contain a 7), then break ties using the room name text.
- `sign_1002` has vertical text and would need a rotated pass.
- OCR only tells you *which* sign it is, not where. The 3D pose would have to come from a raycast onto a vertical AR plane, so `ARPlaneManager` would also need vertical detection.
- On a phone this would mean ML Kit text recognition (Android) or Unity Inference Engine with an OCR model, fed from `ARCameraManager.TryAcquireLatestCpuImage`.

### 3.4 One bad image library empties the others

ARCore's build step (`ARCoreImageLibraryBuildProcessor`) processes every `XRReferenceImageLibrary` in the project in turn and **stops at the first one that throws**. Libraries after it get no data, and the phone shows a "no data" error.

- This used to bite us: while `KMUTT_SignLibrary` existed, the poster library only built because `Assets/App/` sorts before `Assets/KMUTT_ARNav/`. The sign library is gone now (`9adb3e4`), so folder order no longer matters.
- It will happen again if anyone adds a library with an image that scores too low. Check every new image with `arcoreimg eval-img` first (score ≥ 75).
- To check a build, search the Editor log for `PosterLibrary.asset` in the build size report: about 42.7 KB means good, under 1 KB means empty.

---

## 4. Build and install

### 4.1 Build

1. Unity **6000.0.85f1** with **Android Build Support** (OpenJDK, Android SDK & NDK) installed through Unity Hub.
2. File → Build Profiles → **Android** → Switch Platform.
3. Tick **Development Build**. This is what turns on the debug panel.
4. Build to `Builds/Android/KMUTT_ARNav.apk`. `Builds/` is ignored by git.
5. In the log, check that there is no `Error building XRReferenceImageLibrary` and that `KMUTT_PosterLibrary.asset` is about 42.7 KB in the size report (§3.4).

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
7. Phone logs: `adb logcat -c` before opening the app, then `adb logcat -d | grep -i unity` afterwards. Some phones keep only 256 KiB of log, so the app's lines disappear within minutes. Run `adb logcat -G 16M` first, or save the log while testing: `adb logcat -s Unity:V > phone.log`. Look for `[MapAligner] Map aligned via floor …`.

---

## 5. Debug panel: testing without the real UI

`Assets/DevTools/DeviceDebugPanel/DeviceDebugPanel.cs` is drawn with IMGUI, so it needs no Canvas or prefab and adds nothing to the scene. It spawns itself in development builds whenever the scene has a `NavigationController`. Release builds never contain it.

- **Status tab:** AR session state, whether the map is aligned (and how: image or manual), navigation state and destination, distance left, the phone's position in map coordinates, and FPS.
- **Align tab:** for testing without posters.
  1. Stand on a spot you can identify (a room door, lift or stairs), face the map's +Z direction (across the main corridor, towards the wall Floor 10's poster C is on), and tap that spot in the list.
  2. Use **rotate** (±5°, ±45°, around where you stand) and **shift** (±0.25 m, relative to where you look) until the arrows follow the real corridor.
  3. "Reset alignment" clears it.
- **Go tab:** pick a destination, or cancel navigation. After a nudge, the route is re-planned automatically.
- **Door tab:** fix where a route ends. Scan the nearest poster, start navigating to the room (Go tab), walk to its real door (for a hall, the spot where the route should stop), then tap **Route ends HERE** (or **Add a second door HERE**). The route re-plans at once so you can check it. The points are copied to the clipboard as `"entrances": [...]` lines; send them to the map team for `kmutt_cpe_floors.json`. Changes on the phone are lost when the app closes.
- The current instruction text is shown at the bottom. "Hide" collapses the panel.

It only uses `NavigationController` and `MapAligner`'s public API (`AlignStandingOnNode`, `ResetAlignment`, `StartNavigation`, `Cancel`, `LastSign`, the UnityEvents), as README §9 asks. The nudge buttons move the `BuildingMap` transform directly, and the Door tab edits the destination's `entrances` list in memory.

---

## 6. Known risks and open issues

1. **Poster positions were measured by hand** (10 Dec, with A4 sheets). Any measuring error shows up directly: if a poster hangs somewhere other than its marker, the map will be placed wrongly by that same offset. Marker axes: +Y points out of the wall towards the viewer, +Z points to the top of the poster.
2. **Printing scale matters.** The library says each poster is 0.21 m wide. If it is printed with "fit to page" or margins, the map will be placed at the wrong distance. Measure a print with a ruler: it must be 21.0 cm wide.
3. **Drift between posters is unknown.** Between posters only ARCore tracking carries the user. Long corridors, plain walls or bad light may make the arrows slide.
4. **Only tested on a monitor.** Glare from printed posters under corridor lights, or the posters being too far or at an angle, has not been tested yet.
5. **iOS has never been built.** That needs a Mac with Xcode.
6. **The repo's own posters** are placeholders designed to be easy for ARCore to track. They can be redesigned (for example with branding), but every new design should be checked with `arcoreimg eval-img` (score ≥ 75) before printing, and the library rebuilt.

---

## 7. Next steps

Done since 5 Dec: markers for all 6 posters, `KMUTT_SignLibrary` removed, `TryAddAnchorAsync`, and all 6 posters checked on the phone (from a monitor).

### 7.1 Needs permission or a decision first

- [x] **Ask the department for permission** to put 6 A4 posters on the walls of floors 10 and 11 (3 per floor).
- [x] **Agree the exact spots** with them. The current plan is the east lift lobby, the west lift lobby and the middle of the main corridor on each floor (`Data/poster_positions.png`). Spots should have even light, no glass in front, and be visible from the corridor.

### 7.2 Can be done now, without permission

- [ ] **On-site test with manual alignment** (debug panel, §5) on both floors: do the walls and arrows line up with the real corridors, and how far does the map drift over about 50 m?
- [ ] **Quick poster test on site** with the poster shown on a phone/tablet screen or a print held in the hand: check detection distance and angle, and glare from the corridor lights.
- [ ] **Test print**: print one poster at 100% on A4 and check that it is 21.0 cm wide.

### 7.3 After permission

- [x] Print all 6 at 100% on A4 (matte paper if possible, to avoid glare) and put them up at the agreed spots, centre 1.5 m above the floor.
- [x] Measure each real position (distance from a known corner, door or lift, and height) and the direction the wall faces.
- [x] Map team: put the measurements into the JSON `anchors` list, set `"confirmed": true`, press **Import Poster Anchors**, and commit (done in `eafbab8`, 10 Dec).
- [ ] Run the full on-site test: scan a poster, navigate to a room, including a floor change (F10 ↔ F11) and walking past the other posters. Check that the route stops at the right door and that the arrived card names the correct side.

### 7.4 Separate work

- [x] Real UI from the Figma design, built in `Assets/App/` against README §9.
- [ ] Delete `Assets/DevTools/DeviceDebugPanel/` once on-site testing no longer needs it.
- [ ] Backend / API integration.
- [ ] iOS build once someone has access to a Mac.
- [ ] Optional: OCR fallback (§3.3), only if posters are not allowed.

---

## 8. Notes for AI assistants working in this repo

- `Assets/KMUTT_ARNav/` belongs to the map team. Do not edit, move or delete anything there without explicit permission. App-side assets go in `Assets/App/`, dev-only tools in `Assets/DevTools/`.
- Use only `NavigationController` and `MapAligner`'s public API (README §9).
- A Unity build reporting "Success" does **not** mean the image libraries were built. Check the log (§3.4).
- Poster positions live in the JSON `anchors` list (map team). Change them there and re-import; do not hand-edit only the scene objects, or the next import will overwrite them.
- Do not commit the build noise listed in §4.2, nor `Library/`, `Temp/`, `Logs/`, `UserSettings/` or `Builds/`. Teammates may have local-only changes in `Packages/manifest.json`, `Packages/packages-lock.json` and `ProjectSettings.asset` (for example `runInBackground` or Linux graphics APIs). Stage specific paths and hunks, never `git add .`.
- Don't edit `SampleScene.unity` while someone else is editing it.
