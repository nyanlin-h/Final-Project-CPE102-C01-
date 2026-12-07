using UnityEngine;
using UnityEngine.UIElements;

namespace KMUTT.App
{
    /// <summary>Figma: welcome_role_selection.</summary>
    public class WelcomeScreen : ScreenBase
    {
        VisualElement student, guest, chevStudent, chevGuest;
        Label continueLabel;
        bool isStudent = true;

        protected override void Build()
        {
            student = E("role-student"); guest = E("role-guest");
            chevStudent = E("chevron-student"); chevGuest = E("chevron-guest");
            continueLabel = L("continue-label");

            student.OnTap(() => Select(true));
            guest.OnTap(() => Select(false));
            E("continue").OnTap(() =>
            {
                App.Role = isStudent ? "student" : "visitor";
                if (isStudent) App.Toast("Sample sign-in: KMUTT SSO isn't connected yet.");
                App.Go(AppScreen.Hub, clearHistory: true);
            });
            L("guest-link").OnTap(() => { App.Role = "visitor"; App.Go(AppScreen.Hub, clearHistory: true); });
        }

        public override void OnShow() => Select(App.Role != "visitor");

        void Select(bool s)
        {
            isStudent = s;
            student.EnableInClassList("role-card--on", s);
            guest.EnableInClassList("role-card--on", !s);
            Swap(chevStudent, s); Swap(chevGuest, !s);
            continueLabel.text = s ? "Continue with KMUTT SSO" : "Continue as Visitor";
        }

        static void Swap(VisualElement chevron, bool on)
        {
            chevron.EnableInClassList("i-icon-chevron-orange", on);
            chevron.EnableInClassList("i-icon-chevron-grey", !on);
        }
    }

    /// <summary>Figma: campus_hub. Events are sample data (SampleCampusData).</summary>
    public class HubScreen : ScreenBase
    {
        ScrollView list;
        string filter = "All", query = "";
        readonly System.Collections.Generic.List<VisualElement> chips = new();

        protected override void Build()
        {
            list = Container.Q<ScrollView>("hub-events").Tidy();
            var filters = Container.Q<ScrollView>("hub-filters").Tidy();
            foreach (var f in SampleCampusData.HubFilters)
            {
                var chip = UiKit.Box("chip-dark", "tap");
                chip.style.marginRight = 8;
                chip.Add(new Label(f));
                chip.userData = f;
                chip.OnTap(() => { filter = f; Refresh(); });
                chips.Add(chip);
                filters.Add(chip);
            }
            UiKit.BindPlaceholder(Container.Q<TextField>("hub-search"), L("hub-search-ph"), v => { query = v ?? ""; Refresh(); });
            E("hub-filter").OnTap(() => App.Toast("More filters arrive with the events API."));
            E("hub-featured").OnTap(() => App.Toast("Open House details arrive with the events API."));
            Refresh();
        }

