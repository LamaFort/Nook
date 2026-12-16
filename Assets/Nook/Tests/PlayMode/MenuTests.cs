using System.Collections;
using System.Reflection;
using System.Runtime.InteropServices;
using MOZA;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.HID;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace Nook.Tests
{
    public sealed class MenuTests
    {
        private const string Bindings = "Nook.InputBindings.v1";
        private string savedTuning;

        [SetUp]
        public void IsolateTuning()
        {
            savedTuning = PlayerPrefs.GetString(ControlSettings.Preference);
            PlayerPrefs.DeleteKey(ControlSettings.Preference);
        }

        [TearDown]
        public void RestoreTuning()
        {
            if (string.IsNullOrEmpty(savedTuning)) PlayerPrefs.DeleteKey(ControlSettings.Preference);
            else PlayerPrefs.SetString(ControlSettings.Preference, savedTuning);
        }

        [UnityTest]
        public IEnumerator DebugMenuGrantsWorkshopBatteryBeforeSolvingThePuzzle()
        {
            try
            {
                yield return SceneManager.LoadSceneAsync("NookRoom");
                var car = Object.FindFirstObjectByType<CarController>();
                var route = Object.FindFirstObjectByType<WorkshopRoute>();
                var suction = car.GetComponent<SuctionController>();
                var menu = car.GetComponent<GameMenu>() ?? car.gameObject.AddComponent<GameMenu>();
                yield return null;
                yield return null;
                var gauge = car.transform.Find("Vuena Convertible/NookCarVisual/SuctionGauge_Fill").GetComponent<Renderer>();
                Assert.That(gauge.transform.localScale.x, Is.EqualTo(.05f).Within(.001f), "Title screen before Play");
                menu.SetScreen(GameMenu.Screen.Playing);
                Assert.That(suction.PowerAvailable, Is.False);
                // Grant the cell while a failed activation is still blinking.
                suction.Step(true, null, Vector3.up, false, Time.fixedDeltaTime);
                menu.SetScreen(GameMenu.Screen.DebugTools);
                var position = car.transform.position;

                Click("Выдать батарейку");

                Assert.That(suction.PowerAvailable, Is.True);
                Assert.That(route.Stage, Is.EqualTo(WorkshopRoute.Phase.Traverse));
                Assert.That(route.parcel.cell.gameObject.activeSelf, Is.False);
                Assert.That(route.parcel.Opened, Is.False);
                yield return null;
                yield return null;
                var ink = new MaterialPropertyBlock();
                gauge.GetPropertyBlock(ink);
                var tint = ink.GetColor("_BaseColor");
                Assert.That(gauge.transform.localScale.x, Is.EqualTo(1f).Within(.001f));
                Assert.That(tint.g, Is.GreaterThan(tint.r));
                Assert.That(car.transform.position, Is.EqualTo(position));
                Assert.That(GameObject.Find("Выдать батарейку"), Is.Null);
            }
            finally
            {
                Time.timeScale = 1f;
            }
        }

        [UnityTest]
        public IEnumerator FreeModeAppearsAfterCampaignCompletionAndStartsEquipped()
        {
            const string key = WorkshopRoute.CompletionPreference;
            int previous = PlayerPrefs.GetInt(key, -1);
            PlayerPrefs.DeleteKey(key);
            try
            {
                yield return SceneManager.LoadSceneAsync("NookRoom");
                var car = Object.FindFirstObjectByType<CarController>();
                var route = Object.FindFirstObjectByType<WorkshopRoute>();
                var menu = car.GetComponent<GameMenu>() ?? car.gameObject.AddComponent<GameMenu>();
                Assert.That(GameObject.Find("Nook menu").GetComponent<Canvas>().renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
                Assert.That(GameObject.Find("Свободный режим"), Is.Null);
                menu.SetScreen(GameMenu.Screen.Playing);
                menu.SetScreen(GameMenu.Screen.DebugTools);
                Click("Выдать гарпун");
                Assert.That(route.HasHarpoon, Is.True);
                Assert.That(route.HasBattery, Is.False);
                Assert.That(WorkshopRoute.FreeModeUnlocked, Is.False);

                PlayerPrefs.SetInt(key, 1);
                menu.SetScreen(GameMenu.Screen.Title);
                var stand = car.GetComponent<StandFeedback>();
                Assert.That(stand.GameplayActive, Is.False);
                Click("Свободный режим");
                Assert.That(stand.GameplayActive, Is.False, "The title fade is still running");
                yield return new WaitForSecondsRealtime(1.5f);
                Assert.That(menu.CurrentScreen, Is.EqualTo(GameMenu.Screen.Playing));
                Assert.That(stand.GameplayActive, Is.True);
                Assert.That(route.IsFreeMode && route.HasHarpoon && route.HasBattery, Is.True);
                Assert.That(car.transform.position.y, Is.LessThan(.15f));
                menu.SetScreen(GameMenu.Screen.Paused);
                Assert.That(stand.GameplayActive, Is.False);
                Click("Продолжить");
                Assert.That(stand.GameplayActive, Is.True);
            }
            finally
            {
                if (previous < 0) PlayerPrefs.DeleteKey(key); else PlayerPrefs.SetInt(key, previous);
                Time.timeScale = 1f;
            }
        }

        [UnityTest]
        public IEnumerator SettingsChangeGameplayValuesAndReturnToPause()
        {
            var options = PlayerOptions.Current;
            string saved = JsonUtility.ToJson(options);
            try
            {
                yield return SceneManager.LoadSceneAsync("NookRoom");
                var car = Object.FindFirstObjectByType<CarController>();
                var menu = car.GetComponent<GameMenu>() ?? car.gameObject.AddComponent<GameMenu>();
                menu.SetScreen(GameMenu.Screen.Paused);
                Click("Настройки");
                Click("Звук");
                GameObject.Find("Мотор slider").GetComponent<Slider>().value = 3;
                Assert.That(options.SoundGain("motor"), Is.EqualTo(.15f).Within(.001f));
                Click("Назад");
                Click("Интерфейс");
                int oldShape = options.sightShape;
                Click("Форма прицела binding");
                Assert.That(options.sightShape, Is.EqualTo((oldShape + 1) % 3));
                Click("Назад");
                Click("Экран и графика");
                Click("Качество");
                Click("Низкое");
                Assert.That(options.renderScale,
                    Is.EqualTo(.8f).Within(.001f));
                Click("Назад");
                Click("Камера и VR");
                GameObject.Find("Высота посадки, см slider").GetComponent<Slider>().value = 20;
                Assert.That(options.seatHeight, Is.EqualTo(.01f).Within(.0001f));
                Click("Назад");
                Click("Игра");
                Click("Повторить обучение");
                Click("Назад");
                Click("Журнал задания");
                Click("Назад");
                Click("Назад");
                Click("Назад");
                Assert.That(menu.CurrentScreen, Is.EqualTo(GameMenu.Screen.Paused));
            }
            finally
            {
                JsonUtility.FromJsonOverwrite(saved, options);
                options.Save();
                Time.timeScale = 1;
            }
        }

        [UnityTest]
        public IEnumerator KeyboardAndWheelCanAdjustAndPersistStandSettingsInHeadsetMenu()
        {
            var behavior = InputSystem.settings.backgroundBehavior;
            var editorBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                yield return SceneManager.LoadSceneAsync("NookRoom");
                var input = Object.FindFirstObjectByType<InputMapper>();
                var menu = input.GetComponent<GameMenu>() ?? input.gameObject.AddComponent<GameMenu>();
                menu.enabled = false;
                menu.UpdateInterface(true);
                var lines = input.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals.CurveVisualController>(true);
                Assert.That(lines.Length, Is.GreaterThan(0));
                foreach (var line in lines) Assert.That(line.gameObject.activeSelf, Is.False);
                yield return null;
                Click("Настройки");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.DownArrow));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                menu.UpdateInterface(true);
                Assert.That(EventSystem.current.currentSelectedGameObject.name, Is.EqualTo("Звук"));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                menu.UpdateInterface(true);
                Click("Управление");
                Click("Руль и педали");
                yield return null;
                Canvas.ForceUpdateCanvases();
                var slider = GameObject.Find("Чувствительность slider").GetComponent<Slider>();
                Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(slider.gameObject));
                PublishMoza("SetButton", (int)MozaButton.DpadRight, true, 1, 0);
                menu.UpdateInterface(true);
                Assert.That(input.Settings.axes.steeringGain, Is.EqualTo(1.05f).Within(.001f));
                PublishMoza("SetButton", (int)MozaButton.DpadRight, false, 0, 1);
                menu.UpdateInterface(true);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.RightArrow));
                InputSystem.Update();
                menu.UpdateInterface(true);
                Assert.That(input.Settings.axes.steeringGain, Is.EqualTo(1.10f).Within(.001f));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                menu.UpdateInterface(true);
                Click("Назад");
                Click("Назад");
                Click("Стенд");
                Click("Платформа 4DoF");
                yield return null;
                Canvas.ForceUpdateCanvases();
                foreach (string label in new[] { "Интенсивность движения", "Сглаживание, с", "Наклон, °/с",
                    "Изменение рыскания, °/с²", "Изменение ускорения, м/с³" })
                    Assert.That(GameObject.Find(label + " slider").GetComponent<Slider>().normalizedValue, Is.EqualTo(.5f), label);
                GameObject.Find("Наклон, °/с slider").GetComponent<Slider>().value = 6;
                Assert.That(input.Settings.motion.tiltSpeed, Is.EqualTo(2f));
                Assert.That(ControlSettings.Load().motion.tiltSpeed, Is.EqualTo(2f));
                Assert.That(ControlSettings.Load().axes.steeringGain, Is.EqualTo(1.10f).Within(.001f));
                Assert.That(GameObject.Find("Paper panel").GetComponent<RectTransform>().rect.height, Is.LessThan(900f));
                Click("Восстановить значения");
                Click("Да");
                Assert.That(ControlSettings.Load().motion.tiltSpeed, Is.EqualTo(22.75f));
                Click("Назад");
                Click("Отдача руля");
                var limit = GameObject.Find("Предел момента slider").GetComponent<Slider>();
                Assert.That(limit.normalizedValue, Is.EqualTo(.5f));
                Assert.That(GameObject.Find("Скорость изменения силы slider").GetComponent<Slider>().normalizedValue, Is.EqualTo(.5f));
                limit.value = 5;
                Assert.That(ControlSettings.Load().wheel.forceLimit, Is.EqualTo(.05f).Within(.00001f));
                Click("Восстановить значения");
                Click("Да");
                Assert.That(ControlSettings.Load().wheel.forceLimit, Is.EqualTo(.5f));
                Assert.That(ControlSettings.Load().axes.steeringGain, Is.EqualTo(1.10f).Within(.001f));
                Click("Назад");
                Click("Проверка устройств");
                Assert.That(menu.CurrentScreen, Is.EqualTo(GameMenu.Screen.Tuning));
            }
            finally
            {
                PublishMoza("SetButton", (int)MozaButton.DpadRight, false, 0, 0);
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = behavior;
                InputSystem.settings.editorInputBehaviorInPlayMode = editorBehavior;
                Time.timeScale = 1f;
            }
        }

        [UnityTest]
        public IEnumerator HeadsetMenuAndDrivingUseTheWheelAndSeparateThrottle() => ExerciseFlightController(false);

        [UnityTest]
        public IEnumerator LabJoystickControlsWinchAndReportsStandReadiness() => ExerciseFlightController(true);

        private IEnumerator ExerciseFlightController(bool labJoystick)
        {
            var behavior = InputSystem.settings.backgroundBehavior;
            var editorBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            int completionPreference = PlayerPrefs.GetInt(WorkshopRoute.CompletionPreference, -1);
            PlayerPrefs.DeleteKey(WorkshopRoute.CompletionPreference);
            int sourcePreference = PlayerPrefs.GetInt("Nook.InputSource", -1);
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var throttle = AddFlightDevice(labJoystick);
            try
            {
                PublishMoza("SetConnected", true);
                InputSystem.QueueStateEvent(throttle, new FlightReport(0));
                yield return SceneManager.LoadSceneAsync("NookRoom");
                var input = Object.FindFirstObjectByType<InputMapper>();
                var menu = input.GetComponent<GameMenu>() ?? input.gameObject.AddComponent<GameMenu>();
                menu.enabled = false;
                input.SelectAutomaticSource();
                yield return null;
                menu.UpdateInterface(true);
                Assert.That(input.FlightName, Is.EqualTo(labJoystick ? "T.16000M" : "TWCS"));
                Assert.That(input.Source, Is.EqualTo(InputSource.Stand));
                var sheet = EquipmentGuide.Draw(menu.transform, input, EquipmentGuide.Tool.Winch);
                var device = sheet.Find("Device");
                Assert.That(device.GetComponent<RawImage>().texture.name, Is.EqualTo(labJoystick ? "Joystick" : "Throttle"));
                Assert.That(device.Find("Button 1") != null, Is.EqualTo(labJoystick));
                Object.Destroy(sheet.gameObject);
                Assert.That(GameObject.Find("Nook menu").GetComponent<Canvas>().renderMode, Is.EqualTo(RenderMode.WorldSpace));
                Assert.That(GameObject.Find("Nook title backdrop"), Is.Null);
                Assert.That(input.GetComponentInChildren<Camera>().enabled, Is.True);
                yield return null;
                Canvas.ForceUpdateCanvases();

                PublishMoza("SetButton", (int)MozaButton.DpadDown, true, 1, 0);
                menu.UpdateInterface(true);
                Assert.That(EventSystem.current.currentSelectedGameObject.name, Is.EqualTo("Настройки"));
                PublishMoza("SetButton", (int)MozaButton.DpadDown, false, 0, 1);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.UpArrow));
                InputSystem.Update();
                menu.UpdateInterface(true);
                Assert.That(EventSystem.current.currentSelectedGameObject.name, Is.EqualTo("Играть"));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                PublishMoza("SetButton", (int)MozaButton.A, true, 1, 0);
                menu.UpdateInterface(true);
                PublishMoza("SetButton", (int)MozaButton.A, false, 0, 1);
                yield return new WaitForSecondsRealtime(1.30f);
                Assert.That(menu.CurrentScreen, Is.EqualTo(GameMenu.Screen.Playing));
                Assert.That(input.Suspended, Is.False);

                var body = input.GetComponent<Rigidbody>();
                var start = body.position;
                PublishMoza("SetSteering", .42f, 10f, 900f, 0f, 0f, (short)200);
                PublishMoza("SetPedals", .8f, 0f, 0f, 0f, false, 0);
                for (int tick = 0; tick < 32; tick++) yield return new WaitForFixedUpdate();
                Assert.That(input.StandConnected, Is.True);
                Assert.That(input.Current.Steer, Is.GreaterThan(.30f));
                Assert.That(input.Current.Throttle, Is.GreaterThan(.70f));
                Assert.That(Vector3.Distance(body.position, start), Is.GreaterThan(.08f));

                input.Settings.axes.invertThrottle = input.Settings.axes.invertBrake = true;
                PublishMoza("SetConnected", false);
                yield return null;
                Assert.That(input.Current.Throttle, Is.Zero, "Disconnected inverted gas must stay released");
                Assert.That(input.Current.Brake, Is.Zero, "Disconnected inverted brake must stay released");
                input.Settings.axes.invertThrottle = input.Settings.axes.invertBrake = false;
                PublishMoza("SetConnected", true);

                Time.timeScale = 0f;
                PublishMoza("SetButton", (int)MozaButton.X, true, 1, 0);
                InputSystem.QueueStateEvent(throttle, new FlightReport(7) { x = 55000, y = 16000 });
                yield return null;
                Assert.That(input.Current.WinchAim.x, Is.GreaterThan(.3f));
                Assert.That(input.Current.WinchAim.y, Is.GreaterThan(.3f));
                Assert.That(input.Current.WinchRetract && input.Current.WinchPayOut, Is.True);
                Assert.That(input.ConsumeWinchFire(), Is.True);
                Assert.That(input.ConsumeSuctionToggle(), Is.True);
                PublishMoza("SetButton", (int)MozaButton.X, false, 0, 1);
                Time.timeScale = 1f;

                PublishMoza("SetButton", (int)MozaButton.Menu, true, 1, 0);
                menu.UpdateInterface(true);
                PublishMoza("SetButton", (int)MozaButton.Menu, false, 0, 1);
                Assert.That(menu.CurrentScreen, Is.EqualTo(GameMenu.Screen.Paused));
                Assert.That(input.Suspended, Is.True);
                InputSystem.QueueStateEvent(throttle, new FlightReport(1 << 5));
                yield return null;
                menu.UpdateInterface(true);
                Assert.That(menu.CurrentScreen, Is.EqualTo(GameMenu.Screen.Playing));
                InputSystem.RemoveDevice(throttle);
                yield return null;
                Assert.That(input.FlightConnected, Is.False);
                Assert.That(input.StandConnected, Is.False);

                throttle = AddFlightDevice(labJoystick);
                InputSystem.QueueStateEvent(throttle, new FlightReport(0));
                yield return new WaitForSecondsRealtime(.35f);
                Assert.That(input.FlightConnected && input.StandConnected, Is.True, "Reconnect without reloading");
                InputSystem.QueueStateEvent(throttle, new FlightReport(7) { x = 55000, y = 16000 });
                yield return null;
                Assert.That(input.Current.WinchAim.x, Is.GreaterThan(.3f));
                Assert.That(input.Current.WinchRetract && input.Current.WinchPayOut, Is.True);
                Assert.That(input.ConsumeWinchFire(), Is.True);
            }
            finally
            {
                PublishMoza("SetConnected", false);
                InputSystem.RemoveDevice(keyboard);
                if (throttle.added) InputSystem.RemoveDevice(throttle);
                if (completionPreference < 0) PlayerPrefs.DeleteKey(WorkshopRoute.CompletionPreference);
                else PlayerPrefs.SetInt(WorkshopRoute.CompletionPreference, completionPreference);
                if (sourcePreference < 0) PlayerPrefs.DeleteKey("Nook.InputSource");
                else PlayerPrefs.SetInt("Nook.InputSource", sourcePreference);
                InputSystem.settings.backgroundBehavior = behavior;
                InputSystem.settings.editorInputBehaviorInPlayMode = editorBehavior;
                Time.timeScale = 1f;
            }
        }

        [UnityTest]
        public IEnumerator HeadsetMenuStaysInPlaceAndIgnoresGaze()
        {
            const string key = "Nook.MasterVolume";
            float saved = PlayerPrefs.GetFloat(key, -1f);
            float volume = AudioListener.volume;
            var behavior = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            PlayerPrefs.SetFloat(key, .85f);
            var controller = InputSystem.AddDevice<XRSimulatedController>();
            InputSystem.SetDeviceUsage(controller, CommonUsages.RightHand);
            try
            {
                yield return SceneManager.LoadSceneAsync("NookRoom");
                var input = Object.FindFirstObjectByType<InputMapper>();
                var menu = input.GetComponent<GameMenu>() ?? input.gameObject.AddComponent<GameMenu>();
                menu.enabled = false;
                menu.UpdateInterface(true);
                menu.SetScreen(GameMenu.Screen.Settings);
                Click("Звук");
                yield return null;
                Canvas.ForceUpdateCanvases();
                var slider = GameObject.Find("Volume slider").GetComponent<Slider>();
                var canvas = slider.GetComponentInParent<Canvas>().transform;
                Vector3 position = canvas.position;
                Quaternion rotation = canvas.rotation;
                float initialVolume = slider.value;
                var selected = EventSystem.current.currentSelectedGameObject;
                var eye = input.GetComponentInChildren<Camera>();
                eye.transform.LookAt(slider.transform.position);
                InputSystem.QueueStateEvent(controller, new XRSimulatedControllerState().WithButton(ControllerButton.TriggerButton));
                InputSystem.Update();
                yield return null;
                yield return null;
                Assert.That(slider.value, Is.EqualTo(initialVolume));
                Assert.That(EventSystem.current.currentSelectedGameObject, Is.SameAs(selected));
                slider.value = 0f;
                Click("Назад");
                Click("Камера и VR");
                Assert.That(Vector3.Distance(canvas.position, position), Is.LessThan(.0001f));
                Assert.That(Quaternion.Angle(canvas.rotation, rotation), Is.LessThan(.1f));
                Assert.That(AudioListener.volume, Is.Zero);
                Assert.That(PlayerPrefs.GetFloat(key), Is.Zero);
                foreach (var source in Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
                    Assert.That(source.ignoreListenerVolume, Is.False, source.name);
            }
            finally
            {
                InputSystem.RemoveDevice(controller);
                InputSystem.settings.backgroundBehavior = behavior;
                if (saved < 0f) PlayerPrefs.DeleteKey(key); else PlayerPrefs.SetFloat(key, saved);
                AudioListener.volume = volume;
                Time.timeScale = 1f;
            }
        }

        [UnityTest]
        public IEnumerator PauseNavigationIgnoresHeldGameplayStick()
        {
            yield return SceneManager.LoadSceneAsync("NookRoom");
            var menu = Object.FindFirstObjectByType<GameMenu>();
            menu.enabled = false;
            var pad = InputSystem.AddDevice<Gamepad>();
            try
            {
                menu.UpdateInterface(true);
                menu.SetScreen(GameMenu.Screen.Playing);
                InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = Vector2.up });
                InputSystem.Update();
                menu.SetScreen(GameMenu.Screen.Paused);
                PublishMoza("SetConnected", true);
                PublishMoza("SetButton", (int)MozaButton.DpadDown, true, 1, 0);
                menu.UpdateInterface(true);
                Assert.That(EventSystem.current.currentSelectedGameObject.name, Is.EqualTo("Вернуться к чекпоинту"));
                PublishMoza("SetButton", (int)MozaButton.DpadDown, false, 0, 1);
                yield return new WaitForSecondsRealtime(.42f);
                menu.UpdateInterface(true);
                Assert.That(EventSystem.current.currentSelectedGameObject.name, Is.EqualTo("Вернуться к чекпоинту"));
            }
            finally
            {
                PublishMoza("SetButton", (int)MozaButton.DpadDown, false, 0, 0);
                PublishMoza("SetConnected", false);
                InputSystem.RemoveDevice(pad);
                Time.timeScale = 1f;
            }
        }

        [UnityTest]
        public IEnumerator HeadsetBackOnWheelKeepsMenuAnchoredWhileLookingDown()
        {
            yield return SceneManager.LoadSceneAsync("NookRoom");
            var input = Object.FindFirstObjectByType<InputMapper>();
            var menu = input.GetComponent<GameMenu>();
            menu.enabled = false;
            menu.UpdateInterface(true);
            menu.SetScreen(GameMenu.Screen.Settings);
            Click("Управление");
            Assert.That(menu.CurrentScreen, Is.EqualTo(GameMenu.Screen.Controls));

            var canvas = GameObject.Find("Nook menu").transform;
            Vector3 position = canvas.position;
            Quaternion rotation = canvas.rotation;
            var eye = input.GetComponentInChildren<Camera>();
            eye.transform.rotation = Quaternion.Euler(68f, eye.transform.eulerAngles.y, 0f);

            var seat = input.GetComponent<SeatedView>();
            var pendingRecenter = typeof(SeatedView).GetField("resetRequested", BindingFlags.Instance | BindingFlags.NonPublic);
            pendingRecenter.SetValue(seat, false);
            int previousButton = PlayerOptions.Current.recenterButton;
            try
            {
                PlayerOptions.Current.recenterButton = (int)MozaButton.B;
                PublishMoza("SetConnected", true);
                PublishMoza("SetButton", (int)MozaButton.B, true, 1, 0);
                menu.UpdateInterface(true);

                Assert.That(menu.CurrentScreen, Is.EqualTo(GameMenu.Screen.Settings));
                Assert.That(Vector3.Distance(canvas.position, position), Is.LessThan(.0001f));
                Assert.That(Quaternion.Angle(canvas.rotation, rotation), Is.LessThan(.1f));
                Assert.That(pendingRecenter.GetValue(seat), Is.False);
            }
            finally
            {
                PublishMoza("SetButton", (int)MozaButton.B, false, 0, 0);
                PublishMoza("SetConnected", false);
                PlayerOptions.Current.recenterButton = previousButton;
                Time.timeScale = 1f;
            }
        }

        [UnityTest]
        public IEnumerator HeadsetPagesShareAnAnchorUntilTheMenuCloses()
        {
            yield return SceneManager.LoadSceneAsync("NookRoom");
            var input = Object.FindFirstObjectByType<InputMapper>();
            var menu = input.GetComponent<GameMenu>();
            menu.enabled = false;
            menu.UpdateInterface(true);
            var canvas = GameObject.Find("Nook menu").GetComponent<Canvas>();
            var eye = input.GetComponentInChildren<Camera>().transform;
            Vector3 position = canvas.transform.position;
            Quaternion rotation = canvas.transform.rotation;
            var angles = new[] { new Vector3(65f, 35f, 0f), new Vector3(-30f, -55f, 0f) };
            int step = 0;
            try
            {
                Visit("Настройки", "Экран и графика", "Качество", "Назад", "Назад");
                Visit("Звук", "Назад");
                Visit("Камера и VR", "Центрировать посадку", "Назад", "Интерфейс", "Назад");
                Visit("Управление", "Служебные кнопки", "Назад", "Кнопки управления",
                    "Лебёдка →", "Сбросить", "Отмена", "Назад", "Назад");
                Visit("Управление", "Руль и педали", "Назад", "Прицел и лебёдка", "Назад", "Назад");
                Visit("Игра", "Повторить обучение", "Назад", "Журнал задания", "Назад", "Назад");
                Visit("Стенд", "Платформа 4DoF", "Назад", "Отдача руля", "Назад",
                    "Проверка устройств", "Назад", "Тест платформы", "Отмена",
                    "Центровка 4DOF", "Да", "Остановить / Назад", "Назад", "Назад");

                menu.UpdateInterface(false);
                eye.rotation = Quaternion.Euler(angles[0]);
                menu.UpdateInterface(true);
                AssertAnchor("Возврат изображения в шлем");
                Visit("Выход", "Отмена");

                menu.SetScreen(GameMenu.Screen.Playing);
                eye.rotation = Quaternion.Euler(angles[1]);
                menu.SetScreen(GameMenu.Screen.Paused);
                Assert.That(Quaternion.Angle(canvas.transform.rotation, rotation), Is.GreaterThan(5f));
                position = canvas.transform.position;
                rotation = canvas.transform.rotation;
                Visit("Журнал задания", "Назад", "Начать заново", "Отмена", "Настройки", "Назад");
                menu.SetScreen(GameMenu.Screen.DebugTools);
                AssertAnchor("Отладка");
                menu.SetScreen(GameMenu.Screen.Finished);
                AssertAnchor("Финиш");
            }
            finally
            {
                Time.timeScale = 1f;
            }

            void Visit(params string[] buttons)
            {
                foreach (string button in buttons)
                {
                    eye.rotation = Quaternion.Euler(angles[step++ % angles.Length]);
                    Click(button);
                    AssertAnchor(button);
                }
            }

            void AssertAnchor(string transition)
            {
                Assert.That(canvas.renderMode, Is.EqualTo(RenderMode.WorldSpace), transition);
                Assert.That(Vector3.Distance(canvas.transform.position, position), Is.LessThan(.0001f), transition);
                Assert.That(Quaternion.Angle(canvas.transform.rotation, rotation), Is.LessThan(.1f), transition);
                Canvas.ForceUpdateCanvases();
                var panel = (RectTransform)GameObject.Find("Paper panel").transform;
                Assert.That(Vector3.Distance(panel.TransformPoint(panel.rect.center), position), Is.LessThan(.0001f), transition);
            }
        }

        private static void PublishMoza(string name, params object[] values) =>
            typeof(MozaWheelInput).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, values);

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct FlightReport : IInputStateTypeInfo
        {
            public byte reportId;
            public ushort x, y;
            public byte buttons;
            public FourCC format => new('H', 'I', 'D');

            internal FlightReport(byte buttons) { reportId = 1; x = y = 32768; this.buttons = buttons; }
        }

        private static InputDevice AddFlightDevice(bool labJoystick)
        {
            var elements = new HID.HIDElementDescriptor[8];
            elements[0] = Element(HID.UsagePage.GenericDesktop, (int)HID.GenericDesktop.X, 8, 16, 65535);
            elements[1] = Element(HID.UsagePage.GenericDesktop, (int)HID.GenericDesktop.Y, 24, 16, 65535);
            for (int i = 0; i < 6; i++) elements[i + 2] = Element(HID.UsagePage.Button, i + 1, 40 + i, 1, 1);
            var descriptor = new HID.HIDDeviceDescriptor
            {
                vendorId = 0x044f, productId = labJoystick ? 0xb10a : 0xb687, usagePage = HID.UsagePage.GenericDesktop,
                usage = (int)HID.GenericDesktop.Joystick, inputReportSize = 6, elements = elements
            };
            return InputSystem.AddDevice(new InputDeviceDescription
            {
                interfaceName = "HID", product = labJoystick ? "T.16000M Joystick" : "TWCS Throttle", capabilities = descriptor.ToJson()
            });

            static HID.HIDElementDescriptor Element(HID.UsagePage page, int usage, int bit, int width, int max) => new()
            {
                usagePage = page, usage = usage, reportType = HID.HIDReportType.Input, reportId = 1,
                reportOffsetInBits = bit, reportSizeInBits = width, logicalMax = max, flags = HID.HIDElementFlags.Variable
            };
        }

        [UnityTest]
        public IEnumerator EquipmentGuideFollowsRemapsAndReturnsToRouteHints()
        {
            string prior = PlayerPrefs.GetString(Bindings);
            PlayerPrefs.DeleteKey(Bindings);
            try
            {
                yield return SceneManager.LoadSceneAsync("NookRoom");
                var input = Object.FindFirstObjectByType<InputMapper>();
                var menu = input.GetComponent<GameMenu>() ?? input.gameObject.AddComponent<GameMenu>();
                menu.enabled = false;
                menu.SetScreen(GameMenu.Screen.Playing);
                var route = Object.FindFirstObjectByType<WorkshopRoute>();
                route.GrantHarpoon();
                menu.UpdateRouteHint(0);
                menu.UpdateRouteHint(1);
                var hud = GameObject.Find("Route hint").GetComponent<Canvas>();
                var card = (RectTransform)hud.transform.Find("Hint card");
                Assert.That(input.Suspended, Is.False);
                Assert.That(card.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
                Assert.That(Key("Stand WinchFireOrReturn"), Is.EqualTo("1"));
                Assert.That(Key("Stand WinchRetract"), Is.EqualTo("2"));
                Assert.That(Key("Stand WinchPayOut"), Is.EqualTo("3"));
                Assert.That(Key("PC WinchFireOrReturn"), Is.EqualTo("ЛКМ"));
                Assert.That(Key("PC WinchRetract"), Is.EqualTo("X"));
                Assert.That(Key("PC WinchPayOut"), Is.EqualTo("Z"));

                menu.SetScreen(GameMenu.Screen.Paused);
                menu.UpdateRouteHint(65);
                Assert.That(hud.enabled, Is.False);
                Click("Журнал задания");
                Click("Схемы управления");
                Assert.That(GameObject.Find("Присоска →"), Is.Null);
                Click("Назад");
                Click("Назад");
                Assert.That(menu.CurrentScreen, Is.EqualTo(GameMenu.Screen.Paused));
                Assert.That(input.SavePlayerBinding(input.GetBindingAction(InputSource.Debug, "WinchRetract"),
                    0, "<Keyboard>/q"), Is.True);
                Assert.That(input.SavePlayerBinding(input.GetBindingAction(InputSource.Stand, "WinchPayOut"),
                    0, "<Joystick>/button4"), Is.True);
                menu.SetScreen(GameMenu.Screen.Playing);
                menu.UpdateInterface(true);
                menu.UpdateRouteHint(1);
                Assert.That(hud.renderMode, Is.EqualTo(RenderMode.WorldSpace));
                Assert.That(hud.enabled, Is.True);
                Assert.That(Key("PC WinchRetract"), Is.EqualTo("Q"));
                Assert.That(Key("Stand WinchPayOut"), Is.EqualTo("4"));
                Assert.That(GameObject.Find("Button 3"), Is.Null);
                Assert.That(GameObject.Find("Button 4"), Is.Not.Null);
                Assert.That(card.anchoredPosition.x + card.rect.width, Is.LessThan(720f));
                Assert.That(route.ControlHintReady, Is.False);
                menu.UpdateInterface(false);
                menu.UpdateRouteHint(15);
                Assert.That(hud.enabled, Is.False);
                menu.UpdateRouteHint(14);
                Assert.That(hud.enabled, Is.True);
                Assert.That(hud.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
                Assert.That(GameObject.Find("Equipment guide"), Is.Null);
                Assert.That(card.GetComponentInChildren<Text>().text, Is.EqualTo(route.Objective));

                route.GrantBattery();
                menu.UpdateRouteHint(0);
                Assert.That(Key("Stand SuctionToggle"), Is.EqualTo("X"));
                Assert.That(Key("PC SuctionToggle"), Is.EqualTo("C"));
                Assert.That(GameObject.Find("Button X"), Is.Not.Null);
                menu.SetScreen(GameMenu.Screen.Paused);
                Assert.That(input.SaveMozaSuctionButton(input.GetBindingAction(InputSource.Stand, "SuctionToggle"),
                    (int)MozaButton.Y), Is.True);
                menu.SetScreen(GameMenu.Screen.Playing);
                menu.UpdateRouteHint(1);
                Assert.That(Key("Stand SuctionToggle"), Is.EqualTo("Y"));
                Assert.That(GameObject.Find("Button X"), Is.Null);
                Assert.That(GameObject.Find("Button Y"), Is.Not.Null);

                static string Key(string name) => GameObject.Find(name).GetComponentInChildren<Text>().text;
            }
            finally
            {
                if (string.IsNullOrEmpty(prior)) PlayerPrefs.DeleteKey(Bindings);
                else PlayerPrefs.SetString(Bindings, prior);
                PlayerPrefs.Save();
                Time.timeScale = 1f;
            }
        }

        [UnityTest]
        public IEnumerator MenuPausesGameplayAndSavesRemappedThrottle()
        {
            var background = InputSystem.settings.backgroundBehavior;
            var editorBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            string prior = PlayerPrefs.GetString(Bindings);
            PlayerPrefs.DeleteKey(Bindings);
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                yield return SceneManager.LoadSceneAsync("NookRoom");
                var input = Object.FindFirstObjectByType<InputMapper>();
                var menu = input.GetComponent<GameMenu>() ?? input.gameObject.AddComponent<GameMenu>();
                var body = input.GetComponent<Rigidbody>();
                Assert.That(Time.timeScale, Is.Zero);
                Assert.That(input.Suspended, Is.True);
                yield return null;
                var titleCamera = GameObject.Find("Nook title flythrough").GetComponent<Camera>();
                var cockpitCamera = input.GetComponentInChildren<Camera>();
                var reticle = GameObject.Find("Winch Reticle").GetComponent<Renderer>();
                Assert.That(GameObject.Find("Gaze marker"), Is.Null);
                Assert.That(reticle.enabled, Is.False);
                var startingView = titleCamera.transform.position;
                yield return new WaitForSecondsRealtime(.85f);
                Assert.That(Vector3.Distance(startingView, titleCamera.transform.position), Is.GreaterThan(.005f));
                Assert.That(titleCamera.enabled && !cockpitCamera.enabled, Is.True);
                Click("Настройки");
                Click("Звук");
                Assert.That(GameObject.Find("Мелодия главного меню slider"), Is.Not.Null);
                Assert.That(GameObject.Find("Кнопки меню slider"), Is.Not.Null);
                Assert.That(GameObject.Find("Набор звуков binding"), Is.Null);
                Assert.That(GameObject.Find("Прослушать"), Is.Null);
                Click("Назад");
                Click("Управление");
                Click("Кнопки управления");
                Click("Газ binding");
                Assert.That(GameObject.Find("Binding prompt"), Is.Not.Null);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.I));
                InputSystem.Update();
                yield return new WaitForSecondsRealtime(.19f);
                Assert.That(GameObject.Find("Binding prompt"), Is.Null);
                Assert.That(PlayerPrefs.GetString(Bindings), Does.Contain("<Keyboard>/i").IgnoreCase);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                Click("Назад");
                Click("Назад");
                Click("Назад");
                Click("Играть");
                yield return new WaitForSecondsRealtime(.20f);
                var fade = GameObject.Find("Nook start fade").GetComponentInChildren<Image>();
                Assert.That(fade.color.a, Is.InRange(.04f, .98f));
                Assert.That(input.Suspended, Is.True);
                float deadline = Time.realtimeSinceStartup + 2;
                while ((!cockpitCamera.enabled || fade.color.a >= .99f) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.That(cockpitCamera.enabled && input.Suspended, Is.True);
                var firstCockpitPosition = cockpitCamera.transform.localPosition;
                var firstWorldPosition = cockpitCamera.transform.position;
                while (input.Suspended && Time.realtimeSinceStartup < deadline)
                {
                    Assert.That(Vector3.Distance(firstCockpitPosition, cockpitCamera.transform.localPosition), Is.LessThan(.001f),
                        "The camera must keep its seat throughout the reveal.");
                    yield return null;
                }
                yield return null;
                Assert.That(Vector3.Distance(firstWorldPosition, cockpitCamera.transform.position), Is.LessThan(.004f),
                    "The car must settle before the cockpit becomes visible.");
                Assert.That(Time.timeScale, Is.EqualTo(1f));
                Assert.That(input.Suspended, Is.False);
                Assert.That(titleCamera.enabled, Is.False);
                Assert.That(cockpitCamera.enabled, Is.True);
                Assert.That(reticle.enabled, Is.False, "Harpoon is locked at the campaign start.");
                Assert.That(fade.color.a, Is.Zero);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.I));
                InputSystem.Update();
                yield return new WaitForSeconds(.7f);
                Assert.That(input.Current.Throttle, Is.GreaterThan(.9f),
                    $"Source {input.Source}, key pressed {keyboard.iKey.isPressed}, storage {PlayerPrefs.GetString(Bindings)}");
                Assert.That(body.linearVelocity.magnitude, Is.GreaterThan(.1f));
                var motor = GameObject.Find("Drive motor").GetComponent<AudioSource>();
                Assert.That(motor.clip.name, Is.EqualTo("motor"));
                Assert.That(motor.volume, Is.InRange(.01f, .068f));

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
                InputSystem.Update();
                yield return null;
                yield return null;
                Assert.That(input.Suspended, Is.True);
                Assert.That(Time.timeScale, Is.Zero);
                Assert.That(reticle.enabled, Is.False);
                Click("Настройки");
                Click("Управление");
                Click("Кнопки управления");
                Click("Сбросить");
                Click("Да");
                Assert.That(PlayerPrefs.GetString(Bindings), Does.Not.Contain("<Keyboard>/i").IgnoreCase);
                Click("Назад");
                Click("Назад");
                Click("Назад");
                Click("Продолжить");
                Object.Destroy(menu);
                yield return null;
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editorBehavior;
                if (string.IsNullOrEmpty(prior)) PlayerPrefs.DeleteKey(Bindings);
                else PlayerPrefs.SetString(Bindings, prior);
                PlayerPrefs.Save();
                Time.timeScale = 1f;
            }
        }

        [UnityTest]
        public IEnumerator MusicFollowsMenuGameplayAndPause()
        {
            const string preference = "Nook.PlayerOptions.v1";
            string saved = PlayerPrefs.GetString(preference);
            try
            {
                PlayerPrefs.DeleteKey(preference);
                PlayerOptions.ClearCache();
                yield return SceneManager.LoadSceneAsync("NookRoom");
                var menu = Object.FindFirstObjectByType<GameMenu>();
                yield return new WaitForSecondsRealtime(1f);
                var music = System.Array.Find(menu.GetComponents<AudioSource>(), source => source.loop && source.clip);
                Assert.That(music, Is.Not.Null);
                var title = music.clip;
                Assert.That(music.volume, Is.EqualTo(.30f).Within(.001f));
                Assert.That(menu.UpdateProgressReset(true, 3.99f), Is.False);
                Assert.That(menu.UpdateProgressReset(false, 0f), Is.False);
                Assert.That(menu.UpdateProgressReset(true, .02f), Is.False);
                menu.SetScreen(GameMenu.Screen.Playing);
                yield return new WaitForSecondsRealtime(.8f);
                var track = Resources.Load<AudioClip>("NookAudio/ForgetMeNot");
                Assert.That(track, Is.Not.Null);
                Assert.That(track.length, Is.GreaterThan(30f));
                Assert.That(music.clip, Is.SameAs(track).And.Not.SameAs(title));
                Assert.That(music.loop, Is.True);
                Assert.That(music.volume, Is.EqualTo(.20f).Within(.001f));
                menu.SetScreen(GameMenu.Screen.Paused);
                yield return new WaitForSecondsRealtime(.6f);
                Assert.That(music.volume, Is.EqualTo(.07f).Within(.001f));
                Assert.That(menu.UpdateProgressReset(true, 4f), Is.False);
                PlayerOptions.Current.gameplayMusic = .24f;
                PlayerOptions.Current.Save();
                PlayerOptions.ClearCache();
                menu.SetScreen(GameMenu.Screen.Playing);
                yield return new WaitForSecondsRealtime(.7f);
                Assert.That(music.volume, Is.EqualTo(.24f).Within(.001f));
                Assert.That(PlayerOptions.Current.music, Is.EqualTo(.30f));
            }
            finally
            {
                if (string.IsNullOrEmpty(saved)) PlayerPrefs.DeleteKey(preference);
                else PlayerPrefs.SetString(preference, saved);
                PlayerOptions.ClearCache();
                Time.timeScale = 1f;
            }
        }

        private static void Click(string name)
        {
            var button = GameObject.Find(name)?.GetComponent<Button>();
            Assert.That(button, Is.Not.Null, name);
            button.onClick.Invoke();
        }
    }
}
