// SPEC §13–14. Состояния игровой сессии и управление паузой.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;
using MOZA;

namespace Nook
{
    [DefaultExecutionOrder(40)]
    [RequireComponent(typeof(InputMapper), typeof(CarController))]
    public sealed partial class GameMenu : MonoBehaviour
    {
        internal enum Screen { Title, Playing, Paused, Settings, Controls, Tuning, Finished, Confirm, DebugTools, Options, PlatformTest, PlatformCentering }

        private const string Room = "NookRoom";
        private const string DrivingRange = "NookDriving";
        private const string Volume = "Nook.MasterVolume";
        private static bool resumeAfterReload, freeModeAfterReload;
        private static bool resetRequiresRelease;
        private float resetHoldSeconds;
        private bool startFreeMode;
        private Screen screen;
        private Screen menuParent;
        private Screen confirmationReturn;
        private Screen debugReturn;
        private Action confirmed;
        private string confirmationText;
        private string confirmationDetail;
        private CarController car;
        private SuctionController suction;
        private WinchController winch;
        private InputMapper input;
        private RoomPuzzle puzzle;
        private WorkshopRoute workshop;
        private Canvas routeHintCanvas;
        private RectTransform routeHintCard;
        private CanvasGroup routeHintOpacity;
        private Text routeHintText;
        private EquipmentGuide.Tool? currentGuide;
        private RectTransform guideSheet;
        private InputSource guideSource;
        private bool guideThrottle, refreshGuide;
        private string routeObjective;
        private float routeObjectiveAge;
        private float secondsSinceRouteHint;
        private float routeHintAge;
        private bool routeObjectiveShown;
        private bool harpoonGuideShown, suctionGuideShown;
        private bool routeHintInHeadset;
        private Camera view;
        private SeatedView seatedView;
        private TitleFlythrough flythrough;
        private Image titleShotFade;
        private Image playFade;
        private bool titleBackground, startingGame;
        private StandFeedback stand;
        private InputAction menuAction;
        private InputAction menuNavigation;
        private Vector2 keyboardPulse;
        private InputAction debugMenuAction;
        private InputActionRebindingExtensions.RebindingOperation rebind;
        private InputAction sdkRebindAction;
        private Canvas canvas;
        private CanvasScaler scaler;
        private EventSystem events;
        private InputSystemUIInputModule desktopInput;
        private MenuView layout;
        private GameObject[] controllerLines;
        private readonly List<XRDisplaySubsystem> displays = new();
        private float priorScale = 1f;
        private bool ownPause;
        private bool completed;
        private bool finishing;
        private bool xr, headsetActive;
        private Pose? headsetMenuAnchor;
        private bool alignInitialTitle = true;
        private int page;
        private int tuningPage = -1;
        private bool menuRequested;
        private bool debugMenuRequested;
        private Vector2 lastNavigation;
        private float nextNavigation;
        private string lastDeviceStatus;

