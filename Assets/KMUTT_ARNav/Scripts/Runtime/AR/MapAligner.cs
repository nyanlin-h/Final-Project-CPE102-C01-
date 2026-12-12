using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace KMUTT.ARNav
{
    [Serializable]
    public class CalibrationTarget
    {
        [Tooltip("Must match the image name in your XRReferenceImageLibrary.")]
        public string referenceImageName;
        [Tooltip("Empty GameObject under BuildingMap placed exactly where the printed poster hangs. " +
                 "Its +Y axis points OUT of the wall (towards the viewer), +Z points to the TOP of the poster.")]
        public Transform markerInMap;
        public int floorLevel = 10;
        [HideInInspector] public AnchorSign sign;   // set when the target was collected from an AnchorSign
    }

    /// <summary>
    /// Registers the BuildingMap (digital twin) onto the real building.
    ///   1) Image calibration (production): scan a printed poster whose position is known in the map.
    ///   2) Manual "stand here" alignment (testing): stand on a known node facing a known direction.
    /// After alignment the map is parented under an ARAnchor so ARCore/ARKit keep correcting drift.
    /// Requires AR Foundation 6.x. On 5.x, swap trackablesChanged for trackedImagesChanged.
    /// </summary>
    public class MapAligner : MonoBehaviour
    {
        public BuildingMap map;
        public ARTrackedImageManager imageManager;
        [Tooltip("Optional: used to find the real floor height for manual alignment.")]
        public ARPlaneManager planeManager;
        [Tooltip("Creates the ARAnchor that keeps the map in place. Found automatically on XR Origin if left empty.")]
        public ARAnchorManager anchorManager;
        public Camera arCamera;

        public List<CalibrationTarget> targets = new List<CalibrationTarget>();

        [Header("Virtual anchors (room signs / directory boards)")]
        [Tooltip("Add every AnchorSign under the BuildingMap as a target automatically.")]
        public bool useAnchorSigns = true;
        [Tooltip("Once aligned, a recognised sign is only trusted if it is within this distance of where the map expects it. " +
                 "Protects against look-alike signs (e.g. the three 'Classroom' signs 1114-1116).")]
        public float gateDistance = 4f;
        [Tooltip("If a sign keeps being seen far from its expected place for this many frames, trust it anyway (the first alignment was wrong).")]
        public int mismatchFramesToOverride = 45;
        [Tooltip("Frames averaged when correcting drift from a sign while already aligned.")]
        public int samplesToRelock = 8;

        [Header("Image calibration quality")]
        [Tooltip("Keep the map upright (gravity from AR) and take only heading from the image. Strongly recommended.")]
        public bool yawOnly = true;
        [Tooltip("Number of stable tracked frames averaged before locking.")]
        public int samplesToLock = 20;
        [Tooltip("Ignore samples taken from farther than this (pose noise grows with distance).")]
        public float maxScanDistance = 2.5f;
        [Tooltip("Re-calibrating from an image is ignored if it would move the map less than this (m).")]
        public float minCorrection = 0.05f;

        [Header("Manual alignment")]
        public float fallbackEyeHeight = 1.4f;

        [Header("Diagnostics / safety (added 12 Dec)")]
        [Tooltip("Once locked on a poster, ignore a DIFFERENT poster name that shows up at the same physical spot (a look-alike or mis-match of the same sheet).")]
        public bool ignoreSameSpotOtherName = true;
        public float sameSpotRadius = 1.0f;
        /// <summary>Set by NavigationController at the lift/stairs: a poster on this floor is allowed even at the same spot.</summary>
        [NonSerialized] public int floorChangeTarget = int.MinValue;
        /// <summary>Last alignment events, newest last. Shown in the Debug Status tab.</summary>
        public readonly List<string> AlignLog = new List<string>();
        Vector3 lastLockImgPos; string lastLockName; float lastIgnoreLog; string pendingName = "manual";

        void LogAlign(string msg)
        {
            AlignLog.Add($"{Time.time:0}s {msg}");
            if (AlignLog.Count > 8) AlignLog.RemoveAt(0);
            Debug.Log($"[MapAligner] {msg}");
        }

        public bool IsAligned { get; private set; }
        public int LastAlignedFloor { get; private set; } = int.MinValue;
        public event Action<int> Aligned;              // floor level of the target used
        public event Action<float> CalibrationProgress; // 0..1 while collecting samples
        /// <summary>A sign was recognised and accepted (after gating). Use it for "You are at Room 1114".</summary>
        public event Action<CalibrationTarget> SignRecognized;
        public CalibrationTarget LastSign { get; private set; }

        readonly Dictionary<CalibrationTarget, int> mismatchFrames = new Dictionary<CalibrationTarget, int>();
        readonly Dictionary<CalibrationTarget, float> lastAnnounced = new Dictionary<CalibrationTarget, float>();

        ARAnchor currentAnchor;
        CalibrationTarget collectingFor;
        readonly List<Vector3> posSamples = new List<Vector3>();
        Vector3 fwdSum;

        void Reset()
        {
            map = FindFirstObjectByType<BuildingMap>();
            imageManager = FindFirstObjectByType<ARTrackedImageManager>();
            planeManager = FindFirstObjectByType<ARPlaneManager>();
            anchorManager = FindFirstObjectByType<ARAnchorManager>();
            arCamera = Camera.main;
        }

        void Awake()
        {
            if (anchorManager == null) anchorManager = FindFirstObjectByType<ARAnchorManager>();
            if (!useAnchorSigns || map == null) return;
            foreach (var sign in map.GetComponentsInChildren<AnchorSign>(true))
            {
                if (string.IsNullOrEmpty(sign.referenceImageName)) continue;
                // An imported anchor (from the JSON) wins over a hand-made target with the same image name,
                // e.g. the old placeholder Poster_F10_A objects in the Targets list.
                var existing = targets.Find(t => t.referenceImageName == sign.referenceImageName);
                if (existing != null) { existing.markerInMap = sign.transform; existing.floorLevel = sign.floorLevel; existing.sign = sign; continue; }
                targets.Add(new CalibrationTarget { referenceImageName = sign.referenceImageName, markerInMap = sign.transform, floorLevel = sign.floorLevel, sign = sign });
            }
            Debug.Log($"[MapAligner] {targets.Count} anchor targets");
        }

        void OnEnable()
        {
            if (imageManager != null) imageManager.trackablesChanged.AddListener(OnImagesChanged);
        }

        void OnDisable()
        {
            if (imageManager != null) imageManager.trackablesChanged.RemoveListener(OnImagesChanged);
        }

        void OnImagesChanged(ARTrackablesChangedEventArgs<ARTrackedImage> args)
        {
            foreach (var img in args.added) Consider(img);
            foreach (var img in args.updated) Consider(img);
        }

        void Consider(ARTrackedImage img)
        {
            if (img.trackingState != TrackingState.Tracking) return;   // Limited = extrapolated, not good enough
            var target = targets.Find(t => t.referenceImageName == img.referenceImage.name);
            if (target == null || target.markerInMap == null) return;
            if (arCamera != null && Vector3.Distance(arCamera.transform.position, img.transform.position) > maxScanDistance) return;

            // Same physical spot, different name: keep the first lock, do not let a look-alike override it.
            // Exception: after a lift ride ARCore may not notice the height change, so the next floor's poster looks like the same spot.
            bool expectedNewFloor = target.floorLevel == floorChangeTarget && target.floorLevel != LastAlignedFloor;
            if (!expectedNewFloor && IsAligned && ignoreSameSpotOtherName && lastLockName != null && target.referenceImageName != lastLockName &&
                Vector3.Distance(img.transform.position, lastLockImgPos) < sameSpotRadius)
            {
                if (Time.time - lastIgnoreLog > 2f) { lastIgnoreLog = Time.time; LogAlign($"IGNORED {target.referenceImageName}: same spot as {lastLockName}"); }
                return;
            }

            // Gating: once aligned, a sign must appear roughly where the map says it is.
            if (IsAligned)
            {
                float err = Vector3.Distance(target.markerInMap.position, img.transform.position);
                if (err > gateDistance)
                {
                    mismatchFrames.TryGetValue(target, out int m);
                    mismatchFrames[target] = ++m;
                    if (m < mismatchFramesToOverride) return;      // probably a look-alike sign
                    Debug.LogWarning($"[MapAligner] {target.referenceImageName} seen {err:F1} m from expected for {m} frames - re-aligning");
                }
                else mismatchFrames[target] = 0;
            }

            if (collectingFor != target) { collectingFor = target; posSamples.Clear(); fwdSum = Vector3.zero; }

            Quaternion markerRot = target.sign != null ? target.sign.ImageRotation : target.markerInMap.rotation;
            ComputeMapPose(target.markerInMap.position, markerRot, img.transform.position, img.transform.rotation, out var pos, out var rot);
            posSamples.Add(pos);
            fwdSum += rot * Vector3.forward;
            int needed = IsAligned ? samplesToRelock : samplesToLock;
            if (!IsAligned) CalibrationProgress?.Invoke(Mathf.Clamp01(posSamples.Count / (float)needed));

            if (posSamples.Count < needed) return;

            // Average: mean position, mean heading (vector mean avoids 359°/1° wrap issues)
            Vector3 mean = Vector3.zero;
            foreach (var p in posSamples) mean += p;
            mean /= posSamples.Count;
            Vector3 fwd = fwdSum; fwd.y = yawOnly ? 0f : fwd.y;
            Quaternion meanRot = Quaternion.LookRotation(fwd.normalized, Vector3.up);

            posSamples.Clear(); fwdSum = Vector3.zero; collectingFor = null;
            mismatchFrames[target] = 0;

            bool smallChange = IsAligned && Vector3.Distance(mean, map.transform.position) < minCorrection &&
                               Quaternion.Angle(meanRot, map.transform.rotation) < 1f;
            pendingName = target.referenceImageName;
            lastLockName = target.referenceImageName;
            lastLockImgPos = img.transform.position;
            if (!smallChange) ApplyPose(mean, meanRot, target.floorLevel);

            LastSign = target;
            lastAnnounced.TryGetValue(target, out float last);
            if (Time.time - last > 8f || last == 0f)
            {
                lastAnnounced[target] = Time.time;
                SignRecognized?.Invoke(target);
            }
        }

        /// <summary>Pose the map root must take so that markerInMap coincides with the observed image pose.</summary>
        void ComputeMapPose(Vector3 markerWorldPos, Quaternion markerWorldRot, Vector3 imgPos, Quaternion imgRot, out Vector3 mapPos, out Quaternion mapRot)
        {
            Transform root = map.transform;
            // Marker pose expressed in map space (independent of where the map currently is)
            Vector3 mLocalPos = root.InverseTransformPoint(markerWorldPos);
            Quaternion mLocalRot = Quaternion.Inverse(root.rotation) * markerWorldRot;

            mapRot = imgRot * Quaternion.Inverse(mLocalRot);
            if (yawOnly)
            {
                Vector3 f = mapRot * Vector3.forward; f.y = 0f;
                if (f.sqrMagnitude < 1e-6f) f = Vector3.forward;
                mapRot = Quaternion.LookRotation(f.normalized, Vector3.up);
            }
            mapPos = imgPos - mapRot * mLocalPos;
        }

        /// <summary>
        /// Testing without posters: stand on <paramref name="node"/> facing along the node's blue (+Z) axis, then call this.
        /// </summary>
        public void AlignStandingOnNode(NavNode node)
        {
            if (node == null || arCamera == null) return;
            Transform root = map.transform;
            Vector3 nodeLocal = root.InverseTransformPoint(node.transform.position);
            Vector3 nodeFwdLocal = root.InverseTransformDirection(node.transform.forward); nodeFwdLocal.y = 0;

            Vector3 camFwd = arCamera.transform.forward; camFwd.y = 0;
            if (camFwd.sqrMagnitude < 1e-4f) camFwd = arCamera.transform.up; // looking straight down
            camFwd.y = 0;

            Quaternion rot = Quaternion.FromToRotation(nodeFwdLocal.normalized, camFwd.normalized);
            // keep pure yaw
            Vector3 f = rot * Vector3.forward; f.y = 0;
            rot = Quaternion.LookRotation(f.normalized, Vector3.up);

            Vector3 feet = arCamera.transform.position;
            feet.y = FloorHeightBelowCamera();
            Vector3 pos = feet - rot * nodeLocal;
            pendingName = "manual"; lastLockName = null;
            ApplyPose(pos, rot, node.floorLevel);
        }

        float FloorHeightBelowCamera()
        {
            float camY = arCamera.transform.position.y;
            float best = float.NegativeInfinity;
            if (planeManager != null)
            {
                foreach (var plane in planeManager.trackables)
                {
                    if (plane.alignment != PlaneAlignment.HorizontalUp) continue;
                    float y = plane.transform.position.y;
                    if (y < camY - 0.6f && y > camY - 2.2f && y > best) best = y;
                }
            }
            return float.IsNegativeInfinity(best) ? camY - fallbackEyeHeight : best;
        }

        int poseVersion;   // bumps on every new alignment so a slow anchor request from an older one is discarded

        void ApplyPose(Vector3 pos, Quaternion rot, int floorLevel)
        {
            Transform root = map.transform;

            // Detach from the previous anchor before removing it
            root.SetParent(null, true);
            RemoveCurrentAnchor();

            // Move the map now so it is usable this frame; the ARAnchor is attached when ARCore/ARKit confirms it.
            root.SetPositionAndRotation(pos, rot);
            root.localScale = Vector3.one;

            Physics.SyncTransforms();   // wall colliders moved; keep raycasts/smoothing correct this frame
            IsAligned = true;
            LastAlignedFloor = floorLevel;
            Aligned?.Invoke(floorLevel);
            LogAlign($"ALIGN {pendingName} F{floorLevel} map@({pos.x:0.0},{pos.z:0.0}) yaw {rot.eulerAngles.y:0}");

            AttachAnchorAsync(new Pose(pos, rot), floorLevel, ++poseVersion);
        }

        /// <summary>AR Foundation 6 way of creating an anchor (replaces AddComponent&lt;ARAnchor&gt;, which is deprecated).</summary>
        async void AttachAnchorAsync(Pose pose, int floorLevel, int version)
        {
            if (anchorManager == null) anchorManager = FindFirstObjectByType<ARAnchorManager>();
            if (anchorManager == null || anchorManager.subsystem == null || !anchorManager.subsystem.running)
            {
                // Editor / no AR: the map still works, it just is not pinned by ARCore/ARKit.
                Debug.LogWarning("[MapAligner] No running ARAnchorManager - map placed without an ARAnchor.");
                return;
            }

            var result = await anchorManager.TryAddAnchorAsync(pose);
            if (this == null) return;
            if (!result.status.IsSuccess())
            {
                Debug.LogWarning($"[MapAligner] TryAddAnchorAsync failed - map placed without an ARAnchor.");
                return;
            }
            ARAnchor anchor = result.value;
            if (version != poseVersion || !IsAligned)
            {
                // A newer alignment (or a reset) happened while we were waiting
                anchorManager.TryRemoveAnchor(anchor);
                return;
            }
            anchor.gameObject.name = $"BuildingMapAnchor (F{floorLevel})";
            currentAnchor = anchor;
            map.transform.SetParent(anchor.transform, true);   // keep the world pose the map already has
        }

        void RemoveCurrentAnchor()
        {
            if (currentAnchor == null) return;
            if (anchorManager == null || !anchorManager.TryRemoveAnchor(currentAnchor)) Destroy(currentAnchor.gameObject);
            currentAnchor = null;
        }

        public void ResetAlignment()
        {
            IsAligned = false;
            lastLockName = null;
            LogAlign("RESET");
            poseVersion++;
            map.transform.SetParent(null, true);
            RemoveCurrentAnchor();
        }
    }
}
