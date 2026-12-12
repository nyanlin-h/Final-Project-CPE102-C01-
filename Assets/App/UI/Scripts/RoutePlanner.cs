using System.Collections.Generic;
using KMUTT.ARNav;
using UnityEngine;

namespace KMUTT.App
{
    /// <summary>What the UI shows about a route before and during navigation.</summary>
    public class RoutePlan
    {
        public bool found;
        public float meters;
        /// <summary>Meters from the user to the lift/stairs (the end of the first floor's walk); equals <see cref="meters"/> on a single-floor route.</summary>
        public float firstLegMeters;
        public int startFloor;
        public int destFloor;
        /// <summary>"Lift E", "Stairs SE"... or null on a single-floor route.</summary>
        public string transitionName;
        public EdgeKind transitionKind = EdgeKind.Walk;

        public int Minutes => Mathf.Max(1, Mathf.CeilToInt((meters / WalkSpeed + (transitionKind == EdgeKind.Elevator ? 60f : transitionKind == EdgeKind.Stairs ? 30f : 0f)) / 60f));
        public const float WalkSpeed = 1.2f; // m/s, relaxed indoor walking pace
        public string ModeText => transitionKind == EdgeKind.Elevator ? "Indoor + Lift" : transitionKind == EdgeKind.Stairs ? "Indoor + Stairs" : "Indoor";
    }

    /// <summary>
    /// Read-only route preview for the UI. Uses NavigationController.PlanRoute (same graph, options and door end points as the AR view),
    /// so the numbers match the route the AR view will draw. It never changes navigation state.
    /// </summary>
    public class RoutePlanner
    {
        readonly NavigationController nav;

        public RoutePlanner(NavigationController nav) { this.nav = nav; }

        public bool CanPlan => nav != null && nav.Graph != null && nav.aligner != null && nav.aligner.IsAligned && nav.arCamera != null && nav.map != null;

        public RoutePlan Plan(NavNode dest)
        {
            var plan = new RoutePlan { destFloor = dest != null ? dest.floorLevel : 0, startFloor = nav != null ? nav.CurrentFloor : 0 };
            if (!CanPlan || dest == null) return plan;
            Vector3 user = nav.map.WorldToMap(nav.arCamera.transform.position);
            int start = nav.Graph.NearestNode(user, nav.CurrentFloor);
            if (start < 0) return plan;

            // Same planner as the AR view, so the preview also ends at the door (not the room centre).
            var r = nav.PlanRoute(start, dest, out _);
            if (!r.found) return plan;
            plan.found = true;

            float m = 0f;
            if (r.segments.Count > 0 && r.segments[0].mapPoints.Count > 0)
            {
                Vector3 first = r.segments[0].mapPoints[0];
                m += Vector2.Distance(new Vector2(user.x, user.z), new Vector2(first.x, first.z));
            }
            float firstLeg = -1f;
            foreach (var seg in r.segments)
            {
                m += Polyline.Length(seg.mapPoints);
                if (firstLeg < 0f && seg.exitTransition != EdgeKind.Walk) firstLeg = m;
            }
            plan.meters = m;
            plan.firstLegMeters = firstLeg < 0f ? m : firstLeg;

            foreach (var seg in r.segments)
            {
                if (seg.exitTransition == EdgeKind.Walk || seg.nodeIndices.Count == 0) continue;
                plan.transitionKind = seg.exitTransition;
                plan.transitionName = Pretty(nav.Graph.nodes[seg.nodeIndices[seg.nodeIndices.Count - 1]].Label);
                break;
            }
            return plan;
        }

        /// <summary>"Elevator E" → "Lift E" (the design's word).</summary>
        public static string Pretty(string label) => string.IsNullOrEmpty(label) ? label : label.Replace("Elevator", "Lift");
    }

    /// <summary>Splits map labels like "Room 1114 - Classroom" into the parts the design shows.</summary>
    public static class RoomText
    {
        public static (string title, string name) Split(string label)
        {
            if (string.IsNullOrEmpty(label)) return ("", "");
            int i = label.IndexOf(" - ", System.StringComparison.Ordinal);
            return i < 0 ? (label, "") : (label.Substring(0, i), label.Substring(i + 3));
        }

        /// <summary>"Room 1114 — Classroom" (em dash, like the design).</summary>
        public static string Long(string label)
        {
            var (t, n) = Split(label);
            return string.IsNullOrEmpty(n) ? t : $"{t} — {n}";
        }

        /// <summary>"Room 1114 • Classroom".</summary>
        public static string Dot(string label)
        {
            var (t, n) = Split(label);
            return string.IsNullOrEmpty(n) ? t : $"{t} • {n}";
        }

        /// <summary>"Room 1114" → "1114"; anything else unchanged.</summary>
        public static string Short(string label)
        {
            var (t, _) = Split(label);
            return t.StartsWith("Room ") ? t.Substring(5) : t;
        }

        public static List<NavNode> Search(List<NavNode> all, string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return all;
            query = query.Trim();
            return all.FindAll(n => n.Label.IndexOf(query, System.StringComparison.OrdinalIgnoreCase) >= 0
                                 || (n.nodeId != null && n.nodeId.IndexOf(query, System.StringComparison.OrdinalIgnoreCase) >= 0));
        }
    }
}
