using System.Collections.Generic;
using KMUTT.ARNav;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.XR.ARFoundation;

namespace KMUTT.App
{
    /// <summary>
    /// Figma: ar_localization. The camera view is the live AR camera; MapAligner does the poster detection.
    /// When the map locks (poster scan or manual pick) it returns to <see cref="ReturnTo"/>.
    /// </summary>
    public class LocalizeScreen : ScreenBase
    {
        public AppScreen ReturnTo = AppScreen.Route;
        /// <summary>Optional "Detecting: ..." text for this visit, e.g. which floor's poster to scan after a lift ride.</summary>
        public string Hint;

        VisualElement halo, laser, manualSheet;
        ScrollView manualList;
        Label status, detect;
        IVisualElementScheduledItem pulse, sweep;
        bool pulseBig, sweepDown, locked;
        MapAligner subscribed;

        protected override void Build()
        {
            halo = E("radar-halo"); laser = E("laser"); manualSheet = E("manual-sheet");
            manualList = Container.Q<ScrollView>("manual-list").Tidy();
            status = L("localize-status"); detect = L("localize-detect");

            E("localize-close").OnTap(() => App.Go(ReturnTo == AppScreen.ArNav ? AppScreen.ArNav : AppScreen.Route, remember: false));
            E("localize-flash").OnTap(() => App.Toast("The flashlight can't be used while the AR camera is running."));
            E("mode-indoor").OnTap(() => App.Toast("Point the camera at a KMUTT calibration poster, about 1–2 m away."));
            E("mode-outdoor").OnTap(() => App.Toast("Outdoor GPS mode isn't built yet. Indoor posters work now."));
            L("localize-manual").OnTap(OpenManual);
            L("manual-close").OnTap(() => manualSheet.AddToClassList("hidden"));

            pulse = halo.schedule.Execute(() =>
            {
                pulseBig = !pulseBig;
                halo.style.scale = new Scale(Vector2.one * (pulseBig ? 1.35f : 0.8f));
                halo.style.opacity = pulseBig ? 0.35f : 1f;
            }).Every(900);
            sweep = laser.schedule.Execute(() =>
            {
                sweepDown = !sweepDown;
                laser.style.translate = new Translate(0, sweepDown ? 62 : -62);
            }).Every(1400);
            pulse.Pause(); sweep.Pause();
        }

        public override void OnShow()
        {
            locked = false;
            manualSheet.AddToClassList("hidden");
            status.text = "Calibrating Indoor Position...";
            detect.text = string.IsNullOrEmpty(Hint) ? "Detecting: point at a KMUTT poster" : Hint;
            pulse.Resume(); sweep.Resume();

            var aligner = Nav != null ? Nav.aligner : null;
            if (aligner != null && subscribed != aligner)
            {
                Unbind();
                aligner.Aligned += OnAligned;
                aligner.CalibrationProgress += OnProgress;
                aligner.SignRecognized += OnSign;
                subscribed = aligner;
            }
            if (aligner == null) status.text = "AR navigation isn't set up in this scene";
        }

        public override void OnHide() { pulse.Pause(); sweep.Pause(); }

        public override void Unbind()
        {
            if (subscribed == null) return;
            subscribed.Aligned -= OnAligned;
            subscribed.CalibrationProgress -= OnProgress;
            subscribed.SignRecognized -= OnSign;
            subscribed = null;
        }

        bool Visible => App.Current == AppScreen.Localize;

        void OnProgress(float p)
        {
            if (!Visible || locked) return;
            status.text = $"Calibrating Indoor Position... {Mathf.RoundToInt(p * 100)}%";
        }

        void OnSign(CalibrationTarget t)
        {
            if (!Visible || locked || t == null) return;
            // MapAligner announces a poster once its samples are averaged. If the map was already in the right place
            // it skips the correction and Aligned never fires, so treat the announcement as the lock.
            if (subscribed != null && subscribed.IsAligned) { OnAligned(t.floorLevel); return; }
            string name = t.sign != null && !string.IsNullOrEmpty(t.sign.label) ? t.sign.label : t.referenceImageName;
            detect.text = $"Detecting: {name} • Fl. {t.floorLevel}...";
        }