        void Refresh()
        {
            foreach (var c in chips) c.EnableInClassList("chip-dark--on", (string)c.userData == filter);
            list.Clear();
            foreach (var ev in SampleCampusData.Events)
            {
                if (filter != "All" && ev.category != filter) continue;
                if (query.Length > 0 && ev.title.IndexOf(query, System.StringComparison.OrdinalIgnoreCase) < 0
                                     && ev.building.IndexOf(query, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                list.Add(Card(ev));
            }
            if (list.childCount == 0)
            {
                var none = UiKit.Text("No events match.", "w500 c-muted", 12);
                none.style.alignSelf = Align.Center; none.style.marginTop = 30;
                list.Add(none);
            }
        }

        VisualElement Card(EventItem ev)
        {
            var card = UiKit.Box("event-card");

            var tags = UiKit.Box("row");
            var where = UiKit.Box("tag"); where.style.backgroundColor = Hex("#F0EDF7");
            var bIcon = UiKit.Box("i-icon-building"); where.Add(bIcon);
            var wl = new Label($"{ev.building} • {ev.floor}"); wl.style.color = Hex("#635082"); wl.style.marginLeft = 4; where.Add(wl);
            tags.Add(where);
            var acc = UiKit.Box("tag"); acc.style.backgroundColor = Hex(ev.accessBg); acc.style.marginLeft = 6;
            var al = new Label(ev.access); al.style.color = Hex(ev.accessInk); acc.Add(al);
            tags.Add(acc);
            card.Add(tags);

            var text = UiKit.Box("col");
            text.Add(UiKit.Text(ev.title, "w700 ellipsis", 13.5f));
            var meta = UiKit.Text(ev.when, "w400", 10.5f); meta.style.color = Hex("#80798C"); meta.style.marginTop = 3;
            text.Add(meta);
            card.Add(text);

            var btn = UiKit.Box("nav-ar-btn", "grad", "tap");
            btn.Add(UiKit.Box("i-icon-ar-nav-small"));
            var bl = UiKit.Text("Navigate with AR", "w600 c-white", 11.5f); bl.style.marginLeft = 6; btn.Add(bl);
            btn.OnTap(() =>
            {
                if (ev.nodeId != null && App.FindNode(ev.nodeId) != null) App.OpenPreview(ev.nodeId);
                else App.Toast($"{ev.building} isn't on the indoor map yet. Only CB4 / S2 floors 10–11 are mapped.");
            });
            card.Add(btn);
            return card;
        }

        static Color Hex(string h) => ColorUtility.TryParseHtmlString(h, out var c) ? c : Color.magenta;
    }

    /// <summary>Figma: explore_map_home. The map is the designer's example picture; outdoor GPS isn't built yet.</summary>
    public class ExploreScreen : ScreenBase
    {
        readonly System.Collections.Generic.List<VisualElement> chips = new();

        protected override void Build()
        {
            var filters = Container.Q<ScrollView>("explore-filters").Tidy();
            foreach (var f in SampleCampusData.MapFilters)
            {
                var chip = UiKit.Box("map-chip", "tap");
                chip.Add(new Label(f));
                chip.userData = f;
                chip.OnTap(() => Select(f));
                chips.Add(chip);
                filters.Add(chip);
            }
            Select("All");

            E("explore-search").OnTap(() => App.OpenArNav());
            E("explore-scan").OnTap(() => App.OpenScan(AppScreen.Route));
            E("explore-banner").OnTap(() => App.Go(AppScreen.Hub, clearHistory: true));
            E("quick-lx").OnTap(() => App.Toast("Outdoor routes to LX arrive with campus GPS. Indoor AR covers CB4 / S2 floors 10–11."));
            E("quick-library").OnTap(() => App.Toast("Outdoor routes to the Library arrive with campus GPS."));
        }

        void Select(string f)
        {
            foreach (var c in chips) c.EnableInClassList("map-chip--on", (string)c.userData == f);
        }
    }

    /// <summary>Figma: account_campus_pass. The pass is the designer's sample card.</summary>
    public class AccountScreen : ScreenBase
    {
        VisualElement savedList, stepFree;
        Label savedTitle, roleLabel, passTag;

        protected override void Build()
        {
            savedList = E("saved-list");
            savedTitle = L("saved-title");
            roleLabel = L("role-label");
            passTag = L("pass-tag");
            stepFree = E("toggle-stepfree");

            UiKit.BindSwitch(stepFree, () => App.StepFree, v => App.StepFree = v);
            UiKit.BindSwitch(E("toggle-startrail"), () => App.StarTrail, v =>
            {
                App.StarTrail = v;
                App.Toast("Saved. The star-trail look for the AR path comes in a later update.");
            });
            E("role-selector").OnTap(() =>
            {
                App.Role = App.Role == "visitor" ? "student" : "visitor";
                RefreshRole();
            });
            E("account-settings").OnTap(() => App.Toast("Settings arrive with sign-in."));
            L("saved-edit").OnTap(() => App.Toast("Tap the heart on a room's preview to save or remove it."));
        }

        public override void OnShow()
        {
            UiKit.SetSwitch(stepFree, App.StepFree);
            RefreshRole();
            RefreshSaved();
        }

        void RefreshRole()
        {
            bool visitor = App.Role == "visitor";
            roleLabel.text = visitor ? "Visitor" : "Student";
            passTag.text = visitor ? "VISITOR PASS" : "VERIFIED STUDENT";
        }

        void RefreshSaved()
        {
            savedList.Clear();
            int count = 0;
            foreach (var id in App.Saved)
            {
                var node = App.FindNode(id);
                if (node == null) continue;
                savedList.Add(Row(RoomText.Long(node.Label), $"{App.buildingLabel} • Fl. {node.floorLevel}", () => App.OpenPreview(node)));
                count++;
            }
            foreach (var (title, meta) in SampleCampusData.SavedOutdoor)
            {
                if (count >= 3) break;
                savedList.Add(Row(title, meta, () => App.Toast($"{title} isn't on the indoor map yet.")));
                count++;
            }
            savedTitle.text = $"Saved Rooms ({count})";
        }

        VisualElement Row(string title, string meta, System.Action open)
        {
            var row = UiKit.Box("saved-row", "tap");
            var pin = UiKit.Box("saved-pin"); pin.Add(UiKit.Box("i-icon-saved-pin")); row.Add(pin);
            var text = UiKit.Box("grow", "col"); text.style.marginLeft = 10;
            text.Add(UiKit.Text(title, "w700 ellipsis", 12.5f));
            var m = UiKit.Text(meta, "w400 c-muted", 10.5f); m.style.marginTop = 3; text.Add(m);
            row.Add(text);
            var chip = UiKit.Box("ar-chip");
            chip.Add(UiKit.Text("AR →", "w700 c-orange", 10.5f));
            row.Add(chip);
            row.OnTap(open);
            return row;
        }
    }
}
