using System.Collections.Generic;
using System.Linq;
using KMUTT.ARNav;
using UnityEngine;
using UnityEngine.UIElements;

namespace KMUTT.App
{
    public enum AppScreen { Welcome, Hub, Explore, Account, Route, Preview, Localize, ArNav }

    /// <summary>
    /// Root of the app UI (UI Toolkit, Assets/App/UI/Screens/App.uxml).
    /// Owns the screen router, user settings, saved/recent rooms, the toast, and the link to NavigationController.
    /// The map team's code is used only through its public API.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class AppUI : MonoBehaviour
    {
        [Tooltip("Found automatically when empty.")]
        public NavigationController nav;
        [Tooltip("Building name shown next to the floor. Change it if the design's label is wrong for this building.")]
        public string buildingLabel = "CB4 / S2";
        [Tooltip("Show the welcome screen on every launch (handy for demos).")]
        public bool alwaysShowWelcome = true;
        [Tooltip("Frames per second for the whole app. Unity's Android default is 30, which makes scrolling, dragging and transitions feel laggy. " +
                 "The AR camera image still updates at its own rate (usually 30).")]
        public int targetFrameRate = 60;

        public IRoomInfoSource roomInfo = new SampleRoomInfoSource();
        public RoutePlanner Planner { get; private set; }
        public VisualElement Root { get; private set; }

        readonly Dictionary<AppScreen, ScreenBase> screens = new();
        readonly Stack<AppScreen> history = new();
        bool goingBack;
        public AppScreen Current { get; private set; } = AppScreen.Welcome;

        VisualElement dock, toast;
        Label toastText;
        IVisualElementScheduledItem toastHide;

        const string KeyRole = "app.role", KeyStepFree = "app.stepfree", KeyTrail = "app.startrail",
                     KeySaved = "app.saved", KeyRecent = "app.recent";

        // ---------- lifecycle ----------

        void Awake()
        {
            Screen.orientation = ScreenOrientation.Portrait;
            // ARSession.matchFrameRate would lock every frame to the camera (30 fps), even on screens without AR.
            var session = FindFirstObjectByType<UnityEngine.XR.ARFoundation.ARSession>();
            if (session != null) session.matchFrameRateRequested = false;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = targetFrameRate;
            if (nav == null) nav = FindFirstObjectByType<NavigationController>();
            Planner = new RoutePlanner(nav);
            if (nav != null) SetNavStepFree(StepFree);
        }

        void OnEnable()
        {
            Root = GetComponent<UIDocument>().rootVisualElement;
            if (Root == null) return;
            Root.pickingMode = PickingMode.Ignore;

            dock = Root.Q<VisualElement>("dock");
            toast = Root.Q<VisualElement>("toast");
            toastText = Root.Q<Label>("toast-text");

            screens.Clear();
            Add(AppScreen.Welcome, "welcome", new WelcomeScreen());
            Add(AppScreen.Hub, "hub", new HubScreen());
            Add(AppScreen.Explore, "explore", new ExploreScreen());
            Add(AppScreen.Account, "account", new AccountScreen());
            Add(AppScreen.Route, "route", new RouteScreen());
            Add(AppScreen.Preview, "preview", new PreviewScreen());
            Add(AppScreen.Localize, "localize", new LocalizeScreen());
            Add(AppScreen.ArNav, "arnav", new ArNavScreen());

            Root.Q<VisualElement>("tab-explore").OnTap(() => Go(AppScreen.Explore, clearHistory: true));
            Root.Q<VisualElement>("tab-hub").OnTap(() => Go(AppScreen.Hub, clearHistory: true));
            Root.Q<VisualElement>("tab-ar").OnTap(OpenArNav);
            Root.Q<VisualElement>("tab-account").OnTap(() => Go(AppScreen.Account, clearHistory: true));

            history.Clear();
            Go(alwaysShowWelcome || !PlayerPrefs.HasKey(KeyRole) ? AppScreen.Welcome : AppScreen.Hub, clearHistory: true);
        }

        void OnDisable()
        {
            foreach (var s in screens.Values) s.Unbind();
        }

        void Add(AppScreen id, string instanceName, ScreenBase screen)
        {
            var container = Root.Q<VisualElement>(instanceName);
            if (container == null) { Debug.LogError($"[AppUI] Screen '{instanceName}' missing from App.uxml"); return; }
            ScreenTransition.HideNow(container);
            screen.Init(this, container);
            screens[id] = screen;
        }

        // ---------- navigation between screens ----------

        public T Get<T>(AppScreen id) where T : ScreenBase => screens.TryGetValue(id, out var s) ? s as T : null;

        public void Go(AppScreen id, bool clearHistory = false, bool remember = true)
        {
            if (!screens.ContainsKey(id)) return;
            if (clearHistory) history.Clear();
            else if (remember && id != Current) history.Push(Current);

            bool changed = Current != id;
            var kind = goingBack ? ScreenTransition.Kind.Back
                     : clearHistory ? ScreenTransition.Kind.Switch
                     : ScreenTransition.Kind.Forward;
            goingBack = false;

            if (screens.TryGetValue(Current, out var old) && changed) { old.OnHide(); ScreenTransition.Out(old.Container); }
            Current = id;
            var s = screens[id];
            if (changed || s.Container.style.display.value == DisplayStyle.None)
            {
                // Newest screen on top so it covers the one fading out; the dock and toast stay above every screen.
                s.Container.BringToFront();
                dock.BringToFront();
                toast.BringToFront();
                ScreenTransition.In(s.Container, kind);
            }
            s.OnShow();

            bool tabbed = id is AppScreen.Hub or AppScreen.Explore or AppScreen.Account;
            if (tabbed) ScreenTransition.In(dock, ScreenTransition.Kind.Fade);
            else ScreenTransition.Out(dock);
            SetTab("explore", id == AppScreen.Explore);
            SetTab("hub", id == AppScreen.Hub);
            SetTab("account", id == AppScreen.Account);
        }

        public void Back()
        {
            var to = history.Count > 0 ? history.Pop() : AppScreen.Hub;
            goingBack = true;
            Go(to, remember: false);
        }

        void SetTab(string tab, bool on)
        {
            var t = Root.Q<VisualElement>($"tab-{tab}");
            t?.EnableInClassList("dock__tab--on", on);
            var icon = Root.Q<VisualElement>($"tab-{tab}-icon");
            if (icon == null) return;
            icon.EnableInClassList($"i-tab-{tab}", !on);
            icon.EnableInClassList($"i-tab-{tab}-active", on);
        }

        /// <summary>The "AR Nav" tab: resume an active route, else plan one.</summary>
        public void OpenArNav()
        {
            if (nav != null && nav.Destination != null && nav.State != NavState.Idle) { Go(AppScreen.ArNav); return; }
            Go(AppScreen.Route);
        }

        /// <summary>Room preview for a destination (from search, saved rooms or an event card).</summary>
        public void OpenPreview(NavNode node)
        {
            if (node == null) return;
            Get<PreviewScreen>(AppScreen.Preview).SetDestination(node);
            Go(AppScreen.Preview);
        }

        public void OpenPreview(string nodeId)
        {
            var node = FindNode(nodeId);
            if (node == null) { Toast("This place isn't on the indoor map yet."); return; }
            OpenPreview(node);
        }

        /// <summary>Camera scan to find which floor and spot the user is on. Returns to <paramref name="after"/> when locked.</summary>
        public void OpenScan(AppScreen after, string hint = null)
        {
            var scan = Get<LocalizeScreen>(AppScreen.Localize);
            scan.ReturnTo = after;
            scan.Hint = hint;
            Go(AppScreen.Localize);
        }

        public void StartNavigation(NavNode node)
        {
            if (nav == null || node == null) { Toast("Navigation isn't set up in this scene."); return; }
            AddRecent(node.nodeId);
            nav.StartNavigation(node);
            if (nav.State == NavState.NeedsCalibration) { OpenScan(AppScreen.ArNav); return; }
            Go(AppScreen.ArNav, clearHistory: true);
        }

        public void EndNavigation(AppScreen then)
        {
            if (nav != null && nav.State != NavState.Idle) nav.Cancel();
            Go(then, clearHistory: true);
        }

        // ---------- map data ----------

        public bool IsAligned => nav != null && nav.aligner != null && nav.aligner.IsAligned;

        public List<NavNode> Destinations()
        {
            if (nav == null || nav.Graph == null) return new List<NavNode>();
            return nav.GetDestinations();
        }

        public NavNode FindNode(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId) || nav == null || nav.Graph == null) return null;
            return nav.Graph.nodes.Find(n => n.nodeId == nodeId);
        }

        /// <summary>Lifts and stairs, for "Select Floor Manually".</summary>
        public List<NavNode> TransitionNodes()
        {
            if (nav == null || nav.Graph == null) return new List<NavNode>();
            return nav.Graph.nodes.Where(n => n.type is NavNodeType.Elevator or NavNodeType.Stairs)
                .OrderBy(n => n.floorLevel).ThenBy(n => n.type == NavNodeType.Elevator ? 0 : 1).ThenBy(n => n.Label).ToList();
        }

        public string FloorText(int floor) => $"{buildingLabel} • Floor {floor}";

        // ---------- settings ----------

        public bool StepFree
        {
            get => PlayerPrefs.GetInt(KeyStepFree, 1) == 1;
            set { PlayerPrefs.SetInt(KeyStepFree, value ? 1 : 0); SetNavStepFree(value); }
        }

        void SetNavStepFree(bool on)
        {
            if (nav == null) return;
            var o = nav.options; o.avoidStairs = on; nav.options = o;
        }

        public bool StarTrail
        {
            get => PlayerPrefs.GetInt(KeyTrail, 1) == 1;
            set => PlayerPrefs.SetInt(KeyTrail, value ? 1 : 0);
        }

        public string Role
        {
            get => PlayerPrefs.GetString(KeyRole, "student");
            set => PlayerPrefs.SetString(KeyRole, value);
        }

        // ---------- saved & recent rooms ----------

        public List<string> Saved => ReadList(KeySaved, "F11_ROOM_1114");
        public List<string> Recent => ReadList(KeyRecent, "");

        public bool IsSaved(string id) => Saved.Contains(id);

        public void ToggleSaved(string id)
        {
            var l = Saved;
            if (!l.Remove(id)) l.Insert(0, id);
            WriteList(KeySaved, l);
        }

        void AddRecent(string id)
        {
            var l = Recent; l.Remove(id); l.Insert(0, id);
            if (l.Count > 8) l.RemoveRange(8, l.Count - 8);
            WriteList(KeyRecent, l);
        }

        static List<string> ReadList(string key, string fallback)
        {
            string raw = PlayerPrefs.GetString(key, fallback);
            return raw.Split(',', System.StringSplitOptions.RemoveEmptyEntries).ToList();
        }

        static void WriteList(string key, List<string> l) { PlayerPrefs.SetString(key, string.Join(",", l)); PlayerPrefs.Save(); }

        // ---------- toast ----------

        public void Toast(string message, long ms = 2600)
        {
            if (toast == null) return;
            toastText.text = message;
            toast.AddToClassList("toast--show");
            toastHide?.Pause();
            toastHide = toast.schedule.Execute(() => toast.RemoveFromClassList("toast--show")).StartingIn(ms);
        }
    }

    /// <summary>One screen (a TemplateContainer from App.uxml) and its logic.</summary>
    public abstract class ScreenBase
    {
        protected AppUI App;
        public VisualElement Container { get; private set; }
        protected NavigationController Nav => App.nav;

        public void Init(AppUI app, VisualElement container)
        {
            App = app; Container = container;
            Build();
        }

        protected VisualElement E(string name) => Container.Q<VisualElement>(name);
        protected Label L(string name) => Container.Q<Label>(name);

        protected abstract void Build();
        public virtual void OnShow() { }
        public virtual void OnHide() { }
        public virtual void Unbind() { }
    }
}