        void OnAligned(int floor)
        {
            if (!Visible || locked) return;
            locked = true;
            status.text = $"Position locked • Floor {floor}";
            detect.text = $"✓ {App.buildingLabel} • Fl. {floor}";
            manualSheet.AddToClassList("hidden");
            Container.schedule.Execute(() =>
            {
                if (App.Current != AppScreen.Localize) return;
                App.Go(ReturnTo, remember: false);
            }).StartingIn(700);
        }

        void OpenManual()
        {
            manualList.Clear();
            var nodes = App.TransitionNodes();
            if (nodes.Count == 0 || Nav.aligner == null)
            {
                App.Toast("The indoor map isn't loaded in this scene.");
                return;
            }
            foreach (var n in nodes)
            {
                var row = UiKit.Box("manual-row", "tap");
                row.Add(UiKit.Text($"Floor {n.floorLevel}", "w700 c-white", 12));
                var l = UiKit.Text(RoutePlanner.Pretty(n.Label), "grow w500", 12);
                l.style.color = new Color(1, 1, 1, 0.8f); l.style.marginLeft = 12;
                row.Add(l);
                row.Add(UiKit.Text("›", "w400 c-white", 18));
                var node = n;
                row.OnTap(() => Nav.aligner.AlignStandingOnNode(node));
                manualList.Add(row);
            }
            manualSheet.RemoveFromClassList("hidden");
        }
    }

    /// <summary>
    /// Figma: active_indoor_ar, ar_elevator_transition, ar_destination_reached.
    /// Driven by NavigationController events; the 3D path itself is drawn by the map team's ARPathVisualizer.
    /// </summary>
    public class ArNavScreen : ScreenBase
    {
        VisualElement root, pillVia, stepDone, marks, trackingDot;
        Label title, floor, instruction, tag, left, eta, trackingLabel, star, liftTitle, liftBody, liftScanLabel, arrivedTitle, arrivedContext;
        NavigationController subscribed;
        IVisualElementScheduledItem tick;

        RoutePlan plan;
        float totalMeters = -1f, lastRemaining = -1f;
        string arrivedSide = ""; // "on your left"... from the map's arrival sentence, for rooms that end at the door
        // From the map's "Take the elevator up to floor 11, then scan the floor 11 poster" (said when the lift/stairs is reached).
        int liftTo = int.MinValue; bool liftIsStairs; string liftDir = "";
        bool passedLift;           // the lift/stairs part of the route is done (or under way)
        float secondLegMeters = -1f; // longest remaining distance seen after the lift, for the stepper
        readonly List<(float at, Label label)> milestones = new();
        const float TrackWidth = 291f, TrackLeft = 8f;

        protected override void Build()
        {
            root = E("arnav-root");
            pillVia = E("pill-via"); stepDone = E("stepper-done"); marks = E("stepper-marks"); trackingDot = E("pill-tracking-dot");
            title = L("arnav-title"); floor = L("arnav-floor"); instruction = L("arnav-instruction"); tag = L("arnav-tag");
            left = L("arnav-left"); eta = L("arnav-eta"); trackingLabel = L("pill-tracking-label"); star = L("stepper-star");
            liftTitle = L("lift-title"); liftBody = L("lift-body"); liftScanLabel = L("lift-scan-label");
            arrivedTitle = L("arrived-title"); arrivedContext = L("arrived-context");

            E("arnav-back").OnTap(() =>
            {
                if (Nav != null && Nav.State == NavState.Arrived) { App.EndNavigation(AppScreen.Hub); return; }
                App.EndNavigation(AppScreen.Route);
            });
            E("arnav-end").OnTap(() => { App.EndNavigation(AppScreen.Route); App.Toast("Navigation ended."); });
            E("arrived-finish").OnTap(() => App.EndNavigation(AppScreen.Hub));
            E("lift-scan").OnTap(() => App.OpenScan(AppScreen.ArNav, $"Detecting: point at the Floor {LiftTargetFloor} poster"));

            tick = Container.schedule.Execute(Tick).Every(500);
            tick.Pause();
        }