        internal Screen CurrentScreen => screen;
        internal bool IsRebinding => rebind != null;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != Room && scene.name != DrivingRange) return;
#if UNITY_EDITOR
            if (Application.isBatchMode && Array.IndexOf(Environment.GetCommandLineArgs(), "-nook-test-menu") < 0) return;
#endif
            var car = FindFirstObjectByType<CarController>();
            if (car && !car.GetComponent<GameMenu>()) car.gameObject.AddComponent<GameMenu>();
        }

        private void Awake()
        {
            car = GetComponent<CarController>();
            suction = GetComponent<SuctionController>();
            winch = GetComponent<WinchController>();
            input = GetComponent<InputMapper>();
            stand = GetComponent<StandFeedback>();
            vest = GetComponent<VestFeedback>() ?? gameObject.AddComponent<VestFeedback>();
            view = GetComponentInChildren<Camera>();
            controllerLines = Array.ConvertAll(Array.FindAll(GetComponentsInChildren<CurveVisualController>(true),
                line => line.gameObject.activeSelf), line => line.gameObject);
            seatedView = GetComponent<SeatedView>();
            if (seatedView) seatedView.TrackingSpaceInitialized += AlignTitleWithInitialTracking;
            flythrough = new TitleFlythrough(view);
            puzzle = FindFirstObjectByType<RoomPuzzle>();
            workshop = FindFirstObjectByType<WorkshopRoute>();
            if (workshop) workshop.Begin(car);
            AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(Volume, .85f));

            menuAction = new InputAction("Menu", InputActionType.Button);
            menuAction.AddBinding("<Keyboard>/escape");
            menuAction.AddBinding("<Gamepad>/start");
            menuAction.AddBinding("<XRController>{LeftHand}/menuButton");
            menuAction.AddBinding("<XRController>{RightHand}/secondaryButton");
            menuAction.performed += context =>
            {
                if (context.control.device is not Keyboard || CanReadMenuKeyboard) menuRequested = true;
            };
            menuAction.Enable();
            InitializeOptions();
            menuNavigation = new InputAction("Menu keyboard navigation", InputActionType.PassThrough, expectedControlType: "Vector2");
            menuNavigation.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            menuNavigation.performed += context =>
            {
                var direction = context.ReadValue<Vector2>();
                if (direction != Vector2.zero && CanReadMenuKeyboard && screen != Screen.Playing && rebind == null)
                    keyboardPulse = direction;
            };
            menuNavigation.Enable();
            debugMenuAction = new InputAction("Debug menu", InputActionType.Button, "<Keyboard>/d");
            debugMenuAction.performed += RequestDebugMenu;
            debugMenuAction.Enable();

            var canvasObject = new GameObject("Nook menu", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.SetActive(false);
            canvasObject.layer = LayerMask.NameToLayer("UI");
            canvas = canvasObject.GetComponent<Canvas>();
            canvas.sortingOrder = 100;
            scaler = canvasObject.GetComponent<CanvasScaler>();

            var eventObject = new GameObject("Nook menu input");
            eventObject.SetActive(false);
            events = eventObject.AddComponent<EventSystem>();
            events.sendNavigationEvents = false; // UpdateMenuNavigation dispatches menu actions.
            desktopInput = eventObject.AddComponent<InputSystemUIInputModule>();
            desktopInput.AssignDefaultActions();
            desktopInput.deselectOnBackgroundClick = false;
            desktopInput.move = desktopInput.submit = desktopInput.cancel = null;
            layout = new MenuView(canvas.transform, events) { ClickSound = () => menuVoice.PlayOneShot(clickTone, Options.menuSound) };
            var start = resumeAfterReload || gameObject.scene.name == DrivingRange ? Screen.Playing : Screen.Title;
            if (resumeAfterReload && workshop)
            {
                if (freeModeAfterReload) workshop.BeginFreeDrive();
                else workshop.PlaceAtStart();
            }
            resumeAfterReload = freeModeAfterReload = false;
            titleBackground = start == Screen.Title;
            headsetActive = HasXR();
            ApplyGraphics();
            SetScreen(start);
        }

        private void Update() => UpdateInterface(HasXR());

        internal void UpdateInterface(bool display)
        {
            bool changedDisplay = headsetActive != display;
            headsetActive = display;
            if (changedDisplay) ApplyGraphics();
            bool capturingKey = waitingKey != null;
            UpdateOptions();
            if (capturingKey)
            {
                if (waitingKey != null && ReadMenuCancel()) CancelKey();
                return;
            }
            if (IsPlatformScreen(screen) && stand) layout.ShowReadings(stand.PlatformOperationStatus);
            input.SetHeadsetActive(display);
            if (!finishing) flythrough.Update(titleBackground && !display, Time.unscaledDeltaTime);
            UpdateTitleShotFade();
            if (startingGame || finishing) return;
            if (UpdateProgressReset(Application.isFocused && Keyboard.current?.deleteKey.isPressed == true,
                Time.unscaledDeltaTime)) return;
            if (display != xr && screen != Screen.Playing)
            {
                ConfigureCanvas(display);
                if (rebind == null) Refresh();
            }
            if (screen != Screen.Playing)
            {
                desktopInput.enabled = CanReadMenuKeyboard;
            }
            if (ReadMenuCancel())
            {
                menuRequested = false;
                if (rebind != null) { rebind.Cancel(); return; }
                Back();
                return;
            }
            if (sdkRebindAction != null && MozaWheelInput.IsConnected)
            {
                int button = MozaWheelInput.GetAnyButtonDown();
                if (button > 0)
                {
                    var operation = rebind;
                    bool accepted = input.SaveMozaSuctionButton(sdkRebindAction, button);
                    FinishRebind(operation, accepted ? "Привязка сохранена" : "Эта кнопка или ось уже используется");
                    return;
                }
            }
            if (debugMenuRequested)
            {
                debugMenuRequested = false;
                if (rebind == null && !car.IsRespawning)
                {
                    if (screen == Screen.DebugTools) Back();
                    else
                    {
                        debugReturn = screen;
                        SetScreen(Screen.DebugTools);
                    }
                }
            }
            if (screen == Screen.Playing && ReadSeatRecenter()) seatedView?.Recenter();
            if (screen != Screen.Playing && rebind == null)
            {
                UpdateMenuNavigation();
                UpdateDeviceStatus();
            }
            if (screen == Screen.Playing && !completed && (workshop ? !workshop.IsFreeMode && workshop.Stage == WorkshopRoute.Phase.FreeDrive : puzzle && puzzle.Completed) && !car.IsRespawning && !car.IsFalling)
            {
                completed = true;
                if (workshop && workshop.rally.toyControls) StartCoroutine(ShowGarageFinish());
                else SetScreen(Screen.Finished);
            }
        }

        private IEnumerator ShowGarageFinish()
        {
            finishing = true;
            SetScreen(Screen.Finished);
            canvas.gameObject.SetActive(false);
            events.gameObject.SetActive(false);
            const float duration = 2.4f;
            for (float time = 0f; time < duration; time += Time.unscaledDeltaTime)
            {
                if (headsetActive) flythrough.Update(false, 0f);
                else flythrough.ShowFinish(time / duration);
                yield return null;
            }
            flythrough.Update(false, 0f);
            finishing = false;
            menuRequested = debugMenuRequested = false;
            canvas.gameObject.SetActive(true);
            events.gameObject.SetActive(true);
            layout.SelectFirst();
        }

        private static bool CanReadMenuKeyboard =>
#if UNITY_EDITOR
            true;
#else
            Application.isFocused;
