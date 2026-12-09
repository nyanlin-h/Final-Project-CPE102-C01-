using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.UIElements.Experimental;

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

        // ---- drawer ----
        const float PeekHeight = 224f;      // closed: the Figma sheet height
        const float DragStartPx = 8f;       // finger travel before a press becomes a drag (taps still work)
        const float FlingSpeed = 600f;      // panel units per second that count as a flick
        const int SnapMs = 230;

        VisualElement sheet, scrim, recs, recsList;
        float closedY = 296f;               // translate when closed (sheet height − peek), updated from layout
        float y;                            // current translate
        bool open, pressed, dragging, swallowClick;
        int pointerId = -1, snapGen;
        float pressPointerY, pressSheetY, lastY, lastTime, velocity;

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

            BuildDrawer();
        }

        public override void OnShow() => RefreshRecommended();   // the drawer keeps its state, so Back from a room preview lands on the open list

        void Select(string f)
        {
            foreach (var c in chips) c.EnableInClassList("map-chip--on", (string)c.userData == f);
        }

        void RefreshRecommended()
        {
            recsList.Clear();
            foreach (var (id, title, meta) in SampleCampusData.Recommended)
            {
                var node = id != null ? App.FindNode(id) : null;
                if (node != null)
                    recsList.Add(UiKit.PlaceRow(RoomText.Long(node.Label), meta, () => App.OpenPreview(node)));
                else
                    recsList.Add(UiKit.PlaceRow(title, meta, () => App.Toast($"{title} isn't on the indoor map yet."), chip: null));
            }
        }

        // ---------- drawer: drag, flick or tap the handle ----------

        void BuildDrawer()
        {
            sheet = E("explore-sheet");
            scrim = E("explore-scrim");
            recs = E("explore-recs");
            recsList = E("explore-recs-list");

            sheet.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                closedY = Mathf.Max(0f, sheet.resolvedStyle.height - PeekHeight);
                if (!pressed) SetY(open ? 0f : closedY);
            });
            E("explore-sheet-handle").OnTap(() => SetOpen(!open));
            scrim.OnTap(() => SetOpen(false));

            sheet.RegisterCallback<PointerDownEvent>(OnDown);
            sheet.RegisterCallback<PointerMoveEvent>(OnMove);
            sheet.RegisterCallback<PointerUpEvent>(e => OnRelease(e.pointerId));
            sheet.RegisterCallback<PointerCancelEvent>(e => OnRelease(e.pointerId));
            sheet.RegisterCallback<PointerCaptureOutEvent>(_ => OnRelease(pointerId));
            // A drag that ends over a card must not also tap the card: stop the click on its way down to it.
            sheet.RegisterCallback<ClickEvent>(e =>
            {
                if (!swallowClick) return;
                swallowClick = false;
                e.StopPropagation();
            }, TrickleDown.TrickleDown);

            SetY(closedY);
        }

        void OnDown(PointerDownEvent e)
        {
            if (pressed) return;
            pressed = true; dragging = false; swallowClick = false;
            pointerId = e.pointerId;
            pressPointerY = lastY = e.position.y;
            pressSheetY = y;
            lastTime = Time.unscaledTime;
            velocity = 0f;
            snapGen++;   // grab the sheet mid-animation
        }

        void OnMove(PointerMoveEvent e)
        {
            if (!pressed || e.pointerId != pointerId) return;
            float dy = e.position.y - pressPointerY;
            if (!dragging)
            {
                if (Mathf.Abs(dy) < DragStartPx) return;
                dragging = true;
                sheet.CapturePointer(pointerId);
            }
            float now = Time.unscaledTime, dt = now - lastTime;
            if (dt > 0.0001f) velocity = Mathf.Lerp(velocity, (e.position.y - lastY) / dt, 0.6f);
            lastY = e.position.y; lastTime = now;

            float target = pressSheetY + dy;
            if (target < 0f) target *= 0.3f;                                   // rubber band past fully open
            else if (target > closedY) target = closedY + (target - closedY) * 0.3f;
            SetY(target);
        }

        void OnRelease(int id)
        {
            if (!pressed || id != pointerId) return;
            pressed = false;
            if (sheet.HasPointerCapture(pointerId)) sheet.ReleasePointer(pointerId);
            if (!dragging) { SetY(open ? 0f : closedY); return; }   // was a tap: the tap handlers decide
            dragging = false;
            swallowClick = true;
            sheet.schedule.Execute(() => swallowClick = false).StartingIn(50);

            bool toOpen = Mathf.Abs(velocity) > FlingSpeed ? velocity < 0f : y < closedY * 0.5f;
            SetOpen(toOpen);
        }

        void SetOpen(bool value, bool animate = true)
        {
            open = value;
            if (scrim != null) scrim.pickingMode = open ? PickingMode.Position : PickingMode.Ignore;
            float to = open ? 0f : closedY;
            int g = ++snapGen;
            if (!animate || sheet == null) { SetY(to); return; }
            float from = y;
            sheet.experimental.animation.Start(0f, 1f, SnapMs, (_, t) =>
            {
                if (g == snapGen) SetY(Mathf.Lerp(from, to, t));
            }).Ease(Easing.OutCubic);
        }

        void SetY(float value)
        {
            y = value;
            if (sheet == null) return;
            sheet.style.translate = new Translate(0, y);
            float progress = closedY > 0f ? Mathf.Clamp01(1f - y / closedY) : 0f;
            scrim.style.opacity = progress;
            recs.style.opacity = progress;
            recs.style.visibility = progress > 0.02f ? Visibility.Visible : Visibility.Hidden;   // no taps on the hidden list behind the tab bar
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
                savedList.Add(UiKit.PlaceRow(RoomText.Long(node.Label), $"{App.buildingLabel} • Fl. {node.floorLevel}", () => App.OpenPreview(node)));
                count++;
            }
            foreach (var (title, meta) in SampleCampusData.SavedOutdoor)
            {
                if (count >= 3) break;
                savedList.Add(UiKit.PlaceRow(title, meta, () => App.Toast($"{title} isn't on the indoor map yet.")));
                count++;
            }
            savedTitle.text = $"Saved Rooms ({count})";
        }
    }
}
