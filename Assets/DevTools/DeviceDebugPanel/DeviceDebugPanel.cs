#if DEVELOPMENT_BUILD || UNITY_EDITOR   // Never compiled into release builds.
using System.Collections.Generic;
using KMUTT.ARNav;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace KMUTT.DevTools
{
    /// <summary>
    /// Stand-in UI for testing on a phone before the real (Figma) UI exists.
    /// Drawn with IMGUI, so it needs no Canvas, prefab or TextMeshPro, and nothing is saved into the scene.
    ///
    /// Lets a tester:
    ///   * see AR / alignment / navigation state and the live instruction text,
    ///   * align the map without posters: stand on a known spot, pick it, tap "Align here",
    ///     then nudge rotation/position until the arrows follow the real corridor,
    ///   * pick a destination and start / cancel navigation,
    ///   * fix where a route ends: stand at the real door (or the spot a hall route should stop), tap "Route ends here".
    ///     The route updates at once, and the map-space point is copied so it can be put into kmutt_cpe_floors.json.
    ///
    /// Spawned automatically in development builds on device. Delete this folder once the real UI lands.
    /// </summary>
    public class DeviceDebugPanel : MonoBehaviour
    {
        const int PageSize = 7;

        NavigationController nav;
        MapAligner aligner;
        BuildingMap map;
        Camera cam;

        enum Tab { Status, Align, Go, Door }
        Tab tab = Tab.Status;
        bool collapsed;
        int alignPage, destPage;

        List<NavNode> alignSpots;
        List<NavNode> destinations;
        NavNode alignedOn;

        string instruction = "", located = "";
        // nodeId -> door points marked on site this session (map space)
        readonly Dictionary<string, List<Vector3>> marked = new Dictionary<string, List<Vector3>>();
        string copiedNote = "";
        float distance = -1f;
        NavState navState = NavState.Idle;

        GUIStyle label, button, header;
        float scale = 1f;

#if DEVELOPMENT_BUILD && !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Spawn()
        {
            if (FindFirstObjectByType<NavigationController>() == null) return;
            var go = new GameObject("[DeviceDebugPanel]");
            DontDestroyOnLoad(go);
            go.AddComponent<DeviceDebugPanel>();
        }
#endif

        void Start()
        {
            nav = FindFirstObjectByType<NavigationController>();
            aligner = FindFirstObjectByType<MapAligner>();
            map = FindFirstObjectByType<BuildingMap>();
            cam = nav != null && nav.arCamera != null ? nav.arCamera : Camera.main;
            if (nav == null || aligner == null || map == null) { Debug.LogWarning("[DebugPanel] Navigation system not found"); enabled = false; return; }

            destinations = nav.GetDestinations();
            // Spots a tester can physically find: named rooms plus lifts and stairs.
            alignSpots = new List<NavNode>();
            foreach (var n in nav.Graph.nodes)
                if (n.isDestination || n.IsTransition) alignSpots.Add(n);
            alignSpots.Sort((a, b) => a.floorLevel != b.floorLevel ? a.floorLevel.CompareTo(b.floorLevel) : string.CompareOrdinal(a.Label, b.Label));

            nav.onInstruction.AddListener(s => instruction = s);
            nav.onStateChanged.AddListener(s => navState = s);
            nav.onDistanceRemaining.AddListener(d => distance = d);
            nav.onLocated.AddListener(s => located = s);
            Debug.Log($"[DebugPanel] {destinations.Count} destinations, {alignSpots.Count} alignment spots");
        }

        // ---------------------------------------------------------------- drawing

        void Styles()
        {
            // Design for a ~400 pt wide portrait layout, scaled to the actual screen.
            scale = Mathf.Max(1f, Screen.width / 420f);
            if (label != null) return;
            label = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
            label.normal.textColor = Color.white;
            header = new GUIStyle(label) { fontStyle = FontStyle.Bold, fontSize = 16 };
            button = new GUIStyle(GUI.skin.button) { fontSize = 15, wordWrap = true };
        }

        void OnGUI()
        {
            Styles();
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = Screen.width / scale, h = Screen.height / scale;
            float top = 30f; // stay clear of the status bar / notch

            if (collapsed)
            {
                if (GUI.Button(new Rect(w - 110, top, 100, 44), "Debug ▾", button)) collapsed = false;
                if (!string.IsNullOrEmpty(instruction)) Box(new Rect(10, h - 80, w - 20, 70), instruction);
                return;
            }

            float panelH = Mathf.Min(h * 0.55f, 520f);
            GUI.Box(new Rect(5, top, w - 10, panelH), GUIContent.none);
            GUILayout.BeginArea(new Rect(12, top + 6, w - 24, panelH - 12));

            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(tab == Tab.Status, "Status", button, GUILayout.Height(40))) tab = Tab.Status;
            if (GUILayout.Toggle(tab == Tab.Align, "Align", button, GUILayout.Height(40))) tab = Tab.Align;
            if (GUILayout.Toggle(tab == Tab.Go, "Go", button, GUILayout.Height(40))) tab = Tab.Go;
            if (GUILayout.Toggle(tab == Tab.Door, "Door", button, GUILayout.Height(40))) tab = Tab.Door;
            if (GUILayout.Button("Hide ▴", button, GUILayout.Height(40), GUILayout.Width(80))) collapsed = true;
            GUILayout.EndHorizontal();
            GUILayout.Space(6);

            switch (tab)
            {
                case Tab.Status: DrawStatus(); break;
                case Tab.Align: DrawAlign(); break;
                case Tab.Go: DrawGo(); break;
                case Tab.Door: DrawDoor(); break;
            }
            GUILayout.EndArea();

            if (!string.IsNullOrEmpty(instruction)) Box(new Rect(10, h - 80, w - 20, 70), instruction);
        }

        void Box(Rect r, string text)
        {
            GUI.Box(r, GUIContent.none);
            GUI.Box(r, GUIContent.none); // twice = darker
            GUI.Label(new Rect(r.x + 10, r.y + 6, r.width - 20, r.height - 12), text, header);
        }

        void DrawStatus()
        {
            GUILayout.Label($"AR session: {ARSession.state}", label);
            GUILayout.Label(aligner.IsAligned
                ? $"Aligned: yes (floor {aligner.LastAlignedFloor}{(alignedOn != null ? $", manual on {alignedOn.Label}" : ", from image")})"
                : "Aligned: NO - use the Align tab or scan a poster", label);
            GUILayout.Label($"Navigation: {navState}{(nav.Destination != null ? $" → {nav.Destination.Label}" : "")}", label);
            if (distance >= 0f) GUILayout.Label($"Distance left: {distance:0.0} m", label);
            if (!string.IsNullOrEmpty(located)) GUILayout.Label(located, label);
            if (cam != null)
            {
                Vector3 m = map.WorldToMap(cam.transform.position);
                GUILayout.Label($"Camera in map: x {m.x:0.0}  y {m.y:0.0}  z {m.z:0.0}", label);
            }
            GUILayout.Label($"FPS: {1f / Mathf.Max(Time.smoothDeltaTime, 1e-4f):0}", label);
            int from = Mathf.Max(0, aligner.AlignLog.Count - 4);
            for (int i = from; i < aligner.AlignLog.Count; i++) GUILayout.Label(aligner.AlignLog[i], label);
        }

        void DrawAlign()
        {
            GUILayout.Label("Stand on the spot, face the map's +Z direction (across the main corridor, towards the wall Floor 10's poster C is on), tap it. Then nudge until the arrows match.", label);
            NavNode picked = PagedList(alignSpots, ref alignPage);
            if (picked != null)
            {
                aligner.AlignStandingOnNode(picked);
                alignedOn = picked;
                Debug.Log($"[DebugPanel] Manual alignment on {picked.nodeId}");
            }

            GUI.enabled = aligner.IsAligned;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("⟲ 45°", button, GUILayout.Height(40))) Rotate(-45f);
            if (GUILayout.Button("⟲ 5°", button, GUILayout.Height(40))) Rotate(-5f);
            if (GUILayout.Button("5° ⟳", button, GUILayout.Height(40))) Rotate(5f);
            if (GUILayout.Button("45° ⟳", button, GUILayout.Height(40))) Rotate(45f);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("◀ 0.25", button, GUILayout.Height(40))) Shift(-0.25f, 0f);
            if (GUILayout.Button("▲ 0.25", button, GUILayout.Height(40))) Shift(0f, 0.25f);
            if (GUILayout.Button("▼ 0.25", button, GUILayout.Height(40))) Shift(0f, -0.25f);
            if (GUILayout.Button("0.25 ▶", button, GUILayout.Height(40))) Shift(0.25f, 0f);
            GUILayout.EndHorizontal();
            if (GUILayout.Button("Reset alignment", button, GUILayout.Height(40))) { aligner.ResetAlignment(); alignedOn = null; }
            GUI.enabled = true;
        }

        void DrawGo()
        {
            NavNode picked = PagedList(destinations, ref destPage);
            if (picked != null) nav.StartNavigation(picked);
            GUI.enabled = nav.Destination != null;
            if (GUILayout.Button("Cancel navigation", button, GUILayout.Height(40))) { nav.Cancel(); instruction = ""; distance = -1f; }
            GUI.enabled = true;
        }

        // ---------------------------------------------------------------- door / end-point marking

        void DrawDoor()
        {
            var dest = nav.Destination;
            if (dest == null)
            {
                GUILayout.Label("1) Scan the nearest poster.  2) Go tab: start navigating to the room.  3) Walk to its real door " +
                                "(for a hall: the spot where the route should stop) and come back here.", label);
            }
            else
            {
                GUILayout.Label($"Destination: {dest.Label}", header);
                GUILayout.Label(aligner.LastSign != null && alignedOn == null
                    ? $"Aligned from poster {aligner.LastSign.referenceImageName}"
                    : "Not aligned from a poster: scan the nearest poster first, or the point will be off", label);
                GUILayout.Label(dest.entrances.Count == 0 ? "Route now ends at: the room centre"
                                                          : $"Route now ends at: {Fmt(dest.entrances[0])}{(dest.entrances.Count > 1 ? $" (+{dest.entrances.Count - 1} more)" : "")}", label);

                GUI.enabled = aligner.IsAligned && cam != null;
                if (GUILayout.Button("Route ends HERE (replace door)", button, GUILayout.Height(44))) MarkDoor(dest, replace: true);
                if (GUILayout.Button("Add a second door HERE", button, GUILayout.Height(40))) MarkDoor(dest, replace: false);
                GUI.enabled = true;
            }

            GUI.enabled = marked.Count > 0;
            if (GUILayout.Button($"Copy all marked doors ({marked.Count} rooms)", button, GUILayout.Height(40))) CopyMarked();
            GUI.enabled = true;
            if (!string.IsNullOrEmpty(copiedNote)) GUILayout.Label(copiedNote, label);
        }

        void MarkDoor(NavNode dest, bool replace)
        {
            Vector3 p = map.WorldToMap(cam.transform.position);
            var floor = map.GetFloor(dest.floorLevel);
            p.y = floor != null ? floor.baseY : 0f;   // stored on the floor, in map space (Floor 11 = 3.5)

            if (replace) dest.entrances.Clear();
            dest.entrances.Add(p);
            if (!marked.TryGetValue(dest.nodeId, out var list) || replace) marked[dest.nodeId] = list = new List<Vector3>();
            list.Add(p);
            Debug.Log($"[DebugPanel] Door for {dest.nodeId} at {Fmt(p)}");

            nav.StartNavigation(dest);   // re-plan at once so the new end point can be checked on the spot
            CopyMarked();
        }

        /// <summary>Copies lines that can be pasted to the map team, or into the room's "entrances" in kmutt_cpe_floors.json.</summary>
        void CopyMarked()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var kv in marked)
            {
                sb.Append(kv.Key).Append(" \"entrances\": [");
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    var v = kv.Value[i];
                    sb.Append(i > 0 ? ", " : "").Append(System.FormattableString.Invariant($"{{\"x\": {v.x:0.000}, \"y\": {v.y:0.0}, \"z\": {v.z:0.000}}}"));
                }
                sb.Append("]\n");
            }
            GUIUtility.systemCopyBuffer = sb.ToString();
            copiedNote = "Copied. Paste it in a chat or note:\n" + sb;
        }

        static string Fmt(Vector3 v) => $"x {v.x:0.0}, z {v.z:0.0}";

        /// <summary>Page through nodes with Prev/Next (IMGUI scroll views don't drag-scroll on touch screens).</summary>
        NavNode PagedList(List<NavNode> nodes, ref int page)
        {
            NavNode picked = null;
            int pages = Mathf.Max(1, Mathf.CeilToInt(nodes.Count / (float)PageSize));
            page = Mathf.Clamp(page, 0, pages - 1);
            for (int i = page * PageSize; i < Mathf.Min(nodes.Count, (page + 1) * PageSize); i++)
                if (GUILayout.Button($"F{nodes[i].floorLevel}  {nodes[i].Label}", button, GUILayout.Height(38))) picked = nodes[i];
            GUILayout.BeginHorizontal();
            GUI.enabled = page > 0;
            if (GUILayout.Button("◀ Prev", button, GUILayout.Height(36))) page--;
            GUI.enabled = true;
            GUILayout.Label($"{page + 1}/{pages}", label, GUILayout.Width(50));
            GUI.enabled = page < pages - 1;
            if (GUILayout.Button("Next ▶", button, GUILayout.Height(36))) page++;
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            return picked;
        }

        // ---------------------------------------------------------------- manual nudges

        /// <summary>Rotate the map about the tester's position (so where you stand stays put).</summary>
        void Rotate(float degrees)
        {
            if (cam == null) return;
            map.transform.RotateAround(cam.transform.position, Vector3.up, degrees);
            AfterNudge();
        }

        /// <summary>Move the map relative to where the tester is looking (right / forward, metres).</summary>
        void Shift(float right, float forward)
        {
            if (cam == null) return;
            Vector3 f = cam.transform.forward; f.y = 0f;
            if (f.sqrMagnitude < 1e-4f) f = cam.transform.up; f.y = 0f; f.Normalize();
            Vector3 r = Vector3.Cross(Vector3.up, f);
            map.transform.position += r * right + f * forward;
            AfterNudge();
        }

        void AfterNudge()
        {
            Physics.SyncTransforms();               // wall colliders moved
            if (nav.Destination != null) nav.StartNavigation(nav.Destination); // re-plan from the corrected pose
        }
    }
}
#endif