        public override void OnShow()
        {
            if (Nav == null) { App.Toast("Navigation isn't set up in this scene."); return; }
            if (subscribed != Nav)
            {
                Unbind();
                Nav.onStateChanged.AddListener(OnState);
                Nav.onDistanceRemaining.AddListener(OnDistance);
                Nav.onInstruction.AddListener(OnInstruction);
                subscribed = Nav;
            }
            var dest = Nav.Destination;
            if (dest != null && (plan == null || totalMeters < 0 || title.text != RoomText.Dot(dest.Label)))
            {
                plan = App.Planner.Plan(dest);
                totalMeters = plan.found ? plan.meters : -1f;
                lastRemaining = totalMeters;
                ResetLift();
                BuildStepper(dest);
            }
            if (dest != null)
            {
                title.text = RoomText.Dot(dest.Label);
                arrivedTitle.text = RoomText.Long(dest.Label);
                SetArrivedContext(dest);
            }
            pillVia.Show(plan != null && plan.transitionName != null);
            if (plan?.transitionName != null) L("pill-via-label").text = $"via {plan.transitionName}";
            OnState(Nav.State);
            if (lastRemaining >= 0) OnDistance(lastRemaining);
            tick.Resume();
            Tick();
        }

        public override void OnHide() => tick.Pause();

        public override void Unbind()
        {
            if (subscribed == null) return;
            subscribed.onStateChanged.RemoveListener(OnState);
            subscribed.onDistanceRemaining.RemoveListener(OnDistance);
            subscribed.onInstruction.RemoveListener(OnInstruction);
            subscribed = null;
            plan = null;
        }

        void OnState(NavState s)
        {
            if (s == NavState.Idle) { plan = null; arrivedSide = ""; ResetLift(); } // the next route gets a fresh stepper
            if (s == NavState.FloorTransition) passedLift = true;
            if (App.Current != AppScreen.ArNav) return;
            string mode = s switch
            {
                NavState.FloorTransition => "mode-lift",
                NavState.Arrived => "mode-arrived",
                _ => "mode-nav",
            };
            root.EnableInClassList("mode-nav", mode == "mode-nav");
            root.EnableInClassList("mode-lift", mode == "mode-lift");
            root.EnableInClassList("mode-arrived", mode == "mode-arrived");
            floor.text = $"F{Nav.CurrentFloor}";
            L("arnav-back-glyph").text = s == NavState.Arrived ? "✕" : "←";

            switch (s)
            {
                case NavState.FloorTransition:
                    UpdateLiftCard();
                    if (HasLiftStep) SetProgress(milestones[1].at); // the star waits at the lift, like the design
                    break;
                case NavState.NeedsCalibration:
                    App.OpenScan(AppScreen.ArNav);
                    break;
                case NavState.NoRoute:
                    App.Toast(App.StepFree ? "No step-free route from here. Try allowing stairs." : "No route from here to that room.");
                    App.EndNavigation(AppScreen.Route);
                    break;
                case NavState.Arrived:
                    SetProgress(1f);
                    break;
            }
        }

        void OnDistance(float remaining)
        {
            lastRemaining = remaining;
            if (totalMeters < remaining) totalMeters = remaining;
            if (App.Current != AppScreen.ArNav) return;
            left.text = $"{remaining:0} m left";
            int secs = Mathf.CeilToInt(remaining / RoutePlan.WalkSpeed);
            eta.text = secs >= 90 ? $" • ~{Mathf.CeilToInt(secs / 60f)} min" : $" • ~{Mathf.Max(1, secs)} s";
            if (Nav.Destination != null) tag.text = $"{RoomText.Short(Nav.Destination.Label)}{NameSuffix(Nav.Destination.Label)} ({remaining:0} m)";
            SetProgress(RouteProgress(remaining));
        }

