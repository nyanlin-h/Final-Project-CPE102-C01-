using System.Collections.Generic;
using KMUTT.ARNav;
using UnityEngine;
using UnityEngine.UIElements;

namespace KMUTT.App
{
    /// <summary>
    /// Figma: set_route_step_1 (not located yet: scan first) and set_route_step_2 (located: pick a destination).
    /// Destinations are the real rooms of the indoor map.
    /// </summary>
    public class RouteScreen : ScreenBase
    {
        VisualElement root, liftChip;
        ScrollView list;
        Label originVerified, empty;
        TextField search;
        string filter = "recent";
        readonly Dictionary<string, VisualElement> filterChips = new();

        protected override void Build()
        {
            root = E("route-root");
            liftChip = E("route-liftonly");
            list = Container.Q<ScrollView>("step2-list").Tidy();
            originVerified = L("origin-verified-label");
            empty = L("step2-empty");
            search = Container.Q<TextField>("dest-search");

            E("route-back").OnTap(App.Back);
            liftChip.OnTap(() =>
            {
                App.StepFree = !App.StepFree;
                SyncLift();
                App.Toast(App.StepFree ? "Lift only: routes avoid stairs." : "Stairs allowed.");
                Refresh();
            });
            E("origin-scan").OnTap(() => App.OpenScan(AppScreen.Route));
            L("origin-rescan").OnTap(() => App.OpenScan(AppScreen.Route));
            E("dest-disabled").OnTap(() => App.Toast("Scan a poster first so the route can start from where you are."));
            L("dest-clear").OnTap(() => search.value = "");
            UiKit.BindPlaceholder(search, L("dest-search-ph"), _ => Refresh());
            E("route-mappicker").OnTap(() => App.Toast("Picking on the campus map arrives with outdoor GPS."));

            foreach (var (key, name) in new[] { ("recent", "filter-recent"), ("popular", "filter-popular"), ("saved", "filter-saved") })
            {
                var chip = E(name);
                filterChips[key] = chip;
                chip.OnTap(() => { filter = key; Refresh(); });
            }
        }

        public override void OnShow()
        {
            bool step2 = App.IsAligned;
            root.EnableInClassList("step1", !step2);
            root.EnableInClassList("step2", step2);
            SyncLift();
            if (step2)
            {
                originVerified.text = OriginText();
                if (filter == "recent" && App.Recent.Count == 0) filter = "popular";
                Refresh();
            }
        }

        void SyncLift() => liftChip.EnableInClassList("lift-chip--on", App.StepFree);

        string OriginText()
        {
            var nav = Nav;
            string spot = "";
            var sign = nav.aligner.LastSign;
            if (sign != null && sign.sign != null && !string.IsNullOrEmpty(sign.sign.label)) spot = $" ({sign.sign.label})";
            return $"{App.buildingLabel} • Fl. {nav.CurrentFloor}{spot}";
        }

        void Refresh()
        {
            foreach (var kv in filterChips) kv.Value.EnableInClassList("chip--on", kv.Key == filter);
            list.Clear();

            var all = App.Destinations();
            string q = search.value ?? "";
            List<NavNode> rows;
            string icon;
            if (q.Trim().Length > 0) { rows = RoomText.Search(all, q); icon = "i-icon-building-dest"; }
            else if (filter == "recent") { rows = ById(App.Recent); icon = "i-icon-recent-clock"; }
            else if (filter == "saved") { rows = ById(App.Saved); icon = "i-icon-saved-heart"; }
            else { rows = all; icon = "i-icon-building-dest"; }

            for (int i = 0; i < rows.Count; i++) list.Add(Row(rows[i], icon, i < rows.Count - 1));

            empty.EnableInClassList("hidden", rows.Count > 0);
            empty.text = all.Count == 0 ? "The indoor map isn't loaded in this scene."
                       : q.Trim().Length > 0 ? $"No room matches \"{q.Trim()}\"."
                       : filter == "recent" ? "Rooms you navigate to will show up here."
                       : "No saved rooms yet. Tap the heart on a room's preview.";
        }

        List<NavNode> ById(List<string> ids)
        {
            var l = new List<NavNode>();
            foreach (var id in ids) { var n = App.FindNode(id); if (n != null) l.Add(n); }
            return l;
        }

        VisualElement Row(NavNode node, string icon, bool divider)
        {
            var row = UiKit.Box("suggestion", "tap");
            var ic = UiKit.Box("row", "center"); ic.style.width = 20; ic.style.height = 20;
            ic.Add(UiKit.Box(icon));
            row.Add(ic);
            var text = UiKit.Box("grow", "col"); text.style.marginLeft = 12;
            text.Add(UiKit.Text(RoomText.Long(node.Label), "w700 ellipsis", 13));
            var plan = App.Planner.Plan(node);
            string dist = plan.found ? $"{plan.meters:0} m • " : "";
            var meta = UiKit.Text($"{dist}{App.buildingLabel} Building, Floor {node.floorLevel}", "w400 ellipsis", 10.5f);
            meta.style.color = new Color(0.573f, 0.541f, 0.620f); meta.style.marginTop = 4;
            text.Add(meta);
            row.Add(text);
            if (divider) row.Add(UiKit.Box("suggestion__divider"));
            row.OnTap(() => App.OpenPreview(node));
            return row;
        }
    }

