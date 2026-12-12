using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace KMUTT.ARNav
{
    public enum NavState { Idle, NeedsCalibration, Navigating, FloorTransition, Arrived, NoRoute }

    /// <summary>
    /// Glue between tracking, pathfinding and visuals:
    /// AR camera pose → map space → current floor → A* route → per-floor segment → ARPathVisualizer.
    /// Handles arrival, off-route re-planning and stairs/elevator hand-over between Floor 10 and 11.
    /// </summary>
    public class NavigationController : MonoBehaviour
    {
        [Header("References")]
        public BuildingMap map;
        public MapAligner aligner;
        public ARPathVisualizer visualizer;
        public Camera arCamera;
        [Tooltip("Layer of the BuildingMap wall colliders (ARNavWalls).")]
        public LayerMask wallMask;

        [Header("Graph costs")]
        public float stairsPenalty = 15f;
        public float elevatorPenalty = 25f;
        public PathOptions options;

        [Header("Behaviour")]
        public float arriveRadius = 1.5f;
        [Tooltip("Rooms with entrances: the route ends at the door, and you have arrived within this distance of it.")]
        public float doorArriveRadius = 2.5f;
        public float transitionReachRadius = 1.8f;
        public float offRouteDistance = 2.5f;
        public float offRouteSeconds = 2f;
        [Tooltip("Approx. camera height above the floor while walking; used to decide which floor you're on.")]
        public float eyeHeight = 1.4f;
        public bool smoothPath = true;

        [Header("Events (hook UI here)")]
        public UnityEvent<string> onInstruction;
        public UnityEvent<NavState> onStateChanged;
        public UnityEvent<float> onDistanceRemaining;

        public NavState State { get; private set; } = NavState.Idle;
        public NavGraph Graph { get; private set; }
        public int CurrentFloor { get; private set; } = 10;
        public NavNode Destination { get; private set; }

        AStarPathfinder pathfinder;
        PathResult route;
        int segmentIndex;
        List<Vector3> activePolyline;
        float offRouteTimer;
        int destIndex = -1;

        void Reset()
        {
            map = FindFirstObjectByType<BuildingMap>();
            aligner = FindFirstObjectByType<MapAligner>();
            visualizer = FindFirstObjectByType<ARPathVisualizer>();
            arCamera = Camera.main;
            wallMask = LayerMask.GetMask("ARNavWalls");
        }

        void Awake()
        {
            Graph = NavGraph.Build(map, stairsPenalty, elevatorPenalty);
            pathfinder = new AStarPathfinder(Graph);
            Debug.Log($"[Nav] Graph: {Graph.Count} nodes, {Graph.Destinations().Count} destinations");
        }

        void OnEnable()
        {
            if (aligner == null) return;
            aligner.Aligned += OnAligned;
            aligner.SignRecognized += OnSignRecognized;
        }

        void OnDisable()
        {
            if (aligner == null) return;
            aligner.Aligned -= OnAligned;
            aligner.SignRecognized -= OnSignRecognized;
        }

        [Header("Virtual anchors")]
        [Tooltip("Fired when a sign is recognised: text like 'You are at Room 1114 - Classroom'.")]
        public UnityEvent<string> onLocated;
        public float turnAngleThreshold = 35f;

        /// <summary>A room sign / directory board was recognised: tell the user where they are and what to do next.</summary>
        void OnSignRecognized(CalibrationTarget t)
        {
            CurrentFloor = t.floorLevel;
            string where = t.sign != null && !string.IsNullOrEmpty(t.sign.label) ? t.sign.label : t.referenceImageName;
            if (t.sign != null && t.sign.kind == AnchorKind.FloorDirectory) where = $"Floor {t.floorLevel} lift lobby";
            onLocated?.Invoke($"You are at {where}");

            if (Destination == null || State == NavState.Arrived) { Say($"You are at {where}"); return; }
            if (t.sign != null && t.sign.linkedNodeId == Destination.nodeId)
            {
                SetState(NavState.Arrived); visualizer.Hide();
                Say($"You have arrived at {Destination.Label}");
                return;
            }
            // If the scan needed no map correction, OnAligned did not run: re-plan here.
            if (State == NavState.FloorTransition && route != null && t.floorLevel != route.segments[segmentIndex].floorLevel) Replan();
            // Otherwise OnAligned has already re-planned from here; describe the next step.
            Say($"You are at {where}. {NextManeuver()}");
        }

        /// <summary>Plain-language next step from the user's position on the active route.</summary>
        public string NextManeuver()
        {
            if (activePolyline == null || activePolyline.Count < 2 || arCamera == null) return "";
            Vector3 user = UserMap();
            float s = Polyline.Project(activePolyline, user, out _, out _);

            // walk along the polyline to the first vertex after the user with a real turn
            float acc = 0f;
            for (int i = 0; i < activePolyline.Count - 1; i++)
            {
                Vector3 a = activePolyline[i], b = activePolyline[i + 1];
                float len = Vector3.Distance(a, b);
                if (acc + len > s && i + 2 < activePolyline.Count)
                {
                    Vector3 d1 = b - a, d2 = activePolyline[i + 2] - b; d1.y = 0; d2.y = 0;
                    float ang = Vector3.SignedAngle(d1, d2, Vector3.up);
                    if (Mathf.Abs(ang) > turnAngleThreshold)
                    {
                        float dist = acc + len - s;
                        string dir = ang > 0 ? "right" : "left";
                        return dist < 2f ? $"Turn {dir} now" : $"Go straight {dist:0} m, then turn {dir}";
                    }
                }
                acc += len;
            }
            bool last = route != null && segmentIndex == route.segments.Count - 1;
            float rest = Polyline.Length(activePolyline) - s;
            if (last) return $"{Destination.Label} is {rest:0} m ahead";
            var seg = route.segments[segmentIndex];
            return $"Go straight {rest:0} m to the {(seg.exitTransition == EdgeKind.Elevator ? "lift" : "stairs")}";
        }

        public List<NavNode> GetDestinations()
        {
            var list = new List<NavNode>();
            foreach (int i in Graph.Destinations()) list.Add(Graph.nodes[i]);
            list.Sort((a, b) => a.floorLevel != b.floorLevel ? a.floorLevel.CompareTo(b.floorLevel)
                                                              : string.CompareOrdinal(a.Label, b.Label));
            return list;
        }

        public void StartNavigation(string nodeId) => StartNavigation(Graph.nodes.Find(n => n.nodeId == nodeId));

        public void StartNavigation(NavNode destination)
        {
            if (destination == null) { Debug.LogWarning("[Nav] Unknown destination"); return; }
            Destination = destination;
            if (aligner != null) aligner.floorChangeTarget = int.MinValue;
            destIndex = Graph.IndexOf(destination);
            if (aligner != null && !aligner.IsAligned) { SetState(NavState.NeedsCalibration); Say("Point your camera at the nearest room sign to start"); return; }
            Replan();
        }

        public void Cancel()
        {
            Destination = null; destIndex = -1; route = null;
            if (aligner != null) aligner.floorChangeTarget = int.MinValue;
            visualizer.Hide();
            SetState(NavState.Idle);
        }

        void OnAligned(int floor)
        {
            CurrentFloor = floor;
            if (Destination != null && State != NavState.Arrived) Replan();
        }

        Vector3 UserMap() => map.WorldToMap(arCamera.transform.position);

        int DetectFloor(Vector3 userMap)
        {
            var f = map.FloorAtHeight(userMap.y - eyeHeight + 0.4f);
            return f != null ? f.level : CurrentFloor;
        }

        void Replan()
        {
            if (destIndex < 0) return;
            Vector3 user = UserMap();
            CurrentFloor = DetectFloor(user);
            int start = Graph.NearestNode(user, CurrentFloor);
            if (start < 0) { SetState(NavState.NoRoute); Say($"No walkable nodes on floor {CurrentFloor}"); return; }

            route = PlanRoute(start, Destination, out endsAtDoor);
            if (!route.found)
            {
                visualizer.Hide();
                SetState(NavState.NoRoute);
                Say(options.avoidStairs ? "No step-free route found" : "No route found");
                return;
            }
            segmentIndex = 0;
            ShowSegment(user);
            SetState(NavState.Navigating);
        }

        bool endsAtDoor;

        /// <summary>
        /// Route from graph node <paramref name="start"/> to <paramref name="dest"/>.
        /// Destinations with entrance points (doors, or the spot where a hall route should stop) are routed to the
        /// entrance that is cheapest to reach, and the route ends exactly on it. Other destinations end at their node.
        /// Used by the AR view and by the app's route preview, so both always show the same route.
        /// </summary>
        public PathResult PlanRoute(int start, NavNode dest, out bool endsAtEntrance)
        {
            endsAtEntrance = false;
            int goal = Graph.IndexOf(dest);
            if (start < 0 || goal < 0) return new PathResult();
            var ents = dest.entrances;
            if (ents == null || ents.Count == 0) return pathfinder.FindPath(start, goal, options);

            PathResult best = null;
            Vector3 bestDoor = default;
            float bestCost = float.MaxValue;
            foreach (var e in ents)
            {
                int near = Graph.NearestNode(e, dest.floorLevel);
                if (near < 0) continue;
                var r = pathfinder.FindPath(start, near, options);
                if (!r.found) continue;
                Vector3 np = Graph.positions[near];
                float cost = r.totalCost + Vector2.Distance(new Vector2(np.x, np.z), new Vector2(e.x, e.z));
                if (cost < bestCost) { bestCost = cost; best = r; bestDoor = e; }
            }
            if (best == null) return pathfinder.FindPath(start, goal, options);   // no usable entrance: go to the room itself

            var last = best.segments[best.segments.Count - 1];
            float y = last.mapPoints[last.mapPoints.Count - 1].y;
            last.mapPoints.Add(new Vector3(bestDoor.x, y, bestDoor.z));
            best.totalCost = bestCost;
            endsAtEntrance = true;
            return best;
        }

        /// <summary>"on your left" / "on your right" / "ahead", from the door towards the room centre.</summary>
        string RoomSide(Vector3 userMap)
        {
            if (Destination == null || arCamera == null) return "";
            Vector3 toRoom = map.WorldToMap(Destination.transform.position) - userMap; toRoom.y = 0;
            Vector3 fwd = map.transform.InverseTransformDirection(arCamera.transform.forward); fwd.y = 0;
            if (toRoom.sqrMagnitude < 1e-4f || fwd.sqrMagnitude < 1e-4f) return "";
            if (toRoom.sqrMagnitude > 144f) return "";   // more than 12 m away (e.g. Department Hall centre): "left/right" would mislead
            float a = Vector3.SignedAngle(fwd, toRoom, Vector3.up);
            if (Mathf.Abs(a) < 40f) return " ahead of you";
            if (Mathf.Abs(a) > 140f) return " behind you";
            return a > 0 ? " on your right" : " on your left";
        }

        void ShowSegment(Vector3 userMap)
        {
            var seg = route.segments[segmentIndex];
            var pts = new List<Vector3>(seg.mapPoints.Count + 1);
            // Start the line at the user's feet when they're on this segment's floor
            if (seg.floorLevel == CurrentFloor)
            {
                var floor = map.GetFloor(seg.floorLevel);
                float baseY = floor != null ? floor.baseY : seg.mapPoints[0].y;
                pts.Add(new Vector3(userMap.x, baseY, userMap.z));
            }
            pts.AddRange(seg.mapPoints);
            activePolyline = smoothPath ? PathSmoother.Smooth(pts, map.transform, wallMask) : pts;

            bool last = segmentIndex == route.segments.Count - 1;
            visualizer.ShowRoute(activePolyline, endIsTransition: !last);

            if (last) Say($"Head to {Destination.Label}");
            else Say($"Walk to the {(seg.exitTransition == EdgeKind.Elevator ? "elevator" : "stairs")}, then go to floor {seg.nextFloorLevel}");
        }

        void Update()
        {
            if (route == null || !route.found || arCamera == null) return;
            // While going up/down, arrows stay hidden; only a poster scan (OnAligned) re-plans.
            if (State != NavState.Navigating) return;

            Vector3 user = UserMap();
            int floorNow = DetectFloor(user);
            var seg = route.segments[segmentIndex];
            bool last = segmentIndex == route.segments.Count - 1;

            // --- Floor change detection ---
            if (floorNow != CurrentFloor)
            {
                CurrentFloor = floorNow;
                if (!last && floorNow == seg.nextFloorLevel)
                {
                    // Re-plan from where we actually are on the new floor (robust to taking a different staircase)
                    Replan();
                    if (aligner != null && aligner.targets.Exists(t => t.floorLevel == floorNow))
                        Say($"Welcome to floor {floorNow}. Scan the floor {floorNow} poster to refine accuracy, or keep following the arrows");
                    return;
                }
                Replan();
                return;
            }

            visualizer.Tick(user);

            float s = Polyline.Project(activePolyline, user, out float offDist, out _);
            float remaining = Polyline.Length(activePolyline) - s;
            for (int i = segmentIndex + 1; i < route.segments.Count; i++) remaining += Polyline.Length(route.segments[i].mapPoints);
            onDistanceRemaining?.Invoke(remaining);

            Vector3 end = activePolyline[activePolyline.Count - 1];
            float toEnd = Vector2.Distance(new Vector2(user.x, user.z), new Vector2(end.x, end.z));

            if (last && toEnd < (endsAtDoor ? doorArriveRadius : arriveRadius))
            {
                SetState(NavState.Arrived);
                string side = endsAtDoor ? RoomSide(user) : "";
                Say(side.Length > 0 ? $"You have arrived. {Destination.Label} is{side}" : $"You have arrived at {Destination.Label}");
                visualizer.Hide();
                return;
            }

            if (!last && toEnd < transitionReachRadius && State != NavState.FloorTransition)
            {
                SetState(NavState.FloorTransition);
                visualizer.Hide();
                if (aligner != null) aligner.floorChangeTarget = seg.nextFloorLevel;
                string how = seg.exitTransition == EdgeKind.Elevator ? "Take the elevator" : "Take the stairs";
                string dir = seg.nextFloorLevel > seg.floorLevel ? "up" : "down";
                Say($"{how} {dir} to floor {seg.nextFloorLevel}, then scan the floor {seg.nextFloorLevel} poster");
                return;
            }

            // --- Off-route re-planning ---
            if (State == NavState.Navigating && offDist > offRouteDistance)
            {
                offRouteTimer += Time.deltaTime;
                if (offRouteTimer > offRouteSeconds) { offRouteTimer = 0; Say("Re-routing…"); Replan(); }
            }
            else offRouteTimer = 0;
        }

        void SetState(NavState s)
        {
            if (State == s) return;
            State = s;
            onStateChanged?.Invoke(s);
        }

        void Say(string msg)
        {
            onInstruction?.Invoke(msg);
            Debug.Log($"[Nav] {msg}");
        }
    }
}