        bool HasLiftStep => plan != null && plan.transitionName != null && milestones.Count >= 4;

        /// <summary>
        /// Stepper position. Milestones are evenly spaced (start, lift, next floor, room), so each walk fills its own part:
        /// the first floor's walk runs from the start to the lift, the second from the next floor to the room.
        /// </summary>
        float RouteProgress(float remaining)
        {
            if (!HasLiftStep) return totalMeters > 0 ? 1f - remaining / totalMeters : 0f;
            if (Nav.State == NavState.FloorTransition) return milestones[1].at;
            bool onNextFloor = passedLift || (plan.startFloor != plan.destFloor && Nav.CurrentFloor == plan.destFloor);
            if (!onNextFloor)
            {
                float after = Mathf.Max(0f, plan.meters - plan.firstLegMeters);
                float legLeft = Mathf.Max(0f, remaining - after);
                return milestones[1].at * Mathf.Clamp01(1f - legLeft / Mathf.Max(0.01f, plan.firstLegMeters));
            }
            if (secondLegMeters < remaining) secondLegMeters = remaining;
            float atFloor = milestones[2].at;
            return atFloor + (1f - atFloor) * (secondLegMeters > 0 ? 1f - remaining / secondLegMeters : 0f);
        }

        void ResetLift()
        {
            liftTo = int.MinValue; liftIsStairs = false; liftDir = "";
            passedLift = false; secondLegMeters = -1f;
        }

        int LiftTargetFloor => liftTo != int.MinValue ? liftTo
            : Nav != null && Nav.Destination != null ? Nav.Destination.floorLevel : Nav != null ? Nav.CurrentFloor : 0;

        /// <summary>Figma ar_elevator_transition card. Posters are what the app scans, so the button says "Poster" (the design says "Sign").</summary>
        void UpdateLiftCard()
        {
            bool stairs = liftTo != int.MinValue ? liftIsStairs : plan != null && plan.transitionKind == EdgeKind.Stairs;
            int to = LiftTargetFloor;
            string via = plan?.transitionName ?? (stairs ? "the stairs" : "the lift");
            string dir = liftDir.Length > 0 ? liftDir + " " : "";
            liftTitle.text = $"Reached {via} (Floor {Nav.CurrentFloor})";
            liftBody.text = $"Take the {(stairs ? "stairs" : "lift")} {dir}to Floor {to}, then scan the Floor {to} poster to continue.";
            liftScanLabel.text = $"Scan Floor {to} Poster →";
        }

        /// <summary>
        /// Rooms with doors end in the corridor, and the map says "You have arrived. Room 1114 - Classroom is on your left".
        /// Keep the side so the arrived card can say which way the door is.
        /// </summary>
        void OnInstruction(string msg)
        {
            if (msg == null) return;
            // Said right after the state turns FloorTransition: it names the real next floor (the route may have more than one).
            var lift = System.Text.RegularExpressions.Regex.Match(msg, @"^Take the (elevator|stairs) (up|down) to floor (-?\d+)");
            if (lift.Success)
            {
                liftIsStairs = lift.Groups[1].Value == "stairs";
                liftDir = lift.Groups[2].Value;
                liftTo = int.Parse(lift.Groups[3].Value);
                if (App.Current == AppScreen.ArNav && Nav.State == NavState.FloorTransition) UpdateLiftCard();
                return;
            }
            if (!msg.StartsWith("You have arrived. ")) return;
            foreach (var side in new[] { "on your left", "on your right", "ahead of you", "behind you" })
                if (msg.EndsWith(" " + side)) { arrivedSide = side; break; }
            if (Nav.Destination != null) SetArrivedContext(Nav.Destination);
        }