    /// <summary>Figma: unified_route_room_preview. Real route numbers once located; backend facts only when known.</summary>
    public class PreviewScreen : ScreenBase
    {
        NavNode dest;
        VisualElement stepFree, facilities, schedule, access, occupancy, floorA, floorB, heart;
        Label title, subtitle, location, minutes, distance, startLabel;

        protected override void Build()
        {
            stepFree = E("preview-stepfree"); facilities = E("preview-facilities"); schedule = E("preview-schedule");
            access = E("preview-access"); occupancy = E("preview-occupancy");
            floorA = E("floor-a"); floorB = E("floor-b");
            title = L("preview-title"); subtitle = L("preview-subtitle"); location = L("preview-location");
            minutes = L("preview-minutes"); distance = L("preview-distance"); startLabel = L("preview-start-label");

            E("preview-back").OnTap(App.Back);
            UiKit.BindSwitch(stepFree, () => App.StepFree, v => { App.StepFree = v; Refresh(); });
            E("preview-2d").OnTap(() => App.Toast("The 2D floor plan view comes in a later update."));
            E("preview-start").OnTap(() =>
            {
                if (!App.IsAligned) { App.OpenScan(AppScreen.Preview); return; }
                App.StartNavigation(dest);
            });
            floorA.OnTap(() => Floor(true));
            floorB.OnTap(() => Floor(false));

            // Save / unsave, next to the title (not in the Figma frame; needed for "Saved Rooms").
            heart = UiKit.Box("tap");
            heart.style.position = Position.Absolute; heart.style.right = 0; heart.style.top = 44;
            heart.style.width = 32; heart.style.height = 32; heart.style.alignItems = Align.Center; heart.style.justifyContent = Justify.Center;
            heart.Add(UiKit.Box("i-icon-saved-heart"));
            heart.OnTap(() =>
            {
                App.ToggleSaved(dest.nodeId);
                SyncHeart();
                App.Toast(App.IsSaved(dest.nodeId) ? "Saved to your rooms." : "Removed from saved rooms.");
            });
            title.parent.Add(heart);
            title.style.marginRight = 36;
        }

        public void SetDestination(NavNode node) => dest = node;

        public override void OnShow() => Refresh();

        void SyncHeart() => heart.style.opacity = dest != null && App.IsSaved(dest.nodeId) ? 1f : 0.35f;

        void Floor(bool a)
        {
            floorA.EnableInClassList("floor-pill--on", a);
            floorB.EnableInClassList("floor-pill--on", !a);
        }

        void Refresh()
        {
            if (dest == null) return;
            UiKit.SetSwitch(stepFree, App.StepFree);
            SyncHeart();

            int destFloor = dest.floorLevel;
            int other = Nav != null && Nav.CurrentFloor != destFloor ? Nav.CurrentFloor : (destFloor == 11 ? 10 : 11);
            L("floor-a-label").text = $"Fl. {destFloor}";
            L("floor-b-label").text = $"Fl. {other}";
            Floor(true);

            title.text = RoomText.Long(dest.Label);
            subtitle.text = "Computer Engineering Dept.";
            location.text = App.FloorText(destFloor);

            var plan = App.Planner.Plan(dest);
            if (plan.found)
            {
                minutes.text = $"{plan.Minutes} min";
                distance.text = $"{plan.meters:0} m • {plan.ModeText}";
                startLabel.text = $"Start AR Nav ({plan.meters:0} m)";
            }
            else if (App.IsAligned)
            {
                minutes.text = "—";
                distance.text = App.StepFree ? "No step-free route" : "No route found";
                startLabel.text = "Start AR Nav";
            }
            else
            {
                minutes.text = "—";
                distance.text = "Scan a poster to measure";
                startLabel.text = "Scan & Start AR Nav";
            }

            var info = App.roomInfo?.Get(dest.nodeId);
            access.Show(info?.access != null);
            if (info?.access != null) L("preview-access-label").text = info.access;
            occupancy.Show(info?.occupancy != null);
            if (info?.occupancy != null) L("preview-occupancy-label").text = info.occupancy;
            schedule.Show(info?.scheduleNow != null);
            if (info?.scheduleNow != null) { L("schedule-now").text = info.scheduleNow; L("schedule-next").text = info.scheduleNext ?? ""; }

            facilities.Clear();
            facilities.Show(info?.facilities != null);
            if (info?.facilities != null)
            {
                for (int i = 0; i < info.facilities.Length; i++)
                {
                    var (icon, label) = info.facilities[i];
                    var tile = UiKit.Box("facility");
                    if (i > 0) tile.style.marginLeft = 8;
                    var ic = UiKit.Box("row", "center"); ic.style.width = 18; ic.style.height = 18; ic.Add(UiKit.Box(icon));
                    tile.Add(ic);
                    var l = UiKit.Text(label, "w600", 9.5f); l.style.marginTop = 5; tile.Add(l);
                    facilities.Add(tile);
                }
            }
        }
    }
}
