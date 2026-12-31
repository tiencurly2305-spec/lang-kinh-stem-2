using System;
using CardboardXR.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace CardboardXR.Demos
{
    public sealed partial class MrHome : MonoBehaviour
    {
        // Single-shell runtime bridge hooks populated by Mr01LiveShellHost (no second shell, API 0.2 safe).
        public static Func<string, GameObject> TryLoadCatalogPrefab;
        public static Func<MrHome, Transform, Pose, float, bool, UnityAction, RectTransform> TryMountAuthoredApps;
        public static Func<MrHome, Transform, Pose, float, bool, UnityAction, bool, RectTransform> TryMountAuthoredCast;
        public static Action<MrHome, RectTransform> OnHomeHubMounted;
        public static Action<RectTransform, CoreServices, bool> OnWindowMounted;
        public static Action<MrHome> OnStudyViewChanged;
        public static Action<string> OnScreenRouteChanged;
        public static Func<bool> CloseFrontOverlay;
        public static Action RetryTracking;
        public static Func<string,bool> PronounceEnglish;
        // Installed by the typed integration delta when both owning branches are present.
        static MrHome currentHome;
        public static Transform PalmTarget {get;set;}
        static bool Shown(Transform t)=>t && t.gameObject.activeInHierarchy;
        public static bool HasModal => Shown(PalmTarget) || currentHome && currentHome.isActiveAndEnabled &&
            Shown(currentHome.window) && (currentHome.auraPage || currentHome.currentCastWindow ||
            currentHome.castPage || !currentHome.gallery);
        public static bool IsModalTarget(Transform target)
        {
            if(!HasModal || !Shown(target))return false;
            if(Shown(PalmTarget))return target.IsChildOf(PalmTarget);
            return currentHome && (target.IsChildOf(currentHome.window) ||
                Shown(currentHome.globalActions) && target.IsChildOf(currentHome.globalActions) ||
                Shown(currentHome.nav) && target.IsChildOf(currentHome.nav));
        }
        public LessonView CurrentStudyView { get; private set; }

        const string SetupKey = "mr01-calibrated";
        const string LessonKey = "mr01-recent";
        const string LessonDetailKey = "mr01-recent-detail";
        const string AuraMicDisabledKey = "stem-aura-mic-disabled";
        CoreServices core;
        AppLibrary library;
        RectTransform window;
        RectTransform page;
        RectTransform nav;
        TMP_Text cameraState;
        bool active, pinned, compact, first = true;
        int guide, systemGroup, lastBiologyOrgan = 1;
        string pendingVerifiedSubject;
        readonly AuraSubjectTransition auraSubject = new();
        GameObject livePractice;
        TMP_Text practiceResult;
        float scale = 1f;
        int requestedRecenterFrame = -1;
        // One compact utility bar owned by the existing MrHome, independent of
        // lesson panels and the exclusive-primary-panel coordinator.
        const float GlobalActionsDistance = 1.10f; // in front of normal MR-01 panels (1.55–1.75 m)
        RectTransform globalActions;
        M3Button globalBack, retryButton, exitButton;
        float nextRetry, confirmExit, lostSince=-1;
        void RetryInputs()
        {
            if(!core || !core.Demos || core.Demos.IsBusy || Time.unscaledTime<nextRetry)return;
            nextRetry=Time.unscaledTime+2;
            if(RetryTracking!=null)RetryTracking();
            else if (core.CameraMode) core.CameraMode.RetryCapture();
            if(core.HandsRequested)core.SetHandsRequested(true);
            PlaceGlobalActions();
        }
        void ExitToSafety()
        {
            if(!core || !core.Demos || core.Demos.IsBusy)return;
            if(core.Demos.Current!=null)
            {
                I10Classroom.Relay?.Stop();
                CloseSettingsForNavigation();
                resumeLobbyRoute=Home;
                if(!core.Demos.TryExitToLobby())resumeLobbyRoute=null;
                return;
            }
            if(Time.unscaledTime>=confirmExit){confirmExit=Time.unscaledTime+3;return;}
            I10Classroom.Relay?.Stop();
            Application.Quit();
        }
        void UpdateRecovery()
        {
            bool lost=!core.CameraSessionActive || !core.Fusion.WorldAnchorsAvailable ||
                core.HandsRequested && (!core.HandsI10 || !core.HandsI10.Enabled || core.HandsI10.AuraHandsSeen==0);
            if(!lost)lostSince=-1;
            else if(lostSince<0)lostSince=Time.unscaledTime;
            bool show=lostSince>=0 && Time.unscaledTime-lostSince>.65f;
            if(retryButton.gameObject.activeSelf!=show){
                retryButton.gameObject.SetActive(show);exitButton.gameObject.SetActive(show);
                confirmExit=0;
            }
            if(!show)return;
            retryButton.Interactable=Time.unscaledTime>=nextRetry;
            string label=core.Demos.Current!=null?"Thoát phòng":Time.unscaledTime<confirmExit?"Xác nhận":"Thoát";
            if(exitButton.Text!=label)exitButton.Text=label;
        }
        float nextGlobalOcclusionCheck;
        static readonly Vector2[] GlobalActionAngles = {
            new(0f, 17f), new(-13f, 12f), new(13f, 12f), new(0f, -17f)
        };
        static readonly float[] GlobalActionCenters = { -138f, 0f, 138f };
        bool suppressSettingsReturn, restoringNavigation, currentCastWindow;
        string currentRouteKey;
        UnityAction currentRoute, resumeLobbyRoute;
        readonly System.Collections.Generic.List<(string key, UnityAction open)> previousRoutes = new();

        void VisitNavigation(string key, UnityAction open)
        {
            // Temporary overlays during a real scene must not corrupt lobby history.
            if (!core || !core.Demos || core.Demos.Current != null) return;
            if (!restoringNavigation && currentRoute != null && currentRouteKey != key)
            {
                if (previousRoutes.Count == 24) previousRoutes.RemoveAt(0);
                previousRoutes.Add((currentRouteKey, currentRoute));
            }
            currentRouteKey = key;
            currentRoute = open;
        }

        void CloseSettingsForNavigation()
        {
            suppressSettingsReturn = true;
            try
            {
                if (library && library.IsShown) library.Show(false);
                if (core.Settings && core.Settings.IsOpen) core.Settings.Close();
            }
            finally { suppressSettingsReturn = false; }
        }

        public void NavigateBack()
        {
            if (!core || !core.Demos || core.Demos.IsBusy) return;
            if(CloseFrontOverlay?.Invoke()==true)return;
            if ((core.Settings && core.Settings.IsOpen) || (library && library.IsShown))
            {
                CloseSettingsForNavigation();
                // In a room the legacy settings panel is an overlay, not a scene.
                if (core.Demos.Current != null) return;
                if (currentRouteKey != "library")
                {
                    (currentRoute ?? (UnityAction)Home).Invoke();
                    return;
                }
            }
            if (core.Demos.Current != null)
            {
                // First close AURA/CAST or another MrHome overlay, keeping the
                // active model and any explicitly approved CAST stream intact.
                if (window && window.gameObject.activeInHierarchy)
                {
                    Clear();
                    return;
                }
                // Only an explicit user Back exits a room. Restore its launch
                // route after the actual asynchronous lobby scene has loaded.
                resumeLobbyRoute = currentRoute ?? (UnityAction)Home;
                if (!core.Demos.TryExitToLobby()) resumeLobbyRoute = null;
                return;
            }
            if (previousRoutes.Count == 0)
            {
                if(currentRouteKey=="home" && window) { RecenterOpenWindow();return; }
                if (currentRouteKey != "home" || !window) Home();
                return;
            }
            var prior = previousRoutes[previousRoutes.Count - 1];
            previousRoutes.RemoveAt(previousRoutes.Count - 1);
            currentRouteKey = prior.key;
            currentRoute = prior.open;
            restoringNavigation = true;
            try { prior.open?.Invoke(); }
            finally { restoringNavigation = false; }
        }

        void OpenGlobalAura()
        {
            CloseSettingsForNavigation();
            Aura();
        }

        void OpenGlobalCast()
        {
            CloseSettingsForNavigation();
            if (currentCastWindow && window && window.gameObject.activeInHierarchy) return;
            Cast(); // Preview/consent remain in the existing CAST implementation.
        }

        void MaintainGlobalActions()
        {
            if (!core || !core.Fusion || !core.Head || !core.Demos) return;
            bool ready = core.Demos.AuraReady && !core.Demos.IsBusy &&
                (PlayerPrefs.GetInt(SetupKey) != 0 || core.Demos.Current != null);
            if (!ready)
            {
                if (globalActions && globalActions.gameObject.activeSelf) globalActions.gameObject.SetActive(false);
                return;
            }
            if (!globalActions)
            {
                globalActions = MrUi.Window("Điều khiển chung MR-01", transform, 432, 58, GlobalActionsDistance);
                // The strip has no opaque raycast target outside the three controls.
                var background = globalActions.GetComponent<UnityEngine.UI.Image>();
                if (background) background.raycastTarget = false;
                globalBack = MrUi.Button(globalActions, "‹ Trở lại", -138, 0, 132, NavigateBack, height: 48);
                MrUi.Button(globalActions, "AURA", 0, 0, 132, OpenGlobalAura, height: 48);
                MrUi.Button(globalActions, "Trình chiếu", 138, 0, 132, OpenGlobalCast, true, height: 48);
                retryButton=MrUi.Button(globalActions,"Thử lại",-70,-54,132,RetryInputs,height:44);
                exitButton=MrUi.Button(globalActions,"Thoát",70,-54,132,ExitToSafety,height:44);
                retryButton.gameObject.SetActive(false);exitButton.gameObject.SetActive(false);
                PlaceGlobalActions();
            }
            UpdateRecovery();
            if (!globalActions.gameObject.activeSelf)
            {
                PlaceGlobalActions();
                globalActions.gameObject.SetActive(true);
            }
            bool canBack = core.Demos.Current != null || previousRoutes.Count > 0 ||
                currentRouteKey != "home" || (core.Settings && core.Settings.IsOpen) ||
                (library && library.IsShown);
            if(retryButton && retryButton.gameObject.activeSelf)canBack=true;
            if (globalBack && globalBack.Interactable != canBack) globalBack.Interactable = canBack;
            // Keep it world-stable while the user looks at its controls (gaze,
            // touch, C120 and H09 all use WorldUi/GazeCanvas), and only recenter
            // when it is about to leave the useful view or become too distant.
            Vector3 local = core.Head.InverseTransformPoint(globalActions.position);
            float yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg;
            bool outOfView = local.z <= .55f || local.magnitude > 1.65f || Mathf.Abs(yaw) > 19f ||
                pitch > 23f || pitch < -21f;
            // Don't move a target while it is being clicked or held. If a virtual
            // model obstructs the strip, choose another free angle rather than
            // bypassing the established world/gaze hit order.
            bool interacting = (core.Gaze && (core.Gaze.DirectInputActive ||
                (core.Gaze.Target && core.Gaze.Target.transform.IsChildOf(globalActions)))) ||
                (core.HandsI10 && core.HandsI10.IsHandBusy);
            if (interacting) return;
            if (outOfView)
                PlaceGlobalActions();
            else if (Time.unscaledTime >= nextGlobalOcclusionCheck)
            {
                nextGlobalOcclusionCheck = Time.unscaledTime + .40f;
                if (GlobalActionOccluded(new Pose(globalActions.position, globalActions.rotation), globalActions.lossyScale.x))
                    PlaceGlobalActions();
            }
        }

        bool GlobalActionOccluded(Pose pose, float dpMeters)
        {
            // Real detected surface colliders are not virtual blockers in GazePointer.
            int mask = Physics.DefaultRaycastLayers;
            if (core.Gaze) mask &= ~core.Gaze.RealSurfaceMask.value;
            foreach (float x in GlobalActionCenters)
            {
                var position = pose.position + pose.rotation * Vector3.right * (x * dpMeters);
                var direction = position - core.Head.position;
                if (Physics.Raycast(core.Head.position, direction.normalized,
                        Mathf.Max(0f, direction.magnitude - .015f), mask, QueryTriggerInteraction.Ignore))
                    return true;
            }
            return false;
        }

        void PlaceGlobalActions()
        {
            var head = new Pose(core.Head.position, core.Head.rotation);
            var fallback = MrWindowPlacement.InView(head, GlobalActionsDistance, 17f);
            var scale = M3Theme.DpToMeters(1f, GlobalActionsDistance);
            foreach (var offset in GlobalActionAngles)
            {
                var yawHead = new Pose(head.position, head.rotation * Quaternion.Euler(0f, offset.x, 0f));
                var candidate = MrWindowPlacement.InView(yawHead, GlobalActionsDistance, offset.y);
                if (GlobalActionOccluded(candidate, scale)) continue;
                globalActions.SetPositionAndRotation(candidate.position, candidate.rotation);
                return;
            }
            // All candidate angles may be blocked by an oversized model. Do not
            // alter optics or steal model input; preserve the standard recovery pose.
            var near=MrWindowPlacement.InView(head,.68f,12f);
            if(!GlobalActionOccluded(near,scale))fallback=near;
            globalActions.SetPositionAndRotation(fallback.position, fallback.rotation);
        }

        readonly PracticeSession practice = new();
        static readonly string[] Actions = { "Trỏ mục tiêu", "Chọn khối", "Kéo tới đích", "Thả", "Xoay phải",
            "Phóng lớn", "Vuốt trái", "Mở bảng", "Di chuyển" };

        // LobbyFlow lives in Core even when starting directly in a lesson.
        public void BindServices(CoreServices services, AppLibrary apps)
        {
            if (core || !services || !apps) return;
            currentHome=this;
            I10HandHost.IsModal=IsModalTarget;
            core = services;
            library = apps;
            PronounceEnglish=AuraConsole.TryPronounceEnglish;
            if (core.Settings) core.Settings.OpenChanged += SettingsChanged;
            if (core.Demos) core.Demos.SwitchFailed += NavigationSwitchFailed;
            if (core.Gaze) core.Gaze.OnHold.AddListener(QueueRecenter);
        }

        public void Open(CoreServices services, AppLibrary apps)
        {
            BindServices(services, apps);
            if (!core || !library) return;
            active = true;
            if (first)
            {
                first = false;
                // V25 P0: camera & H09 hands default ON after setup/restart (user can still opt out in SystemPage).
                if (PlayerPrefs.GetInt(SetupKey) == 0) { resumeLobbyRoute = null; Welcome(); return; }
                if (PlayerPrefs.GetInt("mr01-camera", 1) == 1) core.CameraMode.SetEnabled(true);
            }
            if (FinishAuraSubjectRoom()) { resumeLobbyRoute = null; return; }
            if (resumeLobbyRoute != null)
            {
                var resume = resumeLobbyRoute;
                resumeLobbyRoute = null;
                resume();
                return;
            }
            Home();
        }

        void SaveRecentLesson(string id, int detail = 0)
        {
            if (string.IsNullOrEmpty(id)) return;
            PlayerPrefs.SetString(LessonKey, id);
            PlayerPrefs.SetInt(LessonDetailKey, detail);
            PlayerPrefs.Save();
        }

        public static string FormatRecentLessonLabel(string saved, int detail = 1)
        {
            switch (saved)
            {
                case "biology":
                    return detail switch { 0=>"Cơ thể người",1=>"Trái tim",2=>"Phổi người",
                        3=>"Gan",4=>"Mắt",5=>"Thận",6=>"Não",7=>"Tế bào",8=>"ADN",_=>"Sinh học" };
                case "physics": return "Vật lý";
                case "chemistry": return "Hóa học";
                case "math":
                    return detail >= 0 && detail < GalleryNames.Length ? GalleryNames[detail] : "Toán học";
                case "geography":
                    return detail >= 0 && detail < GeoNames.Length ? GeoNames[detail] : "Địa lý";
                case "english": return "Tiếng Anh (K01)";
                case "history": return "Lịch sử (K02)";
                case "sandbox": return "Không gian sáng tạo";
                default: return "";
            }
        }

        public void CloseForLesson(DemoCatalog.Entry entry)
        {
            active = false;
            auraSubject.Cancel();
            Clear();
            if (entry != null && (entry.Id == "biology" || entry.Id == "physics" || entry.Id == "chemistry" || entry.Id == "sandbox"))
                SaveRecentLesson(entry.Id, entry.Id == "biology" ? lastBiologyOrgan : 0);
        }

        void NavigationSwitchFailed(DemoCatalog.Entry _, string __) => resumeLobbyRoute = null;

        void SettingsChanged(bool opened)
        {
            if (!active || suppressSettingsReturn) return;
            if (opened) Clear();
            else if (currentRouteKey == "library") NavigateBack();
            else if (currentRoute != null) currentRoute();
            else Home();
        }

        static void Retire(RectTransform panel)
        {
            if(!panel)return;
            var events=UnityEngine.EventSystems.EventSystem.current;
            if(events && events.currentSelectedGameObject && events.currentSelectedGameObject.transform.IsChildOf(panel))
                events.SetSelectedGameObject(null);
            var gate=panel.GetComponent<CanvasGroup>() ?? panel.gameObject.AddComponent<CanvasGroup>();
            gate.blocksRaycasts=gate.interactable=false;
            panel.gameObject.SetActive(false);
            Destroy(panel.gameObject);
        }
        void Clear()
        {
            AuraConsole.StopPronunciation();
            SetStudyView(LessonView.None);
            ClearGallery();
            Retire(window);
            Retire(nav);
            window = page = nav = null;
            if (core && core.HandsI10) core.HandsI10.EndPractice();
            if (livePractice) { livePractice.SetActive(false); Destroy(livePractice); }
            livePractice = null;
            practiceResult = null;
            cameraState = null;
            lanStatus = null;
            castPage = auraPage = currentCastWindow = false;
        }

        void SetStudyView(LessonView view)
        {
            if (CurrentStudyView == view) return;
            CurrentStudyView = view;
            OnStudyViewChanged?.Invoke(this);
        }

        void OnDestroy()
        {
            if (ReferenceEquals(currentHome, this))
            {
                if (I10HandHost.IsModal == IsModalTarget) I10HandHost.IsModal = null;
                if (PronounceEnglish == AuraConsole.TryPronounceEnglish) PronounceEnglish = null;
                currentHome = null;
            }
            if (core && core.Settings) core.Settings.OpenChanged -= SettingsChanged;
            if (core && core.Demos) core.Demos.SwitchFailed -= NavigationSwitchFailed;
            if (core && core.Gaze) core.Gaze.OnHold.RemoveListener(QueueRecenter);
            Clear();
            if (globalActions) Destroy(globalActions.gameObject);
        }

        public void CancelQueuedAuraSpeech()
        {
            foreach (var console in GetComponentsInChildren<AuraConsole>(true))
                if (console && console.TryGetComponent<RectTransform>(out var rect))
                    AuraConsole.CancelIn(rect);
        }

        void Update()
        {
            if(!core || !core.Demos || !Application.isFocused)return;
            // Dedicated recovery buttons and C120 keyboard/gamepad mappings remain independent of H09.
            var kb=UnityEngine.InputSystem.Keyboard.current;
            var pad=UnityEngine.InputSystem.Gamepad.current;
            if(!core.Demos.IsBusy && !TouchScreenKeyboard.visible && globalActions && globalActions.gameObject.activeInHierarchy)
            {
                if(kb!=null && kb.escapeKey.wasPressedThisFrame || pad!=null && pad.buttonEast.wasPressedThisFrame)
                { NavigateBack();return; }
                if(retryButton && retryButton.gameObject.activeInHierarchy){
                    if(kb!=null && kb.rKey.wasPressedThisFrame || pad!=null && pad.buttonNorth.wasPressedThisFrame)
                    {RetryInputs();return;}
                    if(kb!=null && kb.xKey.wasPressedThisFrame || pad!=null && pad.buttonWest.wasPressedThisFrame)
                    {ExitToSafety();return;}
                }
            }
            if (FinishAuraSubjectRoom()) return;
            PollLan();
            if (practiceResult && core.HandsI10 && core.HandsI10.LessonComplete)
                practiceResult.text = "Hoàn thành · thao tác thật";
            if (!cameraState) return;
            var label = core.CameraMode.Status;
            if (core.CameraMode.MainFrameReady && core.HandsI10)
                label = core.HandsI10.Status;
            if (cameraState.text != label) cameraState.text = label;
        }

        void Page(string title, string subtitle, bool withNav = true)
        {
            bool retainPose = window && withNav && nav;
            var priorWindow = window ? new Pose(window.position, window.rotation) : default;
            var priorNav = nav ? new Pose(nav.position, nav.rotation) : default;
            Clear();
            window = MrUi.Window(title, transform, 780, 386, 1.55f * scale);
            if (retainPose) window.SetPositionAndRotation(priorWindow.position, priorWindow.rotation);
            else Position(window, 1.55f, 2);
            page = M3.Group("Trang", window, Vector2.zero, window.sizeDelta);
            cameraState = MrUi.Text(page, core.CameraMode.Status, 230, 145, 280, 42, 19, MrUi.Cyan);
            MrUi.Text(page, title, -148, 144, 420, 53, 33, left: true);
            MrUi.Text(page, subtitle, 0, 93, 710, 40, 22, MrUi.Muted, true);
            MrUi.Accent(page, 712, 65);
            if (!pinned) MrUi.DragHandle(window, core, -175);
            OnWindowMounted?.Invoke(window, core, pinned);
            if (!withNav) return;
            nav = MrUi.Window("Điều hướng", transform, 740, 65, 1.55f);
            if (retainPose) nav.SetPositionAndRotation(priorNav.position, priorNav.rotation);
            else Position(nav, 1.55f, -18);
            MrUi.Button(nav, "Trang chủ", -286, 0, 132, Home);
            MrUi.Button(nav, "Học tập", -143, 0, 132, Learning);
            MrUi.Button(nav, "Thực hành", 0, 0, 132, PracticeMenu);
            MrUi.Button(nav, "Ứng dụng", 143, 0, 132, Applications);
            MrUi.Button(nav, "Hệ thống", 286, 0, 132, SystemPage);
        }

        void Position(RectTransform panel, float distance, float pitch)
        {
            var view = new Pose(core.Head.position, core.Head.rotation);
            var pose = MrWindowPlacement.InView(view, distance, pitch);
            panel.SetPositionAndRotation(pose.position, pose.rotation);
        }

        void QueueRecenter()
        {
            if (active && window) requestedRecenterFrame = Time.frameCount;
        }

        void LateUpdate()
        {
            MaintainGlobalActions();
            // GazePointer's existing hold binding also recenters head pose. Sample the new
            // pose on the next frame, after tracking has applied the new heading.
            if (requestedRecenterFrame < 0 || Time.frameCount <= requestedRecenterFrame) return;
            requestedRecenterFrame = -1;
            RecenterOpenWindow();
        }

        void RecenterOpenWindow()
        {
            if (!active || !window) return;
            Position(window, 1.55f, 2);
            if (nav) Position(nav, 1.55f, -18);
        }

        void Key(string label, float x, float y, float width, UnityAction action, bool primary = false, string icon = null)
            => MrUi.Button(page, label, x, y, width, action, primary, icon);

        void Welcome()
        {
            VisitNavigation("welcome", Welcome);
            OnScreenRouteChanged?.Invoke("H01");
            Page("Lăng Kính STEM 2.0", "Không gian học tập", false);
            M3.Icon("Lăng kính", page, "view_in_ar", 85, new Vector2(0, 8), MrUi.Cyan);
            Key("Bắt đầu", 0, -102, 238, Calibration, true);
        }

        void Calibration()
        {
            VisitNavigation("calibration", Calibration);
            OnScreenRouteChanged?.Invoke("H02");
            Page("Hiệu chỉnh", "Đặt máy ngang. Giữ chạm vùng trống để gọi lại bảng.", false);
            Key("Căn hướng nhìn", -164, 0, 290, () => { core.Fusion.Recenter(); Position(window, 1.55f, 2); });
            Key(core.Rig.IsMono ? "Chế độ hai mắt" : "Chế độ điện thoại", 164, 0, 290,
                () => { core.Rig.ToggleMono(); Calibration(); });
            Key("Vào trang chủ", -164, -101, 290, () => FinishSetup(false));
            Key("Bật camera và tiếp tục", 164, -101, 290, () => FinishSetup(true), true);
        }

        void FinishSetup(bool camera)
        {
            PlayerPrefs.SetInt(SetupKey, 1);
            PlayerPrefs.SetInt("mr01-camera", camera ? 1 : 0);
            PlayerPrefs.Save();
            if (camera) core.CameraMode.SetEnabled(true);
            // Setup has completed; Back in the lobby must not reopen setup.
            previousRoutes.Clear();
            currentRoute = null;
            currentRouteKey = null;
            Home();
        }

        void Home()
        {
            previousRoutes.Clear();
            currentRoute=null;
            VisitNavigation("home", Home);
            if (TryG13Home()) return;
            Page("Trang chủ", "Lăng Kính STEM 2.0",false);
            OnScreenRouteChanged?.Invoke("H03");
            MrUi.Tile(page, "Học tập", "school", -260, 6, 160, Learning, true);
            MrUi.Tile(page, "Thực hành", "science", -87, 6, 160, PracticeMenu);
            MrUi.Tile(page, "Ứng dụng", "apps", 87, 6, 160, Applications);
            MrUi.Tile(page, "Hệ thống", "settings", 260, 6, 160, SystemPage);
            string saved = PlayerPrefs.GetString(LessonKey);
            int detail = PlayerPrefs.GetInt(LessonDetailKey, 1);
            string name = FormatRecentLessonLabel(saved, detail);
            // Global action strip owns CAST/AURA, not another per-page button.
            Key(name.Length == 0 ? "Khám phá thư viện" : "Học tiếp · " + name, 0, -83, 565,
                () => { if (name.Length == 0) Learning(); else ShellContinueLesson(); });
            Key("Làm quen thao tác", 0, -138, 280, () => GoGuide(0));
        }

        void Learning()
        {
            VisitNavigation("learning", Learning);
            if (TryG13Learning()) return;
            OnScreenRouteChanged?.Invoke("H04");
            Page("Học tập", "Các môn học và mô hình");
            Key("Sinh học", -235, 12, 214, Biology, true);
            Key("Vật lý", 0, 12, 214, () => Enter("physics"));
            Key("Hóa học", 235, 12, 214, () => Enter("chemistry"));
            LessonPanel.SubjectIcon(page, "biology", new Vector2(-235,-75), 76);
            LessonPanel.SubjectIcon(page, "physics", new Vector2(0,-75), 76);
            LessonPanel.SubjectIcon(page, "chemistry", new Vector2(235,-75), 76);
            Key("Kho bài học", -151, -137, 246, OpenLibrary);
            Key("Mô hình Toán và Vật lý", 151, -137, 278, ShowModelGallery);
        }

        void Biology()
        {
            VisitNavigation("biology", Biology);
            if (TryG13Curriculum()) return;
            OnScreenRouteChanged?.Invoke("H05");
            Page("Thư viện Sinh học", "Cơ thể người  /  Hệ tuần hoàn");
            MrUi.Text(page, "CƠ QUAN\nHệ tuần hoàn\nCơ thể và cấu trúc", -242, -40, 228, 160, 22, MrUi.Muted, true);
            MrUi.Text(page, "Trái tim người\nMô hình 3D có thể xoay,\nchọn bộ phận và tách lớp.", 20, -34, 290, 161, 25, MrUi.White, true);
            LessonPanel.SubjectIcon(page, "biology", new Vector2(259, 5), 80);
            Key("Mở bài Trái tim", 244, -92, 230, () => Enter("biology", true), true);
            Key("Các cơ quan", -237, -130, 228, () => Enter("biology"));
        }

        void Enter(string id, bool heart = false, int biologyOrgan = 0)
        {
            var cat = core.Demos.Catalog;
            if (!cat.TryGet(cat.IndexOf(id), out var item)) return;
            int organ = heart ? 1 : biologyOrgan;
            if (id == "biology") lastBiologyOrgan = organ;
            core.InitialBiologyOrgan = organ;
            active = false;
            Clear();
            core.Demos.Enter(item);
        }

        void OpenLibrary()
        {
            VisitNavigation("library", OpenLibrary);
            Clear();
            library.Open();
        }
        void Applications()
        {
            VisitNavigation("apps", Applications);
            if (TryMountAuthoredApps != null && core)
            {
                var pose = window
                    ? new Pose(window.position, window.rotation)
                    : MrWindowPlacement.InView(new Pose(core.Head.position, core.Head.rotation), 1.55f, 2);
                Clear();
                var mounted = TryMountAuthoredApps(this, transform, pose, scale, pinned, NavigateBack);
                if (mounted)
                {
                    window = page = mounted;
                    return;
                }
            }
            Page("Ứng dụng", "Kho không gian và học liệu có sẵn");
            Key("Kho ứng dụng", -155, -26, 270, OpenLibrary, true);
            Key("AURA", 155, -26, 270, Aura);
        }
        public void OpenAuraWorkspace() => Aura();

        // Real single-shell actions invoked by Mr01LiveShellHost / Mr01RuntimeBinder (never enum-only stubs).
        public void ShellOpenHome() { if (core && library) Home(); }
        public void ShellOpenLearning() { if (core && library) Learning(); }
        public void ShellOpenPractice() { if (core && library) PracticeMenu(); }
        public void ShellOpenApps() { if (core && library) Applications(); }
        public void ShellOpenSystem() { if (core && library) SystemPage(); }
        public void ShellOpenAudioSettings() { if (core && library) { systemGroup = 1; SystemPage(); } }
        public void ShellOpenCalibration() { if (core && library) Calibration(); }
        public void ShellOpenLoupePractice() { if (core && library) GoGuide(GuideTitles.Length - 1); }
        public void ShellOpenCast() { if (core && library) Cast(); }
        public void ShellOpenLibrary() { if (core && library) OpenLibrary(); }
        public void ShellOpenAura() { if (core && library) Aura(); }
        public void ShellContinueLesson()
        {
            if (!core || !library) return;
            string saved = PlayerPrefs.GetString(LessonKey);
            int detail = PlayerPrefs.GetInt(LessonDetailKey, 1);
            switch (saved)
            {
                case "biology":
                    if(detail>=0 && detail<BioOrganCount)Enter("biology",biologyOrgan:detail);else Biology();
                    break;
                case "physics":
                case "chemistry":
                case "sandbox":
                    Enter(saved);
                    break;
                case "math":
                    ShowGalleryItem(Mathf.Clamp(detail, 0, GalleryAssets.Length - 1));
                    break;
                case "geography":
                    ShowGeographyItem(Mathf.Clamp(detail, 0, GeoNames.Length - 1));
                    break;
                case "english":
                    ShowExtendedSubject(0, detail);
                    break;
                case "history":
                    ShowExtendedSubject(1, detail);
                    break;
                default:
                    GoGuide(0);
                    break;
            }
        }

        static long AuraRoomClock => (long)(Time.realtimeSinceStartupAsDouble * 1000);

        internal bool RequestAuraSubjectRoom(string subject, System.Action presented)
        {
            if (!core || !library || !core.Demos || !core.Demos.AuraReady || auraSubject.Pending ||
                (subject != "math" && subject != "geography")) return false;

            if (core.Demos.Current == null)
            {
                if (!ShowAuraSubjectRoom(subject, expired: false)) return false;
                presented?.Invoke();
                return true;
            }
            if (!auraSubject.TryQueue(subject, AuraRoomClock, presented)) return false;
            core.Demos.ExitToLobby();
            return true;
        }

        bool FinishAuraSubjectRoom()
        {
            if (!auraSubject.Pending || !core || !active) return false;
            bool ready = core.Demos.AuraReady && core.Demos.Current == null &&
                !(core.Settings && core.Settings.IsOpen);
            if (!auraSubject.TryComplete(AuraRoomClock, ready, Application.isFocused,
                    out var subject, out var expired, out var presented) ||
                !ShowAuraSubjectRoom(subject, expired)) return false;
            presented?.Invoke();
            return true;
        }

        bool ShowAuraSubjectRoom(string subject, bool expired)
        {
            if (!expired && ShellOpenVerifiedSubjectRoom(subject)) return true;
            return OpenAuraStudyRoom(subject, expired
                ? "Chuyển phòng quá thời gian. Mở lại qua AURA để thử lại."
                : "Chưa mở được mô hình 3D. Học liệu AURA vẫn dùng ngoại tuyến.");
        }

        public bool ShellOpenVerifiedSubjectRoom(string subject)
        {
            if (!core || !library || !core.Demos.AuraReady || core.Demos.Current != null ||
                !Application.isFocused || (subject != "math" && subject != "geography")) return false;
            if (subject == "math")
            {
                if (!I13Prefab.Get("MR01_Math_OxyzAxes")) return false;
                ShowGalleryItem(1);
            }
            else
            {
                ShowGeographyItem(0);
            }
            if (!HasVerifiedGalleryModel(subject))
            {
                ClearGallery();
                return false;
            }
            Key("Học liệu AURA", 272, -65, 190, () => OpenAuraStudyRoom(subject));
            return true;
        }

        void Aura()
        {
            if (!core || !library || (window && window.GetComponent<AuraConsole>())) return;
            bool lobby = core.Demos.Current == null;
            VisitNavigation("aura", Aura);
            if (I13Prefab.Get(AuraWorkspace.PrefabKey))
            {
                var priorPose = window ? new Pose(window.position, window.rotation) : (Pose?)null;
                Clear();
                window = AuraWorkspace.Open(transform, Vector3.zero, NavigateBack, configureLan: GeminiPage);
                if (window)
                {
                    page = window;
                    if (priorPose.HasValue) window.SetPositionAndRotation(priorPose.Value.position, priorPose.Value.rotation);
                    else Position(window, 1.65f, lobby ? 2f : -8f);
                    if (!pinned) MrUi.DragHandle(window, core, -188);
                    OnWindowMounted?.Invoke(window, core, pinned);
                    OnScreenRouteChanged?.Invoke("A01");
                    return;
                }
            }
            Page("AURA", "Nói hoặc nhập câu hỏi. Xác nhận trước khi thực hiện lệnh.");
            Key("Mở bài Trái tim", -181, -50, 300, () => Enter("biology", true), true);
            Key("AURA qua Wi-Fi", 181, -50, 300, GeminiPage);
            var answer = MrUi.Text(page, "Thử: mở phòng vật lý hoặc lấy mô hình tim.", 34, 20, 570, 78);
            answer.richText = false;
            AuraConsole.Attach(page, answer, -124, showState: AuraCards.AddOrb(page, new Vector2(-314, 20)));
        }
        internal bool OpenAuraStudyRoom(string subject, string notice = null)
        {
            if (!core || !library || (subject != "math" && subject != "geography" && subject != "physics"))
                return false;
            VisitNavigation("aura-study:" + subject, () => OpenAuraStudyRoom(subject, notice));
            var (title, prompt, view) = subject switch
            {
                "math" => ("Toán", "Hệ tọa độ Oxyz là gì?", LessonView.MathOffline),
                "geography" => ("Địa lý", "Lớp vỏ Trái Đất nằm ở đâu?", LessonView.GeographyOffline),
                _ => ("Vật lý", GalleryExercises[0], LessonView.PhysicsOffline)
            };
            AuraCards.Card? card = subject == "physics" ? new AuraCards.Card(title, prompt, GalleryAnswers[0]) : null;
            Page(title, notice ?? "Học liệu AURA ngoại tuyến");
            var answer = MrUi.Text(page, prompt, 34, 23, 575, 100);
            answer.richText = false;
            Key("Xem lời giải", -133, -64, 214, () =>
            {
                AuraConsole.CancelIn(page);
                var text = card?.Answer;
                if (text == null && !AuraLibrary.TryGeneral(prompt, out text, subject)) return;
                answer.text = text;
                page.GetComponent<AuraConsole>().ReadLocalCard(text);
            });
            Key("Về AURA", 133, -64, 214, Aura);
            AuraConsole.Attach(page, answer, -130, studyRoom: subject, lessonCard: card,
                showState: AuraCards.AddOrb(page, new Vector2(-314, 23)));
            SetStudyView(view);
            return true;
        }
        void SystemPage()
        {
            VisitNavigation("system", SystemPage);
            Page("Hệ thống", "Chọn nhóm cài đặt để mở chức năng liên quan");
            OnScreenRouteChanged?.Invoke("U03");
            // V25.1 Progressive Disclosure: 4 clean group tabs covering Camera, Hands, Mic, Speaker, Window & Optics (0 lost actions).
            Key("Camera & Tay", -264, 22, 166, () => { systemGroup = 0; SystemPage(); }, primary: systemGroup == 0);
            Key("Mic & Loa", -88, 22, 166, () => { systemGroup = 1; SystemPage(); }, primary: systemGroup == 1);
            Key("Cửa sổ", 88, 22, 166, () => { systemGroup = 2; SystemPage(); }, primary: systemGroup == 2);
            Key("Kính & CĐ", 264, 22, 166, () => { systemGroup = 3; SystemPage(); }, primary: systemGroup == 3);

            if (systemGroup == 0)
            {
                bool camOn = core.CameraMode.WantsCamera || core.Passthrough.IsOn;
                bool bgVisible = core.Passthrough.BackgroundDisplayVisible;
                Key(camOn ? "Tắt camera 1×" : "Bật camera 1×", -165, -48, 290,
                    () => { core.CameraMode.SetEnabled(!camOn); SystemPage(); });
                Key(bgVisible ? "Đổi nền: Thực → Ảo" : "Đổi nền: Ảo → Thực", 165, -48, 290,
                    () => {
                        if (!core.Passthrough.IsOn) core.CameraMode.SetEnabled(true);
                        else core.Passthrough.ToggleBackgroundDisplay();
                        SystemPage();
                    });
                if(!core.HandsI10)
                {
                    MrUi.Text(page,"Không có mô-đun tay. Dùng chạm hoặc C120.",0,-116,640,40,18,MrUi.Muted);
                    return;
                }
                Key(core.HandsI10.Enabled ? "Tắt tay H09" : "Bật tay H09", -165, -116, 290,
                    () => { core.HandsI10.Toggle(); SystemPage(); });
                Key("Đổi nhãn trái/phải", 165, -116, 290,
                    () => { core.HandsI10.SwapLabels(); SystemPage(); });
            }
            else if (systemGroup == 1)
            {
                bool micEnabled = PlayerPrefs.GetInt(AuraMicDisabledKey, 0) == 0;
                bool speakerMuted = AudioListener.pause;
                bool handsFree = PlayerPrefs.GetInt(AuraWakePolicy.OptInKey, 0) != 0;
                string micMode = micEnabled ? (handsFree ? "Nghe rảnh tay khi đã cấp quyền" : "Nghe khi bấm") : "Đang tắt";
                MrUi.Text(page, $"Mic AURA: {micMode} · Loa: {(speakerMuted ? "Tắt tiếng" : "Sẵn sàng")} · Không ghi/lưu",
                    0, -24, 700, 32, 18, MrUi.Muted);
                Key(micEnabled ? "Tắt mic AURA" : "Bật mic AURA", -165, -88, 290, () => {
                    PlayerPrefs.SetInt(AuraMicDisabledKey, micEnabled ? 1 : 0);
                    PlayerPrefs.Save();
                    SystemPage();
                });
                Key(speakerMuted ? "Bật loa" : "Tắt tiếng loa", 165, -88, 290, () => {
                    AudioListener.pause = !speakerMuted;
                    SystemPage();
                });
                var probe = page.gameObject.AddComponent<AuraSpeakerProbe>();
                probe.Bind(MrUi.Text(page, "Chọn một phép thử. Xác nhận bằng âm thanh nghe được.",
                    0, -56, 700, 36, 16, MrUi.Muted));
                Key("Thử loa", -222, -146, 192, probe.TrySpeaker);
                Key("Thử clip", 0, -146, 192, probe.TryClip);
                Key("Thử TTS", 222, -146, 192, probe.TryTts);
            }
            else if (systemGroup == 2)
            {
                Key(pinned ? "Bỏ ghim cửa sổ" : "Ghim cửa sổ", -232, -58, 212, () => { pinned = !pinned; SystemPage(); });
                Key(compact ? "Phóng to bảng" : "Thu gọn bảng", 0, -58, 212, () => { compact = !compact; scale = compact ? .85f : 1f; SystemPage(); });
                Key("Gọi về trước mặt", 232, -58, 212, RecenterOpenWindow);
            }
            else
            {
                var cal = CardboardXR.Stereo.ViewerParams.LoadUserCalibration();
                MrUi.Text(page, $"SC-G15 · IPD {cal.interLensDistanceMeters * 1000f:F1}mm · SBS {cal.sbsScale:F2}× · k1={cal.distortionK1:F2}",
                    0, -18, 690, 30, 17, MrUi.Cyan);
                Key("Hiệu chỉnh hướng", -232, -56, 212, Calibration);
                var existingGrid = core.Head ? core.Head.GetComponentInChildren<CardboardXR.Stereo.StereoCalibrationGrid>(true) : null;
                bool gridOn = existingGrid != null && existingGrid.IsGridVisible;
                Key(gridOn ? "Tắt lưới SC-G15" : "Lưới chuẩn SC-G15", 0, -56, 212, () => {
                    CardboardXR.Stereo.StereoCalibrationGrid.MountOrToggle(core.Head);
                    SystemPage();
                }, primary: gridOn);
                var guard = core.GetComponent<CoreV25RuntimeGuard>();
                bool diagOn = guard && guard.DebugOverlayVisible;
                Key(diagOn ? "Tắt chẩn đoán" : "Bật chẩn đoán", 232, -56, 212, () => {
                    if (guard) guard.DebugOverlayVisible = !guard.DebugOverlayVisible;
                    SystemPage();
                });

                void ApplyCal(CardboardXR.Stereo.ViewerParams.OpticalCalibration next)
                {
                    CardboardXR.Stereo.ViewerParams.SaveUserCalibration(next);
                    if (core.Rig) core.Rig.Viewer = CardboardXR.Stereo.ViewerParams.ApplyUserCalibration(CardboardXR.Stereo.ViewerParams.ScG15, next);
                    SystemPage();
                }
                Key("IPD ±1mm", -255, -118, 156, () => {
                    cal.interLensDistanceMeters = cal.interLensDistanceMeters >= 0.068f ? 0.060f : cal.interLensDistanceMeters + 0.001f;
                    ApplyCal(cal);
                });
                Key("SBS ±3%", -85, -118, 156, () => {
                    cal.sbsScale = cal.sbsScale >= 1.09f ? 0.91f : cal.sbsScale + 0.03f;
                    ApplyCal(cal);
                });
                Key("Méo k1 ±0.02", 85, -118, 156, () => {
                    cal.distortionK1 = cal.distortionK1 >= 0.22f ? 0.08f : cal.distortionK1 + 0.02f;
                    ApplyCal(cal);
                });
                Key("Chuẩn SC-G15", 255, -118, 156, () => {
                    CardboardXR.Stereo.ViewerParams.ResetUserCalibration();
                    if (core.Rig) core.Rig.Viewer = CardboardXR.Stereo.ViewerParams.ScG15;
                    SystemPage();
                });
            }
        }
        void Cast()
        {
            VisitNavigation("cast", Cast);
            if (TryMountAuthoredCast != null && core && I10Classroom.Relay != null)
            {
                bool inLesson = core.Demos && core.Demos.Current != null;
                var pose = window
                    ? new Pose(window.position, window.rotation)
                    : MrWindowPlacement.InView(new Pose(core.Head.position, core.Head.rotation), 1.55f, 2);
                var retained = gallery && gallery.GetComponent<I10ClassroomContent>() ? gallery : null;
                if (retained) gallery = null;
                RectTransform mounted = null;
                try
                {
                    Clear();
                    mounted = TryMountAuthoredCast(this, transform, pose, scale, pinned, NavigateBack, inLesson);
                }
                finally { if (retained) gallery = retained; }
                if (mounted)
                {
                    window = page = mounted;
                    currentCastWindow = true;
                    return;
                }
            }
            ShowClassroom();
            currentCastWindow = window != null;
        }

        void PracticeMenu()
        {
            VisitNavigation("practice", PracticeMenu);
            if (TryG13Practice()) return;
            Page("Thực hành", "Làm quen thao tác trước khi vào bài học");
            Key("Làm quen thao tác", -180, -23, 322, () => GoGuide(0), true);
            Key("Thực hành tự do", 180, -23, 322, () => Enter("sandbox"));
        }
        static readonly string[] GuideTitles = { "Căn hướng nhìn", "Nhận diện hai tay", "Chỉ vào quả cầu",
            "Chụm chọn", "Chụm giữ và kéo", "Tách ngón thả vật", "Xoay cổ tay", "Hai tay phóng to",
            "Mở lòng bàn tay", "AURA trong bài học", "Mất dấu tay", "Khung kính lúp" };
        static readonly int[] GuideSteps = { -1, -1, 0, 1, 2, 3, 4, 5, 7, -1, 2, 5 };

        void GoGuide(int step)
        {
            VisitNavigation("guide:" + step, () => GoGuide(step));
            guide = step;
            if (GuideSteps[step] >= 0) practice.Reset(GuideSteps[step]);
            Practice();
        }

        void Practice()
        {
            int i = GuideSteps[guide];
            string mode = "H09 hoặc mô phỏng bằng cảm ứng / C120";
            Page(GuideTitles[guide], $"Bài {guide+1} / 12 · {mode}", false);
            OnScreenRouteChanged?.Invoke("L"+(guide+1).ToString("00"));
            if(!core.HandsI10)
            {
                MrUi.Text(page,"Chưa có H09. Chạm hoặc dùng C120 để quay lại.",0,0,640,65,20,MrUi.White);
                Key("Trở lại",-160,-94,220,PracticeMenu);
                Key("Thử lại",160,-94,220,()=>{RetryInputs();Practice();});
                return;
            }
            StartLivePractice();
            if (i < 0)
            {
                if (guide == 0)
                {
                    MrUi.Text(page, "Nhìn thẳng và căn lại hướng nhìn.", 0, 0, 650, 44);
                    Key("Căn hướng nhìn", 0, -68, 260, () => {
                        core.Fusion.Recenter();
                        Position(window, 1.55f, 2);
                        core.HandsI10.ConfirmPracticeAlignment();
                    }, true);
                }
                else if (guide == 1)
                {
                    var handCount=MrUi.Text(page,"Đưa cả hai tay vào vùng nhìn và chọn Kiểm tra tay.",0,0,650,50,21,MrUi.White);
                    Key("Kiểm tra tay",0,-68,270,()=>{
                        int seen=core.HandsI10 ? core.HandsI10.AuraHandsSeen : 0;
                        handCount.text=seen>=2?"Đang thấy hai tay.":seen==1?"Đang thấy một tay.":"Chưa nhận thấy tay.";
                    },true);
                }
                else
                {
                    var prompt = MrUi.Text(page, "AURA, xoay khối hộp", 0, 23, 660, 48);
                    prompt.richText = false;
                    Key("Xác nhận xoay", -130, -45, 220, core.HandsI10.ConfirmPracticeRotation, true);
                    Key("Mở bài Trái tim", 130, -45, 220, () => Enter("biology", true));
                    AuraConsole.Attach(page, prompt, -109, practiceOnly: true);
                }
            }
            else
            {
                var size = new Vector2(guide == 11 ? 76 : 44, 44) * practice.Scale;
                var block = M3.Surface("Khối luyện tập", page, new Vector2(practice.Position*120, 13),
                    size, practice.Paused ? new Color32(248,184,90,255) : MrUi.Cyan, 7);
                block.rectTransform.localRotation = Quaternion.Euler(0,0,practice.Angle);
                bool held = practice.Phase == PracticeSession.State.Held;
                bool holdStep = i == 2 || i == 3 || i == 5;
                string action = practice.Phase == PracticeSession.State.Lost ? "Tìm lại tay" :
                    practice.Phase == PracticeSession.State.Found || holdStep && !held ? "Nắm vật" :
                    practice.Phase == PracticeSession.State.Confirm ? "Xác nhận" : Actions[i];
                MrUi.Text(page, practice.Feedback, 0, -40, 696, 37, 21, MrUi.Muted);
                Key("Thử lại", -246, -96, 206, () => GoGuide(guide));
                Key(action, 0, -96, 234, () => {
                    if (practice.Phase == PracticeSession.State.Lost) practice.Found();
                    else practice.Act();
                    Practice();
                }, true);
                if (guide == 10 && held) Key("Mô phỏng mất dấu", 246, -96, 206, () => { practice.Lost(); Practice(); });
            }
            Key(guide == 0 ? "Thực hành" : "Trước", -237, -151, 189,
                () => { if (guide == 0) PracticeMenu(); else GoGuide(guide-1); });
            Key("Bỏ qua", 0, -151, 184, PracticeMenu);
            Key(guide == 11 ? "Kết thúc" : "Tiếp theo", 237, -151, 189,
                () => { if (guide == 11) PracticeMenu(); else GoGuide(guide+1); });
        }

        void StartLivePractice()
        {
            livePractice = new GameObject("Bài thực hành H09");
            livePractice.transform.SetParent(transform, false);
            var target = new GameObject("Khối luyện tập");
            target.transform.SetParent(livePractice.transform, false);
            target.transform.SetPositionAndRotation(window.position + window.up * .06f - window.forward * .19f, window.rotation);
            var model = target.AddComponent<I10HandTarget>();
            model.AllowDepthMotion = true;
            var shape = GameObject.CreatePrimitive(guide==2 ? PrimitiveType.Sphere : PrimitiveType.Cube);
            shape.transform.SetParent(target.transform, false);
            shape.transform.localScale = new Vector3(.14f, .14f, .14f);
            var part = shape.AddComponent<CardboardXR.Interaction.ScreenHoldTarget>();
            var renderer = shape.GetComponent<Renderer>();
            var practiceMat = Resources.Load<Material>("I13/UrpPracticeLit");
            if (practiceMat != null) renderer.sharedMaterial = practiceMat;
            var color = new MaterialPropertyBlock();
            color.SetColor("_BaseColor", MrUi.Cyan);
            renderer.SetPropertyBlock(color);
            part.BeginHold = () => {
                color.SetColor("_BaseColor", new Color(1f, .72f, .25f));
                renderer.SetPropertyBlock(color);
            };
            Transform destination = null;
            if (guide == 5)
            {
                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.GetComponent<Collider>().enabled = false;
                if (practiceMat != null) marker.GetComponent<Renderer>().sharedMaterial = practiceMat;
                destination = marker.transform;
                destination.SetParent(livePractice.transform, false);
                destination.position = target.transform.position + window.right * .23f;
                destination.localScale = Vector3.one * .045f;
            }
            if (guide == 0 || guide == 1 || guide == 8 || guide == 10)
                shape.GetComponent<MeshRenderer>().enabled = false;
            practiceResult = MrUi.Text(page, "Chờ bằng chứng thao tác H09", 0, 59, 500, 32, 18, MrUi.Cyan);
            core.HandsI10.BeginPractice(guide + 1, model, part, destination);
        }
    }
}
