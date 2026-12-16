// Ответственность: переключение источника и нормализация действий Input System.
// SPEC: §3, §3.1
using System;
using System.Collections.Generic;
using MOZA;
using ThrustmasterT16000M;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Nook
{
    /// <summary>Взаимоисключающие источники действий игрока.</summary>
    public enum InputSource
    {
        /// <summary>Физические устройства стенда.</summary>
        Stand,
        /// <summary>Клавиатура и мышь для разработки.</summary>
        Debug
    }

    /// <summary>Оборачивает карты Input System в единый контракт действий.</summary>
    [DefaultExecutionOrder(-10)]
    public sealed class InputMapper : MonoBehaviour, IDrivingInput
    {
        [SerializeField] private InputActionAsset inputActions;
        [SerializeField] private InputSource inputSource = InputSource.Debug;
        [SerializeField] private bool invertSteering;
        [SerializeField] private bool invertAimY;
        [SerializeField] private Vector2 aimSensitivity = Vector2.one;
        [Tooltip("Указывать только подтверждённые в Input Debugger пути устройств стенда.")]
        [SerializeField] private StandBinding[] standBindings = Array.Empty<StandBinding>();
        [SerializeField] private StandInputProfile standProfile;
        private InputActionAsset ownedActions;
        private InputAction aimX, aimY;
        private readonly TwcsInput twcs = new();
        private bool automaticSource, headsetActive;
        public ControlSettings Settings { get; private set; }
        public bool StandConnected { get; private set; }
        public bool Suspended { get; private set; }
        private readonly Dictionary<string, string> playerBindings = new();
        private const string BindingPreferences = "Nook.InputBindings.v1";
        private const string SourcePreference = "Nook.InputSource";
        private const string MozaButtonPath = "<NookMoza>/button";

        [Serializable]
        private sealed class SavedBinding
        {
            public string key;
            public string path;
        }

        [Serializable]
        private sealed class SavedBindings
        {
            public List<SavedBinding> entries = new();
        }

        public void SetStandProfile(StandInputProfile profile) => standProfile = profile;
        private InputActionMap activeMap;
        private InputAction supportTransition;
        private bool supportRequested, winchFireRequested, suctionRequested;
        private bool ownsMouseCapture;
        private int capturedFrame = -1;
        private int resumedFrame = -1;
        private InputAction steer, throttle, brake, aim, fire, retract, payOut, suction;

        /// <summary>Переназначение одного действия на проверенный физический контрол.</summary>
        [Serializable]
        public sealed class StandBinding
        {
            /// <summary>Имя действия из спецификации.</summary>
            public string actionName;
            /// <summary>Путь контрола, подтверждённый проверкой устройства.</summary>
            public string controlPath;
        }

        /// <summary>Текущее состояние исключительно выбранной карты.</summary>
        public DrivingInput Current { get; private set; }
        /// <summary>Активный источник.</summary>
        public InputSource Source => inputSource;
        internal bool UsesAutomaticSource => automaticSource;
        private bool UseTwcs => WantsTwcs && twcs.Connected;
        private bool UseStick => standProfile && standProfile.useT16000MStick && T16000MInput.IsConnected;
        internal bool FlightConnected => UseTwcs || UseStick;
        internal string FlightName => UseTwcs ? "TWCS" : UseStick ? "T.16000M" : "Джойстик";
        private bool UseTwcsAim => UseTwcs && (twcs.HasAim || !UseStick);
        private bool UseTwcsButton(int number) => UseTwcs && (twcs.HasButton(number) || !UseStick);
        internal bool HeadsetActive => headsetActive;
        internal Vector2 FlightAim => UseTwcsAim ? twcs.Aim : UseStick ? new Vector2(T16000MInput.StickX, T16000MInput.StickY) : Vector2.zero;
        internal bool FlightPressed(int number) => UseTwcsButton(number) ? twcs.Pressed(number) : UseStick && T16000MInput.GetButton(number);
        internal bool FlightPressedThisFrame(int number) => UseTwcsButton(number) ? twcs.PressedThisFrame(number) : UseStick && T16000MInput.GetButtonDown(number);
        internal bool WantsMoza => standProfile && standProfile.useMoza;
        internal bool WantsTwcs => standProfile && standProfile.useTwcs;

        internal void SetHeadsetActive(bool active) => headsetActive = active;

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void KeepStandDevicesAvailableInHeadset()
        {
            // Quest Link can take Windows foreground focus away from the player's mirror window.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        }
#endif

        private void Awake()
        {
            Settings = ControlSettings.Load();
#if !UNITY_EDITOR
            int preferred = PlayerPrefs.GetInt(SourcePreference, -1);
            automaticSource = preferred < 0;
            inputSource = preferred == (int)InputSource.Stand ? InputSource.Stand : InputSource.Debug;
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-nook-debug-input") >= 0)
            {
                automaticSource = false;
                inputSource = InputSource.Debug;
            }
#endif
            if (inputActions == null) { Debug.LogError("Nook: не назначен InputActionAsset.", this); enabled = false; return; }
            ownedActions = Instantiate(inputActions);
            var stand = ownedActions.FindActionMap("Stand", true);
            ApplyBindings(stand, standBindings);
            if (standProfile)
            {
                ApplyBindings(stand, standProfile.bindings);
            }
            aimX = stand.AddAction("Aim X", InputActionType.Value, expectedControlLayout: "Axis");
            aimY = stand.AddAction("Aim Y", InputActionType.Value, expectedControlLayout: "Axis");
            aimX.AddBinding(standProfile ? standProfile.aimX ?? "" : "");
            aimY.AddBinding(standProfile ? standProfile.aimY ?? "" : "");
            LoadPlayerBindings();
            SelectSource(inputSource);
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            StandDevices.Connect(standProfile);
#endif
        }

        internal InputAction GetBindingAction(InputSource source, string action) =>
            ownedActions?.FindActionMap(source.ToString())?.FindAction(action);

        private static string BindingKey(InputAction action, int index) => $"{action.actionMap.name}/{action.name}/{index}";
        private bool HasPlayerBinding(InputAction action) => playerBindings.ContainsKey(BindingKey(action, 0));

        // The guide also shows the stand column when the keyboard map is active.
        internal int StandButton(InputAction action)
        {
            if (!standProfile || action.actionMap.name != nameof(InputSource.Stand)) return 0;
            if (action.name == "SuctionToggle") return MozaSuctionButton(action);
            if (!(WantsTwcs || standProfile.useT16000MStick)) return 0;
            if (HasPlayerBinding(action))
            {
                // Rebinding can also select a gamepad or another HID. Only pin known stick buttons.
                string path = action.bindings[0].effectivePath ?? "";
                if (!path.StartsWith("<Joystick>/", StringComparison.OrdinalIgnoreCase) &&
                    !path.Contains("T.16000M", StringComparison.OrdinalIgnoreCase) &&
                    !path.Contains("TWCS", StringComparison.OrdinalIgnoreCase)) return 0;
                string control = path.Substring(path.LastIndexOf('/') + 1);
                if (control.Equals("trigger", StringComparison.OrdinalIgnoreCase)) return 1;
                return control.StartsWith("button", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(control.Substring(6), out int number) ? number : 0;
            }
            return action.name switch
            {
                "WinchFireOrReturn" => standProfile.fireButton,
                "WinchRetract" => standProfile.retractButton,
                "WinchPayOut" => standProfile.payOutButton,
                _ => 0
            };
        }

        internal bool GuideUsesThrottle(int button = 0) =>
            (button == 0 ? UseTwcsAim : UseTwcsButton(button)) ||
            (!FlightConnected && WantsTwcs && !standProfile.useT16000MStick);

        internal string StandAimLabel()
        {
            var standAim = GetBindingAction(InputSource.Stand, "WinchAim");
            if (HasPlayerBinding(standAim)) return GetBindingLabel(standAim, 0);
            if (SeparateAimAxes) return $"{GetBindingLabel(aimX, 0)} / {GetBindingLabel(aimY, 0)}";
            if (WantsTwcs || (standProfile && standProfile.useT16000MStick))
                return GuideUsesThrottle() ? "Мини-стик" : "Наклон";
            return GetBindingLabel(standAim, 0);
        }

        private bool SeparateAimAxes => !string.IsNullOrEmpty(aimX.bindings[0].effectivePath) &&
            !string.IsNullOrEmpty(aimY.bindings[0].effectivePath);

        internal string GetBindingLabel(InputAction action, int index)
        {
            if (action.actionMap.name == nameof(InputSource.Stand) && standProfile)
            {
                if (HasPlayerBinding(action))
                {
                    int moza = action.name == "SuctionToggle" ? MozaSuctionButton(action) : 0;
                    if (moza > 0) return $"MOZA · кнопка {moza}";
                    return action.GetBindingDisplayString(index);
                }
                if (standProfile.useMoza && (action.name is "Steer" or "Throttle" or "Brake" ||
                    action.name == "SuctionToggle" && standProfile.suctionButton > 0)) return "MOZA SDK";
                if (action.name == "WinchAim" && !HasPlayerBinding(aimX) && !HasPlayerBinding(aimY) &&
                    string.IsNullOrEmpty(aimX.bindings[0].effectivePath) && string.IsNullOrEmpty(aimY.bindings[0].effectivePath))
                {
                    if (UseTwcs) return "Мини-стик TWCS";
                    if (UseStick) return "Оси T.16000M";
                    if (WantsTwcs || standProfile.useT16000MStick) return "Оси джойстика";
                }
                int button = StandButton(action);
                if (button > 0)
                    return $"{FlightName} · кнопка {button}";
            }
            return string.IsNullOrEmpty(action.bindings[index].effectivePath)
                ? "Не назначено" : action.GetBindingDisplayString(index);
        }

        internal bool SavePlayerBinding(InputAction action, int index, string path)
        {
            var key = BindingKey(action, index);
            foreach (var other in action.actionMap.actions)
            {
                for (int i = 0; i < other.bindings.Count; i++)
                {
                    if (other == action && i == index) continue;
                    if (string.Equals(other.bindings[i].effectivePath, path, StringComparison.OrdinalIgnoreCase))
                        return false;
                }
            }
            action.ApplyBindingOverride(index, path);
            playerBindings[key] = path;
            PersistPlayerBindings();
            return true;
        }

        internal bool SaveMozaSuctionButton(InputAction action, int button) =>
            SavePlayerBinding(action, 0, MozaButtonPath + button);

        private int MozaSuctionButton(InputAction action)
        {
            if (!WantsMoza || action == null) return 0;
            if (!playerBindings.TryGetValue(BindingKey(action, 0), out string path)) return standProfile.suctionButton;
            return path.StartsWith(MozaButtonPath, StringComparison.Ordinal) &&
                int.TryParse(path.Substring(MozaButtonPath.Length), out int button) ? button : 0;
        }

        internal void ResetPlayerBindings(InputSource source)
        {
            var map = ownedActions.FindActionMap(source.ToString(), true);
            foreach (var action in map.actions)
                for (int i = 0; i < action.bindings.Count; i++)
                    if (playerBindings.Remove(BindingKey(action, i))) action.RemoveBindingOverride(i);
            if (source == InputSource.Stand)
            {
                ApplyBindings(map, standBindings);
                if (standProfile) ApplyBindings(map, standProfile.bindings);
            }
            PersistPlayerBindings();
        }

        internal void SelectPlayerSource(InputSource source)
        {
            automaticSource = false;
            SelectSource(source);
            PlayerPrefs.SetInt(SourcePreference, (int)source);
            PlayerPrefs.Save();
        }

        internal void SelectAutomaticSource()
        {
            automaticSource = true;
            StandDevices.Connect(standProfile);
            if (WantsTwcs) twcs.Scan();
            SelectSource(HasStandDevice ? InputSource.Stand : InputSource.Debug);
            PlayerPrefs.DeleteKey(SourcePreference);
            PlayerPrefs.Save();
        }

        private bool HasStandDevice => (WantsMoza && MozaWheelInput.IsConnected) ||
            FlightConnected;

        private void LoadPlayerBindings()
        {
            string value = PlayerPrefs.GetString(BindingPreferences);
            if (string.IsNullOrEmpty(value)) return;
            SavedBindings saved;
            try { saved = JsonUtility.FromJson<SavedBindings>(value); }
            catch (ArgumentException) { return; }
            if (saved?.entries == null) return;
            foreach (var entry in saved.entries)
                if (!string.IsNullOrWhiteSpace(entry.key) && !string.IsNullOrWhiteSpace(entry.path))
                    playerBindings[entry.key] = entry.path;
            foreach (var map in ownedActions.actionMaps)
                foreach (var action in map.actions)
                    for (int i = 0; i < action.bindings.Count; i++)
                        if (playerBindings.TryGetValue(BindingKey(action, i), out string path))
                            action.ApplyBindingOverride(i, path);
        }

        private void PersistPlayerBindings()
        {
            var saved = new SavedBindings();
            foreach (var entry in playerBindings)
                saved.entries.Add(new SavedBinding { key = entry.Key, path = entry.Value });
            PlayerPrefs.SetString(BindingPreferences, JsonUtility.ToJson(saved));
            PlayerPrefs.Save();
        }

        internal void SetSuspended(bool suspended)
        {
            Suspended = suspended;
            if (suspended)
            {
                ownedActions?.Disable();
                ReleaseMouse();
                Current = default;
                StandConnected = false;
                supportRequested = winchFireRequested = suctionRequested = false;
            }
            else if (isActiveAndEnabled)
            {
                resumedFrame = Time.frameCount;
                activeMap?.Enable();
            }
        }

        private static void ApplyBindings(InputActionMap map, StandBinding[] bindings)
        {
            foreach (var binding in bindings)
            {
                if (string.IsNullOrWhiteSpace(binding.controlPath)) continue;
                var action = map.FindAction(binding.actionName);
                if (action != null) action.ApplyBindingOverride(0, binding.controlPath);
            }
        }

        private void OnEnable() { if (!Suspended) activeMap?.Enable(); }
        private void OnDisable()
        {
            ReleaseMouse();
            ownedActions?.Disable();
            Current = default;
            StandConnected = false;
            supportRequested = winchFireRequested = suctionRequested = false;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) ReleaseMouse();
        }
        private void OnDestroy() { if (ownedActions != null) Destroy(ownedActions); }

        /// <summary>Назначает шаблон действий до активации компонента при подготовке сцены.</summary>
        public void Configure(InputActionAsset asset) => inputActions = asset;

        /// <summary>Переключает источник с отключением всех остальных карт.</summary>
        public void SelectSource(InputSource source)
        {
            if (source != InputSource.Debug) ReleaseMouse();
            inputSource = source;
            supportRequested = winchFireRequested = suctionRequested = false;
            Current = default;
            if (ownedActions == null) return;
            if (supportTransition != null) supportTransition.performed -= OnSupportTransition;
            if (fire != null) fire.performed -= OnWinchFire;
            if (suction != null) suction.performed -= OnSuction;
            ownedActions.Disable();
            activeMap = ownedActions.FindActionMap(source.ToString(), true);
            steer = activeMap.FindAction("Steer", true);
            throttle = activeMap.FindAction("Throttle", true);
            brake = activeMap.FindAction("Brake", true);
            aim = activeMap.FindAction("WinchAim", true);
            fire = activeMap.FindAction("WinchFireOrReturn", true);
            fire.performed += OnWinchFire;
            retract = activeMap.FindAction("WinchRetract", true);
            payOut = activeMap.FindAction("WinchPayOut", true);
            supportTransition = source == InputSource.Debug ? activeMap.FindAction("SupportTransition") : null;
            if (supportTransition != null) supportTransition.performed += OnSupportTransition;
            suction = activeMap.FindAction("SuctionToggle", true);
            suction.performed += OnSuction;
            StandConnected = false;
            if (source == InputSource.Stand) StandDevices.Connect(standProfile);
            if (isActiveAndEnabled && !Suspended) activeMap.Enable();
        }

        private void Update()
        {
            if (WantsTwcs) twcs.Scan();
            if (automaticSource && inputSource == InputSource.Debug && HasStandDevice) SelectSource(InputSource.Stand);
            if (activeMap == null || Suspended || resumedFrame == Time.frameCount) return;
            if (activeMap.name != inputSource.ToString()) SelectSource(inputSource);
            if (ownsMouseCapture && (Cursor.lockState != CursorLockMode.Locked ||
                Keyboard.current?.escapeKey.wasPressedThisFrame == true))
                ReleaseMouse();
            if (!ownsMouseCapture && inputSource == InputSource.Debug &&
                Mouse.current is { native: true } mouse && mouse.leftButton.wasPressedThisFrame)
                CaptureMouse();

            if (!CanReadGameplay)
            {
                Current = default;
                winchFireRequested = suctionRequested = false;
                StandConnected = false;
                return;
            }

            if (inputSource == InputSource.Stand)
                UpdateStand();
            else
                UpdateDesktop();
        }

        private bool CanReadGameplay => Application.isFocused || (inputSource == InputSource.Stand && headsetActive)
#if UNITY_EDITOR
            || inputSource == InputSource.Debug
#endif
            ;

        private void UpdateDesktop()
        {
            var aimValue = MouseInputReady(aim.activeControl) ? aim.ReadValue<Vector2>() : Vector2.zero;
            SetCurrent(steer.ReadValue<float>(), throttle.ReadValue<float>(), brake.ReadValue<float>(), aimValue,
                fire.WasPressedThisFrame() && MouseInputReady(fire.activeControl), retract.IsPressed(), payOut.IsPressed(),
                suction.WasPressedThisFrame());
        }

        private void UpdateStand()
        {
            bool moza = WantsMoza;
            bool mozaSteer = moza && !HasPlayerBinding(steer);
            bool mozaThrottle = moza && !HasPlayerBinding(throttle);
            bool mozaBrake = moza && !HasPlayerBinding(brake);
            int suctionButton = MozaSuctionButton(suction);
            bool mozaSuction = suctionButton > 0;
            bool wheelConnected = MozaWheelInput.IsConnected;
            bool useSeparateAim = !HasPlayerBinding(aim) && SeparateAimAxes;
            bool usesFlightControls = FlightConnected;
            bool flightAim = usesFlightControls && !HasPlayerBinding(aim) && !useSeparateAim;
            bool flightFire = usesFlightControls && !HasPlayerBinding(fire);
            bool flightRetract = usesFlightControls && !HasPlayerBinding(retract);
            bool flightPayOut = usesFlightControls && !HasPlayerBinding(payOut);
            bool drivingReady = Ready(steer, mozaSteer, wheelConnected) &&
                Ready(throttle, mozaThrottle, wheelConnected) && Ready(brake, mozaBrake, wheelConnected);
            bool winchReady = (useSeparateAim ? Bound(aimX) && Bound(aimY) : Ready(aim, flightAim,
                UseTwcsAim ? twcs.HasAim : T16000MManager.HasStick)) &&
                Ready(fire, flightFire, HasFlightButton(standProfile ? standProfile.fireButton : 0)) &&
                Ready(retract, flightRetract, HasFlightButton(standProfile ? standProfile.retractButton : 0)) &&
                Ready(payOut, flightPayOut, HasFlightButton(standProfile ? standProfile.payOutButton : 0));
            bool suctionReady = Ready(suction, mozaSuction, wheelConnected);
            StandConnected = drivingReady && winchReady && suctionReady;
            var aimValue = aim.ReadValue<Vector2>();
            if (useSeparateAim) aimValue = new Vector2(aimX.ReadValue<float>(), aimY.ReadValue<float>());
            bool firePressed = fire.WasPressedThisFrame();
            bool retractHeld = retract.IsPressed();
            bool payOutHeld = payOut.IsPressed();
            bool suctionPressed = suction.WasPressedThisFrame();
            if (flightAim)
                aimValue = FlightAim;
            if (flightFire)
            {
                firePressed = FlightPressedThisFrame(standProfile.fireButton);
                winchFireRequested |= firePressed;
            }
            if (flightRetract) retractHeld = FlightPressed(standProfile.retractButton);
            if (flightPayOut) payOutHeld = FlightPressed(standProfile.payOutButton);
            if (mozaSuction)
            {
                suctionPressed = wheelConnected && MozaWheelInput.GetButtonDown(suctionButton);
                suctionRequested |= suctionPressed;
            }
            // The controls that are present remain usable if another device is missing.
            SetCurrent(mozaSteer ? (wheelConnected ? MozaWheelInput.Steering : 0f) : steer.ReadValue<float>(),
                mozaThrottle ? (wheelConnected ? MozaWheelInput.Throttle : 0f) : throttle.ReadValue<float>(),
                mozaBrake ? (wheelConnected ? MozaWheelInput.Brake : 0f) : brake.ReadValue<float>(),
                aimValue, firePressed, retractHeld, payOutHeld, suctionPressed,
                Ready(throttle, mozaThrottle, wheelConnected), Ready(brake, mozaBrake, wheelConnected));

            bool HasFlightButton(int number) => UseTwcsButton(number) ? twcs.HasButton(number) : T16000MManager.HasButton(number);
        }

        private void SetCurrent(float steering, float throttleValue, float brakeValue, Vector2 aimValue,
            bool firePressed, bool retractHeld, bool payOutHeld, bool suctionPressed,
            bool throttleReady = true, bool brakeReady = true)
        {
            var tuning = Settings.axes;
            bool desktop = inputSource == InputSource.Debug;
            steering = DeadZone(steering, tuning.steeringDeadZone);
            steering = Mathf.Sign(steering) * Mathf.Pow(Mathf.Abs(steering), tuning.steeringCurve) * tuning.steeringGain;
            if (invertSteering ^ tuning.invertSteering) steering = -steering;
            if (!desktop)
            {
                aimValue = new Vector2(DeadZone(aimValue.x, tuning.aimDeadZone), DeadZone(aimValue.y, tuning.aimDeadZone));
                if (tuning.invertThrottle) throttleValue = 1f - throttleValue;
                if (tuning.invertBrake) brakeValue = 1f - brakeValue;
            }
            aimValue = Vector2.Scale(aimValue, Vector2.Scale(aimSensitivity, new Vector2(tuning.aimX, tuning.aimY)));
            if (tuning.invertAimX) aimValue.x = -aimValue.x;
            if (invertAimY ^ tuning.invertAimY) aimValue.y = -aimValue.y;
            Current = new DrivingInput(Mathf.Clamp(steering, -1f, 1f),
                throttleReady ? Mathf.Clamp01(DeadZone(throttleValue, tuning.pedalDeadZone) * tuning.throttleGain) : 0f,
                brakeReady ? Mathf.Clamp01(DeadZone(brakeValue, tuning.pedalDeadZone) * tuning.brakeGain) : 0f,
                aimValue, firePressed, retractHeld, payOutHeld, suctionPressed);
        }

        private static bool Bound(InputAction action) => action.controls.Count > 0;
        private static bool Ready(InputAction action, bool sdk, bool connected) => sdk ? connected : Bound(action);

        private void OnWinchFire(InputAction.CallbackContext context)
        {
            if (resumedFrame == Time.frameCount || !CanReadGameplay) return;
            if (inputSource == InputSource.Stand && standProfile && !HasPlayerBinding(fire) &&
                FlightConnected) return;
            if (MouseInputReady(context.control))
            {
                winchFireRequested = true;
                return;
            }
            CaptureMouse();
        }

        private void CaptureMouse()
        {
            if (!Application.isFocused || Keyboard.current?.escapeKey.isPressed == true ||
                UnityEngine.XR.XRSettings.isDeviceActive) return;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            ownsMouseCapture = true;
            capturedFrame = Time.frameCount;
        }

        private bool MouseInputReady(InputControl control)
        {
            if (inputSource != InputSource.Debug || !(control?.device is Mouse mouse)) return true;
#if UNITY_EDITOR
            // Виртуальные устройства Play Mode не управляют системным курсором.
            if (!mouse.native) return true;
#endif
            return ownsMouseCapture && Cursor.lockState == CursorLockMode.Locked && capturedFrame != Time.frameCount;
        }

        private void ReleaseMouse()
        {
            if (!ownsMouseCapture) return;
            ownsMouseCapture = false;
            winchFireRequested = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        internal bool ConsumeWinchFire()
        {
            bool requested = winchFireRequested;
            winchFireRequested = false;
            return requested;
        }

        private void OnSuction(InputAction.CallbackContext context)
        {
            if (!CanReadGameplay) return;
            if (inputSource != InputSource.Stand || MozaSuctionButton(suction) == 0)
                suctionRequested = true;
        }

        internal bool ConsumeSuctionToggle()
        {
            bool requested = suctionRequested;
            suctionRequested = false;
            return requested;
        }

        private void OnSupportTransition(InputAction.CallbackContext context)
        {
#if UNITY_EDITOR
            supportRequested = true;
#endif
        }

        internal bool ConsumeSupportTransition()
        {
            bool requested = supportRequested && inputSource == InputSource.Debug;
            supportRequested = false;
            return requested;
        }

        private static float DeadZone(float value, float zone) => Mathf.Abs(value) <= zone
            ? 0f : Mathf.Sign(value) * Mathf.Clamp01((Mathf.Abs(value) - zone) / (1f - zone));
    }
}
