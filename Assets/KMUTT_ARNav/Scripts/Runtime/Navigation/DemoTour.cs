using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace KMUTT.ARNav
{
    public class DemoTour : MonoBehaviour
    {
        [Serializable]
        public class Stop
        {
            [Tooltip("Navigation graph node ID for this stop.")]
            public string nodeId;
            [Tooltip("Name shown to the presenter.")]
            public string displayName;
            [Tooltip("Exact AR reference image name required at a poster checkpoint. Leave empty for a room stop.")]
            public string posterToScan;
        }

        [Header("Tour sequence")]
        public List<Stop> stops = new List<Stop>
        {
            new Stop { nodeId = "F10_EAST_ELEVATOR", displayName = "East Elevator", posterToScan = "KMUTT_F10_A" },
            new Stop { nodeId = "F10_CORRIDOR_MIDDLE", displayName = "Corridor Middle", posterToScan = "KMUTT_F10_C" },
            new Stop { nodeId = "F10_ROOM_1013", displayName = "Room 1013", posterToScan = "" },
            new Stop { nodeId = "F10_ROOM_1017", displayName = "Room 1017", posterToScan = "" },
            new Stop { nodeId = "F10_EAST_ELEVATOR", displayName = "East Elevator", posterToScan = "KMUTT_F10_A" },
            new Stop { nodeId = "F11_ROOM_1113", displayName = "Room 1113 (Floor 11)", posterToScan = "" }
        };

        [Header("Runtime behaviour")]
        [Tooltip("Raise the controller's arrival radius for destinations without entrance points.")]
        public float demoArriveRadius = 2.5f;
        [Tooltip("Delay after a required poster is recognised, allowing the alignment process to settle.")]
        public float posterSettleDelay = 1.5f;
        [Tooltip("Delay after the presenter manually confirms a room stop.")]
        public float manualConfirmDelay = 0.3f;
        [Tooltip("Normally false: distance arrival never advances a room stop.")]
        public bool autoAdvanceWithoutPoster = false;

        [Header("Temporary testing panel")]
        public bool showDebugButtons = true;

        [Header("Events (connect app UI here)")]
        public UnityEvent<string> onTourMessage = new UnityEvent<string>();
        public UnityEvent<string> onLegStarted = new UnityEvent<string>();
        public UnityEvent onTourFinished = new UnityEvent();

        public bool IsRunning { get; private set; }
        public int CurrentStopIndex { get; private set; } = -1;
        public string StatusMessage { get; private set; } = "Tour not started";

        NavigationController nav;
        MapAligner aligner;
        Coroutine pendingAdvance;
        bool waitingForPoster;
        bool advancing;
        bool hiddenPanel;
        bool posterScannedForCurrentStop;
        bool currentStopArrived;

        static DemoTour instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void CreateAtRuntime()
        {
            if (FindFirstObjectByType<DemoTour>() != null)
                return;
            var go = new GameObject("DemoTour (Runtime)");
            go.AddComponent<DemoTour>();
        }

        void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
            nav = FindFirstObjectByType<NavigationController>();
            aligner = nav != null ? nav.aligner : FindFirstObjectByType<MapAligner>();

            if (nav == null)
                Debug.LogError("[DemoTour] NavigationController was not found. Tour cannot run.");
            else
                nav.arriveRadius = Mathf.Max(nav.arriveRadius, demoArriveRadius);
        }

        void OnEnable()
        {
            if (nav == null)
                nav = FindFirstObjectByType<NavigationController>();
            if (aligner == null)
                aligner = nav != null ? nav.aligner : FindFirstObjectByType<MapAligner>();
            if (nav != null)
                nav.onStateChanged.AddListener(OnNavigationStateChanged);
            if (aligner != null)
                aligner.SignRecognized += OnSignRecognized;
        }

        void OnDisable()
        {
            if (nav != null)
                nav.onStateChanged.RemoveListener(OnNavigationStateChanged);
            if (aligner != null)
                aligner.SignRecognized -= OnSignRecognized;
        }

        void OnDestroy()
        {
            if (instance == this)
                instance = null;
        }

        public void StartTour()
        {
            if (nav == null)
                nav = FindFirstObjectByType<NavigationController>();
            if (nav == null)
            {
                SetMessage("NavigationController not found. Tour cannot start.");
                return;
            }
            if (stops == null || stops.Count == 0)
            {
                SetMessage("Tour has no stops configured.");
                return;
            }
            if (pendingAdvance != null)
            {
                StopCoroutine(pendingAdvance);
                pendingAdvance = null;
            }

            nav.arriveRadius = Mathf.Max(nav.arriveRadius, demoArriveRadius);
            IsRunning = true;
            CurrentStopIndex = 0;
            waitingForPoster = false;
            advancing = false;
            BeginCurrentLeg();
        }

        public void StopTour()
        {
            IsRunning = false;
            waitingForPoster = false;
            advancing = false;
            posterScannedForCurrentStop = false;
            currentStopArrived = false;

            if (pendingAdvance != null)
            {
                StopCoroutine(pendingAdvance);
                pendingAdvance = null;
            }
            if (nav != null)
                nav.Cancel();
            SetMessage("Tour stopped.");
        }

        // Poster checkpoints cannot be bypassed with the manual button.
        public void ConfirmArrived()
        {
            if (!IsRunning || advancing || CurrentStopIndex < 0 || CurrentStopIndex >= stops.Count)
                return;

            Stop current = stops[CurrentStopIndex];
            if (!string.IsNullOrEmpty(current.posterToScan))
            {
                SetMessage("This checkpoint requires scanning " + current.posterToScan + ". Manual confirmation is disabled.");
                return;
            }
            if (nav == null || nav.State != NavState.Arrived || !currentStopArrived)
            {
                SetMessage("Not marked as arrived yet. Reach " + current.displayName + " first.");
                return;
            }
            ScheduleAdvance(manualConfirmDelay);
        }

        void BeginCurrentLeg()
        {
            if (!IsRunning)
                return;
            if (CurrentStopIndex >= stops.Count)
            {
                FinishTour();
                return;
            }

            Stop current = stops[CurrentStopIndex];
            if (string.IsNullOrEmpty(current.nodeId))
            {
                SetMessage("Stop " + (CurrentStopIndex + 1) + " has no node ID.");
                return;
            }

            waitingForPoster = false;
            posterScannedForCurrentStop = false;
            currentStopArrived = false;
            advancing = false;
            SetMessage("Walk to " + current.displayName + ".");
            onLegStarted?.Invoke(current.displayName);
            nav.StartNavigation(current.nodeId);
        }

        void OnNavigationStateChanged(NavState state)
        {
            if (!IsRunning || CurrentStopIndex < 0 || CurrentStopIndex >= stops.Count || state != NavState.Arrived)
                return;

            currentStopArrived = true;
            Stop current = stops[CurrentStopIndex];
            if (!string.IsNullOrEmpty(current.posterToScan))
            {
                waitingForPoster = !posterScannedForCurrentStop;
                if (posterScannedForCurrentStop)
                    TryAdvancePosterCheckpoint();
                else
                    SetMessage("Arrived near " + current.displayName + ". Scan poster " + current.posterToScan + " to continue.");
            }
            else
            {
                SetMessage("You are at " + current.displayName + ". Press Next stop (I'm here) when ready.");
                if (autoAdvanceWithoutPoster)
                    ScheduleAdvance(manualConfirmDelay);
            }
        }

        void OnSignRecognized(CalibrationTarget target)
        {
            if (!IsRunning || advancing || target == null || CurrentStopIndex < 0 || CurrentStopIndex >= stops.Count)
                return;

            Stop current = stops[CurrentStopIndex];
            if (string.IsNullOrEmpty(current.posterToScan))
                return;

            string recognisedName = target.referenceImageName;
            if (!string.Equals(recognisedName, current.posterToScan, StringComparison.Ordinal))
                return;

            posterScannedForCurrentStop = true;
            waitingForPoster = false;
            if (currentStopArrived && nav != null && nav.State == NavState.Arrived)
                TryAdvancePosterCheckpoint();
            else
                SetMessage("Recognised " + recognisedName + ". Now continue to " + current.displayName + " until navigation confirms arrival.");
        }

        void TryAdvancePosterCheckpoint()
        {
            if (!IsRunning || advancing || !posterScannedForCurrentStop || !currentStopArrived ||
                nav == null || nav.State != NavState.Arrived)
                return;

            Stop current = stops[CurrentStopIndex];
            SetMessage("Poster " + current.posterToScan + " recognised and destination reached. Letting alignment settle...");
            ScheduleAdvance(posterSettleDelay);
        }

        void ScheduleAdvance(float delay)
        {
            if (!IsRunning || advancing)
                return;
            if (pendingAdvance != null)
                StopCoroutine(pendingAdvance);

            int scheduledStopIndex = CurrentStopIndex;
            pendingAdvance = StartCoroutine(AdvanceAfterDelay(delay, scheduledStopIndex));
        }

        IEnumerator AdvanceAfterDelay(float delay, int scheduledStopIndex)
        {
            advancing = true;
            yield return new WaitForSeconds(Mathf.Max(0f, delay));
            pendingAdvance = null;

            if (!IsRunning)
            {
                advancing = false;
                yield break;
            }
            if (CurrentStopIndex != scheduledStopIndex || CurrentStopIndex < 0 ||
                CurrentStopIndex >= stops.Count || nav == null ||
                nav.State != NavState.Arrived || !currentStopArrived)
            {
                advancing = false;
                SetMessage("Still waiting for arrival at the current stop. No advancement.");
                yield break;
            }

            Stop current = stops[CurrentStopIndex];
            if (!string.IsNullOrEmpty(current.posterToScan) && !posterScannedForCurrentStop)
            {
                advancing = false;
                SetMessage("Still waiting for poster " + current.posterToScan + ". No advancement.");
                yield break;
            }

            CurrentStopIndex++;
            advancing = false;
            BeginCurrentLeg();
        }

        void FinishTour()
        {
            IsRunning = false;
            waitingForPoster = false;
            advancing = false;
            SetMessage("Demo tour complete!");
            onTourFinished?.Invoke();
        }

        void SetMessage(string message)
        {
            StatusMessage = message;
            Debug.Log("[DemoTour] " + message);
            onTourMessage?.Invoke(message);
        }

        void OnGUI()
        {
            if (!showDebugButtons || hiddenPanel)
                return;

            float scale = Screen.dpi > 0f ? Mathf.Clamp(Screen.dpi / 160f, 1f, 2f) : 1f;
            Matrix4x4 oldMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = 260f;
            float height = 190f;
            float x = (Screen.width / scale) - width - 12f;
            float y = 12f;

            GUILayout.BeginArea(new Rect(x, y, width, height), "Demo Tour", GUI.skin.window);
            GUILayout.Label(StatusMessage);
            if (!IsRunning)
            {
                if (GUILayout.Button("Start / Restart tour", GUILayout.Height(38f)))
                    StartTour();
            }
            else
            {
                if (GUILayout.Button("Next stop (I'm here)", GUILayout.Height(38f)))
                    ConfirmArrived();
                if (GUILayout.Button("Stop tour", GUILayout.Height(32f)))
                    StopTour();
            }
            if (GUILayout.Button("Hide panel", GUILayout.Height(28f)))
                hiddenPanel = true;
            GUILayout.EndArea();
            GUI.matrix = oldMatrix;
        }

        public void ShowDebugPanel()
        {
            hiddenPanel = false;
        }
    }
}