        void SetArrivedContext(NavNode dest)
        {
            arrivedContext.text = $"{App.buildingLabel} • Floor {dest.floorLevel}"
                + (string.IsNullOrEmpty(arrivedSide) ? "" : $" • {char.ToUpper(arrivedSide[0])}{arrivedSide.Substring(1)}");
        }

        static string NameSuffix(string label)
        {
            var (_, name) = RoomText.Split(label);
            return string.IsNullOrEmpty(name) ? "" : $" • {name}";
        }

        void Tick()
        {
            if (Nav == null) return;
            if (Nav.State == NavState.Navigating)
            {
                string next = Nav.NextManeuver();
                // the map's text says "Go straight 0 m to the lift" when you're already there
                if (next.StartsWith("Go straight 0 m to the ")) next = "You're at the " + next.Substring("Go straight 0 m to the ".Length);
                // the design's shorter wording: "Turn right in 12 m"
                var m = System.Text.RegularExpressions.Regex.Match(next, @"^Go straight (\d+) m, then turn (left|right)$");
                if (m.Success) next = $"Turn {m.Groups[2].Value} in {m.Groups[1].Value} m";
                instruction.text = string.IsNullOrEmpty(next) ? "Follow the star trail" : $"Follow the star trail • {next}";
            }
            bool stable = ARSession.state == ARSessionState.SessionTracking;
            trackingLabel.text = stable ? "tracking stable" : ARSession.state == ARSessionState.SessionInitializing ? "starting AR..." : "tracking limited";
            trackingDot.style.opacity = stable ? 1f : 0.35f;
        }


        /// <summary>Milestones: start floor, the lift/stairs, the destination floor, the room (like the design).</summary>
        void BuildStepper(NavNode dest)
        {
            marks.Clear();
            milestones.Clear();
            var names = new List<string>();
            int startFloor = plan != null ? plan.startFloor : Nav.CurrentFloor;
            names.Add($"Fl. {startFloor}");
            if (plan != null && plan.transitionName != null)
            {
                names.Add(plan.transitionName);
                names.Add($"Fl. {dest.floorLevel}");
            }
            names.Add(RoomText.Split(dest.Label).title);

            // Spread like the design (milestones every 97 px on a 291 px track); positions are a share of the route.
            for (int i = 0; i < names.Count; i++)
            {
                float at = names.Count == 1 ? 1f : i / (float)(names.Count - 1);
                float x = TrackLeft + at * TrackWidth;
                var dot = UiKit.Box("i-milestone-todo");
                dot.style.position = Position.Absolute; dot.style.left = x - 3; dot.style.top = 1; dot.style.width = 6; dot.style.height = 6;
                dot.name = "dot";
                marks.Add(dot);

                var label = UiKit.Text(names[i], "milestone-label", 10);
                label.style.left = i == 0 ? 0 : i == names.Count - 1 ? StyleKeyword.Auto : x - 30;
                if (i == names.Count - 1) label.style.right = 0;
                if (i != 0 && i != names.Count - 1) { label.style.width = 60; label.style.unityTextAlign = TextAnchor.MiddleCenter; }
                marks.Add(label);
                milestones.Add((at, label));
                label.userData = dot;
            }
            SetProgress(0f);
        }

        void SetProgress(float p)
        {
            p = Mathf.Clamp01(p);
            stepDone.style.width = TrackWidth * p;
            star.style.left = TrackLeft + TrackWidth * p - 6;
            int current = 0;
            for (int i = 0; i < milestones.Count; i++) if (p + 0.001f >= milestones[i].at) current = i;
            for (int i = 0; i < milestones.Count; i++)
            {
                var (at, label) = milestones[i];
                label.EnableInClassList("milestone-label--on", i == current);
                var dot = (VisualElement)label.userData;
                dot.EnableInClassList("i-milestone-done", p + 0.001f >= at);
                dot.EnableInClassList("i-milestone-todo", p + 0.001f < at);
            }
        }
    }
}