#endif

        private bool ReadMenuCancel() => menuRequested || ((headsetActive || CanReadMenuKeyboard) &&
            (MozaWheelInput.GetButtonDown(MozaButton.B) || MozaWheelInput.GetButtonDown(MozaButton.Menu) ||
            MozaWheelInput.GetButtonDown(MozaButton.Start) || input.FlightPressedThisFrame(6) ||
            (screen != Screen.Playing && input.FlightPressedThisFrame(2)) || Gamepad.current?.buttonEast.wasPressedThisFrame == true));

        private void UpdateMenuNavigation()
        {
            if (!xr && !CanReadMenuKeyboard) return;
            var keyboard = CanReadMenuKeyboard ? Keyboard.current : null;
            var pad = Gamepad.current;
            Vector2 direction = keyboard != null ? keyboardPulse : Vector2.zero;
            if (direction == Vector2.zero && keyboard != null)
                direction = new Vector2(Axis(keyboard.rightArrowKey.isPressed, keyboard.leftArrowKey.isPressed),
                    Axis(keyboard.upArrowKey.isPressed, keyboard.downArrowKey.isPressed));
            keyboardPulse = Vector2.zero;
            if (direction == Vector2.zero)
                direction = new Vector2(
                    Axis(WheelHeld(MozaButton.DpadRight) || WheelHeld(MozaButton.RightDpadRight),
                        WheelHeld(MozaButton.DpadLeft) || WheelHeld(MozaButton.RightDpadLeft)),
                    Axis(WheelHeld(MozaButton.DpadUp) || WheelHeld(MozaButton.RightDpadUp),
                        WheelHeld(MozaButton.DpadDown) || WheelHeld(MozaButton.RightDpadDown)));
            if (direction == Vector2.zero && pad != null) direction = pad.dpad.ReadValue();
            direction = direction.sqrMagnitude < .36f ? Vector2.zero :
                Mathf.Abs(direction.x) > Mathf.Abs(direction.y) ? Vector2.right * Mathf.Sign(direction.x) :
                Vector2.up * Mathf.Sign(direction.y);

            float now = Time.unscaledTime;
            if (direction != Vector2.zero && (direction != lastNavigation || now >= nextNavigation))
            {
                if (!events.currentSelectedGameObject) layout.SelectFirst();
                var move = new AxisEventData(events) { moveVector = direction };
                move.moveDir = direction.x > 0f ? MoveDirection.Right : direction.x < 0f ? MoveDirection.Left :
                    direction.y > 0f ? MoveDirection.Up : MoveDirection.Down;
                ExecuteEvents.Execute(events.currentSelectedGameObject, move, ExecuteEvents.moveHandler);
                nextNavigation = now + (direction != lastNavigation ? .36f : .12f);
            }
            lastNavigation = direction;

            if (MozaWheelInput.GetButtonDown(MozaButton.A) || input.FlightPressedThisFrame(1) ||
                pad?.buttonSouth.wasPressedThisFrame == true || keyboard?.enterKey.wasPressedThisFrame == true ||
                keyboard?.numpadEnterKey.wasPressedThisFrame == true)
            {
                if (!events.currentSelectedGameObject) layout.SelectFirst();
                ExecuteEvents.Execute(events.currentSelectedGameObject, new BaseEventData(events), ExecuteEvents.submitHandler);
            }
        }

        private static float Axis(bool positive, bool negative) => (positive ? 1f : 0f) - (negative ? 1f : 0f);
        private static bool WheelHeld(MozaButton button) => MozaWheelInput.GetButton(button) || MozaWheelInput.GetButtonDown(button);

        private void UpdateDeviceStatus()
        {
            if (screen == Screen.Options && sectionName == VestSection) layout.ShowDevices(vest.Status);
            if (screen == Screen.Tuning && (tuningPage is 0 or 1 or 2 or 12))
            {
                var stick = input.FlightAim;
                layout.ShowReadings($"Руль {MozaWheelInput.Steering:F2} · газ {MozaWheelInput.Throttle:F2} · тормоз {MozaWheelInput.Brake:F2}\n" +
                    $"{input.FlightName} X {stick.x:F2} · Y {stick.y:F2} · кнопки " +
                    $"{(input.FlightPressed(1) ? "1 " : "")}{(input.FlightPressed(2) ? "2 " : "")}{(input.FlightPressed(3) ? "3" : "")}\n" +
                    MozaStatus());
            }
            if (screen != Screen.Title && screen != Screen.Paused && screen != Screen.Controls && screen != Screen.Tuning) return;
            if (!xr && input.Source != InputSource.Stand && !input.UsesAutomaticSource) return;
            string wheel = MozaWheelInput.IsConnected ? "MOZA подключён" : "MOZA не найден";
            string throttle = input.FlightConnected ? $"{input.FlightName} подключён" : "Джойстик не найден";
            layout.ShowDevices($"{wheel} · {throttle}");
            string status = $"Nook input: {input.Source}, XR={xr}, {wheel} ({MozaWheelInput.LastError}), {throttle}";
            if (status == lastDeviceStatus) return;
            lastDeviceStatus = status;
            Debug.Log(status);
        }

        private static string MozaStatus()
        {
            if (MozaWheelInput.LastError != mozaAPI.ERRORCODE.NOINSTALLSDK)
                return $"MOZA SDK · {MozaWheelInput.LastError}";
            return Application.platform is RuntimePlatform.WindowsPlayer or RuntimePlatform.WindowsEditor
                ? "MOZA · SDK не запущен"
                : "MOZA · подключение руля доступно в Windows";
        }

        private void RequestDebugMenu(InputAction.CallbackContext context)
        {
            if (context.control.device is Keyboard keyboard && keyboard.ctrlKey.isPressed &&
                keyboard.altKey.isPressed && keyboard.shiftKey.isPressed)
                debugMenuRequested = true;
        }

        private void AlignTitleWithInitialTracking()
        {
            if (alignInitialTitle && xr && screen == Screen.Title)
            {
                headsetMenuAnchor = null;
                ConfigureCanvas(true);
            }
            alignInitialTitle = false;
        }

        private bool HasXR()
        {
            SubsystemManager.GetSubsystems(displays);
            foreach (var display in displays)
                if (display.running) return true;
            return false;
        }

        private void LateUpdate() => UpdateRouteHint(Time.unscaledDeltaTime);

        internal void UpdateRouteHint(float elapsed)
        {
            if (!workshop) return;
            bool playing = screen == Screen.Playing && !startingGame;
            workshop.ShowHighlights(playing);
            if (!playing || workshop.Stage == WorkshopRoute.Phase.FreeDrive)
            {
                if (routeHintCanvas) routeHintCanvas.enabled = false;
                return;
            }

            routeHintAge += elapsed;
            secondsSinceRouteHint += elapsed;
            if (workshop.HasBattery && !suctionGuideShown)
            {
                suctionGuideShown = harpoonGuideShown = true;
                ShowEquipment(EquipmentGuide.Tool.Suction);
            }
            else if (workshop.HasHarpoon && !harpoonGuideShown)
            {
                harpoonGuideShown = true;
                ShowEquipment(EquipmentGuide.Tool.Winch);
            }

            workshop.CheckControlHintTimeout(secondsSinceRouteHint);
            string objective = workshop.Objective;
            if (objective != routeObjective)
            {
                routeObjective = objective;
                routeObjectiveAge = 0f;
                routeObjectiveShown = false;
            }
            else routeObjectiveAge += elapsed;

            if (!routeObjectiveShown && (workshop.ControlHintReady || routeObjectiveAge >= 30f))
            {
                ShowRouteHint(objective);
                routeObjectiveShown = true;
            }
            if (!routeHintCanvas) return;
            float duration = currentGuide.HasValue ? 16f : 9f;
            if (routeHintAge >= duration)
            {
                routeHintCanvas.enabled = false;
                return;
            }

            if (currentGuide.HasValue && (refreshGuide || guideSource != input.Source || guideThrottle != input.GuideUsesThrottle()))
                DrawEquipment();
            if (routeHintInHeadset != headsetActive) PlaceRouteHint(headsetActive);
            float visibility = Mathf.Min(Mathf.Clamp01(routeHintAge / .42f), Mathf.Clamp01((duration - routeHintAge) / .32f));
            float slide = 1f - Mathf.Pow(1f - visibility, 3f);
            Vector2 resting = headsetActive ? new Vector2(220f, -135f) : new Vector2(28f, -28f);
            if (headsetActive && currentGuide.HasValue) resting = new Vector2(105f, -78f);
            routeHintCard.anchoredPosition = resting - Vector2.right * ((1f - slide) * (resting.x + routeHintCard.rect.width));
            routeHintOpacity.alpha = visibility;
            routeHintCanvas.enabled = true;
        }

        private void ShowRouteHint(string message)
        {
            if (!routeHintCanvas) CreateRouteHint();
            if (currentGuide.HasValue)
            {
                ClearGuide();
                currentGuide = null;
                routeHintCard.sizeDelta = new Vector2(455f, 135f);
                routeHintText.rectTransform.offsetMin = new Vector2(22f, 14f);
                routeHintText.rectTransform.offsetMax = new Vector2(-18f, -14f);
                routeHintText.resizeTextForBestFit = false;
                routeHintText.fontSize = 22;
            }
            routeHintText.text = message;
            routeHintAge = 0f;
            secondsSinceRouteHint = 0f;
        }

        private void ShowEquipment(EquipmentGuide.Tool tool)
        {
            if (!routeHintCanvas) CreateRouteHint();
            currentGuide = tool;
            DrawEquipment();
            routeHintAge = secondsSinceRouteHint = 0f;
        }

        private void DrawEquipment()
        {
            ClearGuide();
            routeHintCard.sizeDelta = EquipmentGuide.Size;
            guideSheet = EquipmentGuide.Draw(routeHintCard, input, currentGuide.Value, routeHintText);
            guideSource = input.Source;
            guideThrottle = input.GuideUsesThrottle();
            refreshGuide = false;
        }

        private void ClearGuide()
        {
            if (!guideSheet) return;
            guideSheet.gameObject.SetActive(false);
            Destroy(guideSheet.gameObject);
        }

        private void CreateRouteHint()
        {
            var root = new GameObject("Route hint", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            root.layer = LayerMask.NameToLayer("UI");
            routeHintCanvas = root.GetComponent<Canvas>();
            routeHintCanvas.sortingOrder = 20;
            var hintScaler = root.GetComponent<CanvasScaler>();
            hintScaler.referenceResolution = new Vector2(1440f, 900f);
            var card = new GameObject("Hint card", typeof(RectTransform), typeof(Image), typeof(CanvasGroup), typeof(Shadow));
            card.layer = root.layer;
            routeHintCard = (RectTransform)card.transform;
            routeHintCard.SetParent(root.transform, false);
            routeHintCard.anchorMin = routeHintCard.anchorMax = routeHintCard.pivot = new Vector2(0f, 1f);
            routeHintCard.sizeDelta = new Vector2(455f, 135f);
            var paper = card.GetComponent<Image>();
            paper.color = MenuView.Cream;
            paper.raycastTarget = false;
            var shadow = card.GetComponent<Shadow>();
            shadow.effectColor = new Color(.07f, .09f, .06f, .4f);
            shadow.effectDistance = new Vector2(0f, -5f);
            routeHintOpacity = card.GetComponent<CanvasGroup>();
            routeHintOpacity.blocksRaycasts = false;

            var rule = new GameObject("Wood trim", typeof(RectTransform), typeof(Image));
            rule.layer = root.layer;
            var trim = (RectTransform)rule.transform;
            trim.SetParent(routeHintCard, false);
            trim.anchorMin = Vector2.zero;
            trim.anchorMax = Vector2.up;
            trim.pivot = new Vector2(0f, .5f);
            trim.sizeDelta = new Vector2(5f, 0f);
            var trimImage = rule.GetComponent<Image>();
            trimImage.color = MenuView.Wood;
            trimImage.raycastTarget = false;

            var label = new GameObject("Objective", typeof(RectTransform), typeof(Text));
            label.layer = root.layer;
            var rect = (RectTransform)label.transform;
            rect.SetParent(routeHintCard, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(22f, 14f);
            rect.offsetMax = new Vector2(-18f, -14f);
            routeHintText = label.GetComponent<Text>();
            routeHintText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            routeHintText.fontSize = 22;
            routeHintText.alignment = TextAnchor.MiddleLeft;
            routeHintText.color = MenuView.Ink;
            routeHintText.raycastTarget = false;
            PlaceRouteHint(headsetActive);
        }

        private void PlaceRouteHint(bool inHeadset)
        {
            routeHintInHeadset = inHeadset;
            var rect = (RectTransform)routeHintCanvas.transform;
            var hintScaler = routeHintCanvas.GetComponent<CanvasScaler>();
            if (inHeadset)
            {
                routeHintCanvas.renderMode = RenderMode.WorldSpace;
                routeHintCanvas.worldCamera = view;
                rect.SetParent(view.transform, false);
                rect.localPosition = Vector3.forward * 1.15f;
                rect.localRotation = Quaternion.identity;
                rect.localScale = Vector3.one * .0009f;
                rect.sizeDelta = new Vector2(1440f, 900f);
            }
            else
            {
                rect.SetParent(null, false);
                rect.localScale = Vector3.one;
                routeHintCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                routeHintCanvas.worldCamera = null;
                hintScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                hintScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            }
        }

        private void ConfigureCanvas(bool inHeadset)
        {
            xr = inHeadset;
            if (!inHeadset)
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.worldCamera = null;
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1440, 900) / Options.menuSize;
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            }
            else
            {
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = view;
                scaler.dynamicPixelsPerUnit = 1f;
                var rect = (RectTransform)canvas.transform;
                rect.sizeDelta = new Vector2(1440f, 900f);
                float distance = view.transform.lossyScale.x * Options.menuDistance;
                rect.localScale = Vector3.one * (distance / 1250f * Options.menuSize);
                var eye = view.transform;
                headsetMenuAnchor ??= new Pose(eye.position + eye.forward * distance, eye.rotation);
                Pose anchor = headsetMenuAnchor.Value;
                rect.SetPositionAndRotation(anchor.position, anchor.rotation);
            }
        }

        private void Back()
        {
            switch (screen)
            {
                case Screen.Playing:
                    if (gameObject.scene.name == Room) SetScreen(Screen.Paused);
                    break;
                case Screen.Paused: SetScreen(Screen.Playing); break;
                case Screen.Options:
                    if (displayPending) RevertDisplay();
                    if (sectionName == VestSection) OpenOptions("Стенд");
                    else if (sectionName == "Служебные кнопки") SetScreen(Screen.Controls);
                    else if (sectionName is "Монитор" or "Качество") OpenOptions("Экран и графика");
                    else if (sectionName == "Обучение" && handbookFromJournal) OpenOptions("Журнал", journalFromPause);
                    else if (sectionName == "Обучение" || (sectionName == "Журнал" && !journalFromPause)) OpenOptions("Игра");
                    else if (sectionName == "Журнал" && journalFromPause) SetScreen(Screen.Paused);
                    else SetScreen(Screen.Settings);
                    break;
                case Screen.Settings: SetScreen(menuParent); break;
                case Screen.Controls:
                    if (page < 0) SetScreen(Screen.Settings);
                    else { page = -1; Refresh(); }
                    break;
                case Screen.Tuning:
                    page = -1;
                    if (tuningPage >= 4) OpenOptions("Стенд"); else SetScreen(Screen.Controls);
                    break;
                case Screen.Confirm: SetScreen(confirmationReturn); break;
                case Screen.PlatformTest:
                case Screen.PlatformCentering: OpenOptions("Стенд"); break;
                case Screen.Finished: SetScreen(Screen.Playing); break;
                case Screen.DebugTools: SetScreen(debugReturn); break;
            }
        }

        private static bool IsPlatformScreen(Screen value) => value is Screen.PlatformTest or Screen.PlatformCentering;

        internal void SetScreen(Screen next)
        {
            if (vest) vest.Silence();
            if (next != screen) resetHoldSeconds = 0f;
            bool opening = screen == Screen.Playing || !canvas.gameObject.activeSelf;
            if (IsPlatformScreen(screen) && next != screen && stand) stand.StopPlatformOperation();
            if (next != Screen.Title) alignInitialTitle = false;
            screen = next;
            if (next == Screen.Playing && workshop) workshop.Begin(car);
            keyboardPulse = lastNavigation = Vector2.zero;
            bool showing = next != Screen.Playing;
            if (showing && stand) stand.SetGameplayActive(false);
            foreach (var line in controllerLines) if (line) line.SetActive(!showing);
            if (showing && !ownPause)
            {
                priorScale = Time.timeScale;
                ownPause = true;
                Time.timeScale = 0f;
                input.SetSuspended(true);
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            if (!showing)
            {
                refreshGuide = true;
                titleBackground = false;
                flythrough.Update(false, 0f);
                UpdateTitleShotFade();
                if (!startingGame) EnableGameplay();
            }
            canvas.gameObject.SetActive(showing);
            if (!showing)
            {
                headsetMenuAnchor = null;
                events.gameObject.SetActive(false);
                return;
            }
            if (opening || xr != headsetActive) ConfigureCanvas(headsetActive);
            events.gameObject.SetActive(true);
            Refresh();
        }

        private void EnableGameplay()
        {
            ReleasePause();
            if (stand) stand.SetGameplayActive(true);
        }

        private void ReleasePause()
        {
            if (!ownPause) return;
            ownPause = false;
            Time.timeScale = priorScale;
            if (input) input.SetSuspended(false);
        }

        private void Refresh()
        {
            layout.Begin(screen == Screen.Title && !xr, xr);
            switch (screen)
            {
                case Screen.Title:
                    layout.Header("Nook");
                    layout.Button("Играть", BeginGame, true);
                    if (workshop && WorkshopRoute.FreeModeUnlocked)
                        layout.Button("Свободный режим", () => { startFreeMode = true; BeginGame(); });
                    layout.Button("Настройки", OpenSettings);
                    layout.Button("Выход", () => Confirm("Выйти из игры?", Quit));
                    layout.TitleCornerNote("Зажмите Delete для сброса прогресса.");
                    break;
                case Screen.Paused:
                    layout.Header("Пауза");
                    layout.Button("Продолжить", () => SetScreen(Screen.Playing), true);
                    layout.Button("Вернуться к чекпоинту", RequestCheckpoint);
                    if (workshop || puzzle) layout.Button("Журнал задания", () => OpenOptions("Журнал", true));
                    layout.Button("Настройки", OpenSettings);
                    layout.Button("Начать заново", () => Confirm("Начать поездку заново?", () => Reload(true)));
                    layout.Button("Главное меню", () => Confirm("Вернуться в главное меню?", () => Reload(false)));
                    break;
                case Screen.Settings:
                    layout.Header("Настройки");
                    foreach (var section in Sections)
                    {
                        if (section == "Управление") layout.Button(section, () => { page = -1; SetScreen(Screen.Controls); });
                        else layout.Button(section, () => OpenOptions(section));
                    }
                    layout.Button("Назад", Back);
                    break;
                case Screen.Options:
                    DrawOptions();
                    break;
                case Screen.Controls:
                    DrawControls();
                    break;
                case Screen.Tuning:
                    DrawTuning();
                    break;
                case Screen.Finished:
                    layout.Header(workshop ? "Машинка в гараже!" : "Поезд на станции", workshop ? "Заезд завершён. Открыт свободный режим." : "Вечерний поезд прибыл.");
                    layout.Button("Продолжить в свободном режиме", () => SetScreen(Screen.Playing), true);
                    layout.Button("Начать заново", () => Reload(true));
                    layout.Button("Главное меню", () => Reload(false));
                    break;
                case Screen.Confirm:
                    layout.Header(confirmationText, confirmationDetail);
                    layout.Button("Отмена", Back, true);
                    layout.Button("Да", confirmed);
                    break;
                case Screen.PlatformTest:
                case Screen.PlatformCentering:
                    layout.Header(screen == Screen.PlatformCentering ? "Центровка 4DOF" : "Тест платформы");
                    layout.Button("Остановить / Назад", Back, true);
                    if (stand) layout.ShowReadings(stand.PlatformOperationStatus);
                    break;
                case Screen.DebugTools:
                    DrawDebugTools();
                    break;
            }
            UpdateDeviceStatus();
            layout.SelectFirst();
        }

        private void BeginGame()
        {
            if (startingGame) return;
            startingGame = true;
            menuRequested = debugMenuRequested = false;
            events.gameObject.SetActive(false);
            StartCoroutine(BeginGameWithFade());
        }

        private void UpdateTitleShotFade()
        {
            bool visible = titleBackground && !xr && flythrough.Darkness > 0f;
            if (!titleShotFade && visible)
            {
                var node = new GameObject("Nook title shot fade", typeof(RectTransform), typeof(Image));
                var rect = (RectTransform)node.transform;
                rect.SetParent(canvas.transform, false);
                rect.SetAsFirstSibling();
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                node.layer = canvas.gameObject.layer;
                titleShotFade = node.GetComponent<Image>();
                titleShotFade.raycastTarget = false;
            }
            if (!titleShotFade) return;
            titleShotFade.enabled = visible;
            titleShotFade.color = new Color(0f, 0f, 0f, flythrough.Darkness);
        }

        private IEnumerator BeginGameWithFade()
        {
            yield return FadePlayScreen(0f, 1f, .45f);
            if (workshop)
            {
                if (startFreeMode) workshop.BeginFreeDrive();
                else workshop.PlaceAtStart();
            }
            startFreeMode = false;
            if (!headsetActive)
            {
                // Let the spawn suspension settle while the black frame still covers the room.
                // The input map remains suspended until the reveal has finished.
                Time.timeScale = priorScale;
                for (int step = 0; step < 8; step++)
                    yield return new WaitForFixedUpdate();
                car.PrepareDesktopSeat();
            }
            SetScreen(Screen.Playing);
            yield return FadePlayScreen(1f, 0f, .60f);
            startingGame = false;
            menuRequested = debugMenuRequested = false;
            EnableGameplay();
        }

        private IEnumerator FadePlayScreen(float start, float end, float duration)
        {
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                SetPlayOpacity(Mathf.SmoothStep(start, end, elapsed / duration));
                yield return null;
            }
            SetPlayOpacity(end);
        }

        private void SetPlayOpacity(float opacity)
        {
            if (!playFade)
            {
                var overlay = new GameObject("Nook start fade", typeof(Canvas));
                var fadeCanvas = overlay.GetComponent<Canvas>();
                fadeCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                fadeCanvas.sortingOrder = 200;
                var image = new GameObject("Black", typeof(RectTransform), typeof(Image));
                var rect = (RectTransform)image.transform;
                rect.SetParent(overlay.transform, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                playFade = image.GetComponent<Image>();
                playFade.raycastTarget = false;
            }
            playFade.color = new Color(0f, 0f, 0f, opacity);
            playFade.enabled = opacity > 0f;
            if (seatedView) seatedView.StartGameOpacity = opacity;
        }

        private void DrawDebugTools()
        {
            layout.Header("Отладка");
            if (workshop && !workshop.HasHarpoon)
                layout.Button("Выдать гарпун", () =>
                {
                    workshop.GrantHarpoon();
                    Refresh();
                });
            if (workshop && !workshop.HasBattery)
                layout.Button("Выдать батарейку", () =>
                {
                    workshop.Begin(car);
                    workshop.GrantBattery();
                    Refresh();
                });
            if (suction) DebugToggle("Безлимитная присоска", suction.UnlimitedReserve, value => suction.UnlimitedReserve = value);
            if (winch) DebugToggle("Трос без ограничения длины", winch.UnlimitedLength, value => winch.UnlimitedLength = value);
            DebugToggle("Камера снаружи (монитор)", car.UseChaseCamera, value => car.UseChaseCamera = value);
#if UNITY_EDITOR
            DebugToggle("Переход на опору по G", car.AllowEditorSurfaceTransition, value => car.AllowEditorSurfaceTransition = value);
#endif
            layout.SmallButtons(("К чекпоинту", ReturnToCheckpoint), ("Закрыть", Back));
        }

        private void ReturnToCheckpoint()
        {
            car.ReturnToCheckpoint();
            SetScreen(Screen.Playing);
        }

        private void DebugToggle(string label, bool enabled, Action<bool> set)
        {
            layout.Binding(label, enabled ? "Вкл" : "Выкл", () =>
            {
                set(!enabled);
                Refresh();
            });
        }

        private void OpenSettings()
        {
            menuParent = screen;
            SetScreen(Screen.Settings);
        }

        private void Confirm(string question, Action action, string detail = null)
        {
            confirmationReturn = screen;
            confirmationText = question;
            confirmationDetail = detail;
            confirmed = action;
            SetScreen(Screen.Confirm);
        }

        private void Reload(bool play)
        {
            resumeAfterReload = play;
            freeModeAfterReload = play && workshop && workshop.IsFreeMode;
            ReleasePause();
            SceneManager.LoadSceneAsync(Room);
        }

        internal bool UpdateProgressReset(bool held, float elapsed)
        {
            if (!held) resetRequiresRelease = false;
            if (screen != Screen.Title || startingGame || !held || resetRequiresRelease)
            {
                resetHoldSeconds = 0f;
                return false;
            }

            resetHoldSeconds += elapsed;
            if (resetHoldSeconds < 4f) return false;
            resetRequiresRelease = true;
            PlayerPrefs.DeleteAll();
            PlayerPrefs.Save();
            PlayerOptions.ClearCache();
            RestoreDefaultDisplay();
            Reload(false);
            return true;
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private static void SetVolume(float volume)
        {
            AudioListener.volume = volume;
            PlayerPrefs.SetFloat(Volume, volume);
        }

        private void DrawControls()
        {
            var source = input.Source;
            layout.Header("Управление", source == InputSource.Debug ? "Клавиатура и мышь" : "Руль, педали и РУД");
            layout.SmallButtons(("Авто", () => { input.SelectAutomaticSource(); Refresh(); }),
                ("Клавиатура и мышь", () => ChangeSource(InputSource.Debug)),
                ("Стенд", () => ChangeSource(InputSource.Stand)));

            if (page < 0)
            {
                layout.Button("Служебные кнопки", () => OpenOptions("Служебные кнопки"));
                layout.Button("Кнопки управления", () => { page = 0; Refresh(); });
                layout.Button("Руль и педали", () => OpenTuning(0));
                layout.Button("Прицел и лебёдка", () => OpenTuning(2));
                layout.Button("Назад", Back);
                return;
            }

            if (page == 0)
            {
                if (source == InputSource.Debug)
                {
                    Binding("Влево", "Steer", 1, "Button");
                    Binding("Вправо", "Steer", 2, "Button");
                }
                else Binding("Руль", "Steer", 0, "Axis");
                Binding("Газ", "Throttle", 0, source == InputSource.Debug ? "Button" : "Axis");
                Binding("Тормоз / задний ход", "Brake", 0, source == InputSource.Debug ? "Button" : "Axis");
                Binding("Присоска", "SuctionToggle", 0, "Button");
            }
            else
            {
                Binding("Прицел", "WinchAim", 0, "Vector2");
                if (source == InputSource.Stand)
                {
                    Binding("Прицел по горизонтали", "Aim X", 0, "Axis");
                    Binding("Прицел по вертикали", "Aim Y", 0, "Axis");
                }
                Binding("Выстрел / отцепить", "WinchFireOrReturn", 0, "Button");
                Binding("Намотать", "WinchRetract", 0, "Button");
                Binding("Размотать", "WinchPayOut", 0, "Button");
            }
            layout.SmallButtons((page == 0 ? "Лебёдка →" : "← Езда", () => { page = 1 - page; Refresh(); }),
                ("Сбросить", () => Confirm("Сбросить привязки этого профиля?", () =>
                {
                    input.ResetPlayerBindings(source);
                    SetScreen(Screen.Controls);
                })), ("Назад", Back));
        }

        private void DrawTuning()
        {
            var settings = input.Settings;
            var axes = settings.axes;
            var motion = settings.motion;
            var wheel = settings.wheel;
            string[] headings = { "Руль", "Педали", "Прицел", "Лебёдка", "Платформа 4DOF",
                "Пределы платформы", "Угловые каналы", "Ускорения платформы", "Направления осей", "Вибрации платформы",
                "Сила отдачи руля", "Эффекты отдачи", "Проверка устройств" };
            layout.Header(headings[tuningPage]);
            switch (tuningPage)
            {
                case 0:
                    Range("Чувствительность", axes.steeringGain, .25f, 3f, .05f, "P0", v => axes.steeringGain = v);
                    Range("Мёртвая зона руля", axes.steeringDeadZone, 0f, .5f, .01f, "P0", v => axes.steeringDeadZone = v);
                    Range("Кривая руля", axes.steeringCurve, .5f, 3f, .1f, "F1", v => axes.steeringCurve = v);
                    Toggle("Инверсия руля", axes.invertSteering, v => axes.invertSteering = v);
                    break;
                case 1:
                    Range("Чувствительность газа", axes.throttleGain, .25f, 2f, .05f, "P0", v => axes.throttleGain = v);
                    Range("Чувствительность тормоза", axes.brakeGain, .25f, 2f, .05f, "P0", v => axes.brakeGain = v);
                    Range("Мёртвая зона педалей", axes.pedalDeadZone, 0f, .5f, .01f, "P0", v => axes.pedalDeadZone = v);
                    Toggle("Инверсия газа", axes.invertThrottle, v => axes.invertThrottle = v);
                    Toggle("Инверсия тормоза", axes.invertBrake, v => axes.invertBrake = v);
                    break;
                case 2:
                    Range("Чувствительность X", axes.aimX, .1f, 3f, .05f, "P0", v => axes.aimX = v);
                    Range("Чувствительность Y", axes.aimY, .1f, 3f, .05f, "P0", v => axes.aimY = v);
                    Range("Мёртвая зона мини-стика", axes.aimDeadZone, 0f, .5f, .01f, "P0", v => axes.aimDeadZone = v);
                    Toggle("Инверсия X", axes.invertAimX, v => axes.invertAimX = v);
                    Toggle("Инверсия Y", axes.invertAimY, v => axes.invertAimY = v);
                    break;
                case 3:
                    Range("Намотка, м/с", axes.reelSpeed, .05f, 1f, .01f, "F2", v => axes.reelSpeed = v);
                    Range("Размотка, м/с", axes.payoutSpeed, .05f, 1f, .01f, "F2", v => axes.payoutSpeed = v);
                    Range("Ускорение намотки газом", axes.throttleBoost, 0f, 1f, .05f, "P0", v => axes.throttleBoost = v);
                    break;
                case 4:
                    Range("Интенсивность движения", motion.intensity, StandRange.Gain, v => motion.intensity = v);
                    Range("Сглаживание, с", motion.smoothing, StandRange.Smoothing, v => motion.smoothing = v);
                    Range("Наклон, °/с", motion.tiltSpeed, StandRange.TiltSpeed, v => motion.tiltSpeed = v);
                    Range("Изменение рыскания, °/с²", motion.yawSpeed, StandRange.YawSpeed, v => motion.yawSpeed = v);
                    Range("Изменение ускорения, м/с³", motion.accelerationSpeed, StandRange.AccelerationSpeed, v => motion.accelerationSpeed = v);
                    break;
                case 5:
                    Range("Предел тангажа, °", motion.pitchLimit, StandRange.TiltLimit, v => motion.pitchLimit = v);
                    Range("Предел крена, °", motion.rollLimit, StandRange.TiltLimit, v => motion.rollLimit = v);
                    Range("Предел рыскания, °/с", motion.yawLimit, StandRange.YawLimit, v => motion.yawLimit = v);
                    Range("Предел ускорения, м/с²", motion.accelerationLimit, StandRange.AccelerationLimit, v => motion.accelerationLimit = v);
                    break;
                case 6:
                    Range("Тангаж", motion.gain.x, StandRange.Gain, v => motion.gain.x = v);
                    Range("Крен", motion.gain.y, StandRange.Gain, v => motion.gain.y = v);
                    Range("Рыскание", motion.gain.z, StandRange.Gain, v => motion.gain.z = v);
                    break;
                case 7:
                    Range("Продольное ускорение", motion.accelerationGain.z, StandRange.Gain, v => motion.accelerationGain.z = v);
                    Range("Боковое ускорение", motion.accelerationGain.x, StandRange.Gain, v => motion.accelerationGain.x = v);
                    Range("Вертикальное ускорение", motion.accelerationGain.y, StandRange.Gain, v => motion.accelerationGain.y = v);
                    break;
                case 8:
                    Toggle("Развернуть тангаж", motion.invert.x > .5f, v => motion.invert.x = v ? 1f : 0f);
                    Toggle("Развернуть крен", motion.invert.y > .5f, v => motion.invert.y = v ? 1f : 0f);
                    Toggle("Развернуть рыскание", motion.invert.z > .5f, v => motion.invert.z = v ? 1f : 0f);
                    Toggle("Развернуть продольную ось", motion.accelerationInvert.z > .5f, v => motion.accelerationInvert.z = v ? 1f : 0f);
                    Toggle("Развернуть боковую ось", motion.accelerationInvert.x > .5f, v => motion.accelerationInvert.x = v ? 1f : 0f);
                    Toggle("Развернуть вертикальную ось", motion.accelerationInvert.y > .5f, v => motion.accelerationInvert.y = v ? 1f : 0f);
                    break;
                case 9:
                    Range("Вибрация от поверхности", motion.roadVibration, StandRange.Gain, v => motion.roadVibration = v);
                    Range("Касания и присоска", motion.eventVibration, StandRange.Gain, v => motion.eventVibration = v);
                    break;
                case 10:
                    Range("Общая сила", wheel.strength, StandRange.Gain, v => wheel.strength = v);
                    Range("Предел момента", wheel.forceLimit, StandRange.ForceLimit, v => wheel.forceLimit = v);
                    Range("Скорость изменения силы", wheel.response, StandRange.Response, v => wheel.response = v);
                    Toggle("Инверсия отдачи", wheel.invert, v => wheel.invert = v);
                    break;
                case 11:
                    Range("Центрирование", wheel.centering, StandRange.Gain, v => wheel.centering = v);
                    Range("Дорожные эффекты", wheel.road, StandRange.Gain, v => wheel.road = v);
                    Range("Натяжение лебёдки", wheel.winch, StandRange.Gain, v => wheel.winch = v);
                    Range("Касания и присоска", wheel.events, StandRange.Gain, v => wheel.events = v);
                    break;
            }
            int first = tuningPage < 2 ? 0 : tuningPage < 4 ? 2 : tuningPage < 10 ? 4 : tuningPage < 12 ? 10 : 12;
            int last = first == 0 ? 1 : first == 2 ? 3 : first == 4 ? 9 : first == 10 ? 11 : 12;
            if (first != last)
                layout.SmallButtons(("←", () => OpenTuning(tuningPage == first ? last : tuningPage - 1)),
                    ($"{tuningPage - first + 1} / {last - first + 1} →", () => OpenTuning(tuningPage == last ? first : tuningPage + 1)));
            if (tuningPage != 12)
                layout.Button("Восстановить значения", () => Confirm("Восстановить настройки этого раздела?", () =>
                {
                    if (tuningPage < 2)
                    {
                        var defaults = new AxisSettings();
                        axes.steeringGain = defaults.steeringGain; axes.steeringCurve = defaults.steeringCurve;
                        axes.steeringDeadZone = defaults.steeringDeadZone; axes.pedalDeadZone = defaults.pedalDeadZone;
                        axes.throttleGain = defaults.throttleGain; axes.brakeGain = defaults.brakeGain;
                        axes.invertSteering = axes.invertThrottle = axes.invertBrake = false;
                    }
                    else if (tuningPage < 4)
                    {
                        var defaults = new AxisSettings();
                        axes.aimX = defaults.aimX; axes.aimY = defaults.aimY; axes.aimDeadZone = defaults.aimDeadZone;
                        axes.reelSpeed = defaults.reelSpeed; axes.payoutSpeed = defaults.payoutSpeed;
                        axes.throttleBoost = defaults.throttleBoost; axes.invertAimX = axes.invertAimY = false;
                    }
                    else if (tuningPage < 10) settings.motion = new MotionSettings();
                    else settings.wheel = new WheelFeedbackSettings();
                    settings.Save();
                    SetScreen(Screen.Tuning);
                }));
            layout.Button("Назад", Back);
        }

        private void OpenTuning(int selected) { tuningPage = selected; SetScreen(Screen.Tuning); }

        private void Range(string label, float value, StandRange scale, Action<float> change) =>
            Range(label, value, scale.Min, scale.Max, scale.Step, scale.Format, change);

        private void Range(string label, float value, float min, float max, float step, string format, Action<float> change) =>
            layout.Range(label, value, min, max, step, format, changed => { change(changed); input.Settings.Save(); });

        private void Toggle(string label, bool value, Action<bool> change) =>
            layout.Binding(label, value ? "Вкл" : "Выкл", () =>
            {
                change(!value);
                input.Settings.Save();
                Refresh();
                events.SetSelectedGameObject(GameObject.Find(label + " binding"));
            });

        private void ChangeSource(InputSource source)
        {
            if (rebind != null) return;
            input.SelectPlayerSource(source);
            Refresh();
        }

        private void Binding(string label, string actionName, int index, string expected)
        {
            var action = input.GetBindingAction(input.Source, actionName);
            if (action == null) return;
            layout.Binding(label, input.GetBindingLabel(action, index),
                () => BeginRebind(action, index, expected));
        }

        internal void BeginRebind(InputAction action, int index, string expected)
        {
            if (screen != Screen.Controls || rebind != null) return;
            bool desk = input.Source == InputSource.Debug;
            if (!desk && input.WantsMoza && action.name == "SuctionToggle") sdkRebindAction = action;
            layout.ShowPrompt(expected == "Button" ? "Нажми новую кнопку" : "Подвигай нужную ось");
            if (xr || !desk) layout.CancelPrompt(() => rebind?.Cancel());
            rebind = new InputActionRebindingExtensions.RebindingOperation()
                .WithAction(action)
                .WithTargetBinding(index)
                .WithExpectedControlType(expected)
                .WithControlsExcluding("<Keyboard>/escape")
                .WithControlsExcluding("<Pointer>/position")
                .WithControlsExcluding("<Mouse>/scroll")
                .WithControlsExcluding("<Gamepad>/start")
                .WithControlsExcluding("<XRController>{LeftHand}/menuButton")
                .WithControlsExcluding("<XRController>{RightHand}/secondaryButton")
                .WithMagnitudeHavingToBeGreaterThan(expected == "Button" ? .35f : .22f)
                .WithTimeout(10f)
                .OnMatchWaitForAnother(.11f);
            if (desk && expected == "Vector2")
            {
                rebind.WithControlsHavingToMatchPath("<Mouse>/delta");
            }
            else if (desk)
            {
                rebind.WithControlsHavingToMatchPath("<Keyboard>");
                rebind.WithControlsHavingToMatchPath("<Mouse>");
            }
            else
            {
                rebind.WithControlsExcluding("<Keyboard>");
                rebind.WithControlsExcluding("<Mouse>");
                rebind.WithControlsExcluding("<XRController>");
            }
            bool accepted = false;
            rebind.OnApplyBinding((_, path) => accepted = input.SavePlayerBinding(action, index, path))
                .OnComplete(operation => FinishRebind(operation, accepted ? "Привязка сохранена" : "Эта кнопка или ось уже используется"))
                .OnCancel(operation => FinishRebind(operation, "Назначение отменено"));
            rebind.Start();
        }

        private void FinishRebind(InputActionRebindingExtensions.RebindingOperation operation, string message)
        {
            rebind = null;
            sdkRebindAction = null;
            operation.Dispose();
            Refresh();
            layout.ShowStatus(message);
        }

        private void OnDisable()
        {
            if (vest) vest.Silence();
            if (!stand) return;
            stand.SetGameplayActive(false);
            stand.StopPlatformOperation();
        }

        private void OnDestroy()
        {
            if (controllerLines != null) foreach (var line in controllerLines) if (line) line.SetActive(true);
            ReleaseOptions();
            rebind?.Dispose();
            menuAction?.Dispose();
            menuNavigation?.Dispose();
            debugMenuAction?.Dispose();
            ReleasePause();
            flythrough?.Dispose();
            if (seatedView)
            {
                seatedView.TrackingSpaceInitialized -= AlignTitleWithInitialTracking;
                seatedView.StartGameOpacity = 0f;
            }
            if (playFade) Destroy(playFade.transform.parent.gameObject);
            PlayerPrefs.Save();
            if (canvas) Destroy(canvas.gameObject);
            if (routeHintCanvas) Destroy(routeHintCanvas.gameObject);
            if (events) Destroy(events.gameObject);
        }
    }
}
