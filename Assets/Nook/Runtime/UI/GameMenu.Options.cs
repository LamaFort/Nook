using System;
using System.Linq;
using MOZA;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;
using Display = UnityEngine.Screen;

namespace Nook
{
    public sealed partial class GameMenu
    {
        private static readonly string[] Sections = { "Экран и графика", "Звук", "Камера и VR", "Управление", "Интерфейс", "Игра", "Стенд" };
        private static PlayerOptions Options => PlayerOptions.Current;
        private const string VestSection = "Жилет TactSuit Air";
        private VestFeedback vest;
        private int vestEffect;
        private string sectionName, waitingKey;
        private bool journalFromPause, displayPending, captureStand;
        private EquipmentGuide.Tool handbookPage;
        private bool handbookFromJournal;
        private float displayDeadline;
        private int oldWidth, oldHeight;
        private FullScreenMode oldMode;
        private UniversalRenderPipelineAsset sourcePipeline, runtimePipeline;
        private static int? defaultVSync;
        private float defaultFov;
        private AudioClip gameplayTrack;
        private AudioSource menuVoice, musicVoice;
        private AudioClip clickTone, melody;
        private Key pauseKey, recenterKey, checkpointKey;

        private void InitializeOptions()
        {
            defaultFov = view.fieldOfView;
            defaultVSync ??= QualitySettings.vSyncCount;
            sourcePipeline = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            if (sourcePipeline)
            {
                runtimePipeline = Instantiate(sourcePipeline);
                QualitySettings.renderPipeline = runtimePipeline;
            }
            if (Options.width > 0 && !Application.isEditor)
                Display.SetResolution(Options.width, Options.height, (FullScreenMode)Options.displayMode);
            ApplyGraphics();
            ReadKeys();
            menuVoice = gameObject.AddComponent<AudioSource>();
            musicVoice = gameObject.AddComponent<AudioSource>();
            menuVoice.playOnAwake = musicVoice.playOnAwake = false;
            clickTone = CreateChime(new[] { 784f }, .08f);
            melody = CreateChime(new[] { 523f, 659f, 784f, 0f, 587f, 698f, 659f, 0f }, .72f);
            gameplayTrack = Resources.Load<AudioClip>("NookAudio/ForgetMeNot");
            musicVoice.clip = melody;
            musicVoice.volume = 0f;
            musicVoice.loop = true;
        }

        private static AudioClip CreateChime(float[] notes, float beat)
        {
            const int rate = 16000;
            int length = Mathf.RoundToInt(rate * beat);
            var samples = new float[length * notes.Length];
            for (int n = 0; n < notes.Length; n++)
                for (int i = 0; i < length; i++)
                {
                    float time = (float)i / rate;
                    float envelope = Mathf.Min(1, Mathf.Min(i / 60f, (length - i) / 100f)) * Mathf.Exp(-6 * time / beat);
                    samples[n * length + i] = .16f * envelope * Mathf.Sin(2 * Mathf.PI * notes[n] * time);
                }
            var clip = AudioClip.Create("Nook chime", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void ApplyGraphics()
        {
            if (Options.fps != -1) Application.targetFrameRate = Options.fps;
            if (Options.sync >= 0) QualitySettings.vSyncCount = Options.sync;
            if (runtimePipeline)
            {
                runtimePipeline.renderScale = Options.renderScale > 0 ? Options.renderScale : sourcePipeline.renderScale;
                runtimePipeline.msaaSampleCount = Options.aa > 0 ? Options.aa : sourcePipeline.msaaSampleCount;
                runtimePipeline.shadowDistance = Options.shadows >= 0 ? Options.shadows : sourcePipeline.shadowDistance;
            }
            if (!headsetActive) view.fieldOfView = Options.fov > 0 ? Options.fov : defaultFov;
            if (headsetActive) XRSettings.eyeTextureResolutionScale = Options.xrScale;
        }

        private void ReleaseOptions()
        {
            if (displayPending) RestoreDisplay();
            if (runtimePipeline)
            {
                if (QualitySettings.renderPipeline == runtimePipeline) QualitySettings.renderPipeline = sourcePipeline;
                Destroy(runtimePipeline);
            }
            if (musicVoice) Destroy(musicVoice);
            if (menuVoice) Destroy(menuVoice);
            if (clickTone) Destroy(clickTone);
            if (melody) Destroy(melody);
        }

        private void ReadKeys()
        {
            Enum.TryParse(Options.pauseKey, out pauseKey);
            Enum.TryParse(Options.recenterKey, out recenterKey);
            Enum.TryParse(Options.checkpointKey, out checkpointKey);
        }

        private void UpdateOptions()
        {
            if (displayPending && Time.unscaledTime >= displayDeadline) RevertDisplay();
            var track = titleBackground ? melody : gameplayTrack;
            if (musicVoice.clip != track)
            {
                musicVoice.Stop();
                musicVoice.clip = track;
                musicVoice.volume = 0f;
            }
            float volume = titleBackground ? Options.music : Options.gameplayMusic;
            if (!titleBackground && screen != Screen.Playing) volume *= .35f;
            musicVoice.volume = Mathf.MoveTowards(musicVoice.volume, volume, Time.unscaledDeltaTime * .4f);
            if (track && volume > 0 && !musicVoice.isPlaying) musicVoice.Play();
            else if (musicVoice.volume == 0 && musicVoice.isPlaying) musicVoice.Stop();
            var keyboard = Keyboard.current;
            if (waitingKey != null && captureStand)
            {
                int button = MozaWheelInput.GetAnyButtonDown();
                for (int i = 1; button == 0 && i <= 16; i++)
                    if (input.FlightPressedThisFrame(i)) button = -i;
                if (button != 0)
                {
                    if (waitingKey == "Пауза") Options.pauseButton = button;
                    if (waitingKey == "Центрировать VR") Options.recenterButton = button;
                    if (waitingKey == "К чекпоинту") Options.checkpointButton = button;
                    Options.Save();
                    CancelKey();
                    return;
                }
            }
            if (waitingKey == null && rebind == null && (headsetActive || CanReadMenuKeyboard))
            {
                if (Pressed(Options.pauseButton)) menuRequested = true;
                if (screen == Screen.Playing && Pressed(Options.checkpointButton)) RequestCheckpoint();
            }
            if (keyboard == null || !CanReadMenuKeyboard) return;
            if (waitingKey != null)
            {
                foreach (var key in keyboard.allKeys)
                {
                    if (!key.wasPressedThisFrame) continue;
                    if (captureStand && key.keyCode != Key.Escape) continue;
                    if (key.keyCode != Key.Escape)
                    {
                        if (waitingKey == "Пауза") Options.pauseKey = key.keyCode.ToString();
                        if (waitingKey == "Центрировать VR") Options.recenterKey = key.keyCode.ToString();
                        if (waitingKey == "К чекпоинту") Options.checkpointKey = key.keyCode.ToString();
                        Options.Save();
                        ReadKeys();
                    }
                    CancelKey();
                    break;
                }
                return;
            }
            if (rebind != null) return;
            if (pauseKey != Key.None && pauseKey != Key.Escape && keyboard[pauseKey].wasPressedThisFrame) menuRequested = true;
            if (checkpointKey != Key.None && keyboard[checkpointKey].wasPressedThisFrame && screen == Screen.Playing) RequestCheckpoint();
        }

        private bool ReadSeatRecenter() =>
            ((headsetActive || CanReadMenuKeyboard) && Pressed(Options.recenterButton)) ||
            (CanReadMenuKeyboard && recenterKey != Key.None && Keyboard.current?[recenterKey].wasPressedThisFrame == true);

        private bool Pressed(int button) => button > 0 ? MozaWheelInput.GetButtonDown(button) :
            button < 0 && input.FlightPressedThisFrame(-button);

        private void CancelKey()
        {
            waitingKey = null;
            menuRequested = false;
            Refresh();
        }

        private void RequestCheckpoint()
        {
            if (Options.confirmReturn) Confirm("Вернуться к последнему чекпоинту?", ReturnToCheckpoint);
            else ReturnToCheckpoint();
        }

        private void ApplyVolume() => AudioListener.volume = PlayerPrefs.GetFloat(Volume, .85f);

        private void OpenOptions(string name, bool fromPause = false)
        {
            if (name == "Обучение")
            {
                handbookFromJournal = sectionName == "Журнал";
                handbookPage = handbookFromJournal && workshop && workshop.HasBattery
                    ? EquipmentGuide.Tool.Suction : EquipmentGuide.Tool.Winch;
            }
            journalFromPause = fromPause;
            sectionName = name;
            SetScreen(Screen.Options);
        }

        private void Slider(string title, float value, float min, float max, float step, string format, Action<float> change)
        {
            layout.Range(title, value, min, max, step, format, v => { change(v); Options.Save(); });
        }

        private void Choice(string title, string value, Action next)
        {
            layout.Binding(title, value, () =>
            {
                next();
                Options.Save();
                Refresh();
                events.SetSelectedGameObject(GameObject.Find(title + " binding"));
            });
        }

        private void Switch(string title, bool value, Action<bool> change) =>
            Choice(title, value ? "Вкл" : "Выкл", () => change(!value));

        private static int Cycle(int value, params int[] choices) => choices[(Array.IndexOf(choices, value) + 1) % choices.Length];

        private void DrawOptions()
        {
            layout.Header(sectionName);
            switch (sectionName)
            {
                case "Экран и графика":
                    if (!xr && !Application.isEditor) layout.Button("Режим экрана и разрешение", () => OpenOptions("Монитор"));
                    layout.Button("Качество", () => OpenOptions("Качество"));
                    Slider("Масштаб рендера", runtimePipeline ? runtimePipeline.renderScale : 1, .6f, 1.4f, .05f, "P0", v => { Options.renderScale = v; ApplyGraphics(); });
                    Choice("Сглаживание", (runtimePipeline ? runtimePipeline.msaaSampleCount : 1) + "×", () =>
                    { Options.aa = Cycle(runtimePipeline ? runtimePipeline.msaaSampleCount : 1, 1, 2, 4, 8); ApplyGraphics(); });
                    Slider("Дальность теней, м", runtimePipeline ? runtimePipeline.shadowDistance : 50, 0, 60, 5, "F0", v => { Options.shadows = v; ApplyGraphics(); });
                    if (!xr)
                    {
                        Choice("Лимит кадров", Application.targetFrameRate <= 0 ? "Без лимита" : Application.targetFrameRate.ToString(), () =>
                        { Options.fps = Cycle(Application.targetFrameRate, 30, 60, 90, 120, -1); Application.targetFrameRate = Options.fps; });
                        Switch("Вертикальная синхронизация", QualitySettings.vSyncCount > 0, v => { Options.sync = v ? 1 : 0; ApplyGraphics(); });
                    }
                    break;
                case "Качество":
                    layout.Button("Низкое", () => GraphicsPreset(.8f, 1, 5));
                    layout.Button("Стандартное", () => GraphicsPreset(1, 2, 20));
                    layout.Button("Высокое", () => GraphicsPreset(1, 4, 50));
                    break;
                case "Монитор":
                    DrawDisplay();
                    break;
                case "Звук":
                    layout.Volume("Общая громкость", PlayerPrefs.GetFloat(Volume, .85f), v => { SetVolume(v); ApplyVolume(); });
                    Channel("Мотор", Options.motor, v => Options.motor = v);
                    Channel("Колёса", Options.tyres, v => Options.tyres = v);
                    Channel("Гарпун и лебёдка", Options.winch, v => Options.winch = v);
                    Channel("Присоска", Options.suction, v => Options.suction = v);
                    Channel("Комната и поезд", Options.ambience, v => Options.ambience = v);
                    Channel("Музыка в игре", Options.gameplayMusic, v => Options.gameplayMusic = v);
                    Channel("Мелодия главного меню", Options.music, v => Options.music = v);
                    Channel("Кнопки меню", Options.menuSound, v => Options.menuSound = v);
                    break;
                case "Камера и VR":
                    Slider("Угол обзора на ПК, °", Options.fov > 0 ? Options.fov : defaultFov, 45, 95, 1, "F0", v => { Options.fov = v; ApplyGraphics(); });
                    Slider("Высота посадки, см", Options.seatHeight * 100, -4, 4, .25f, "F2", v => { Options.seatHeight = v / 100; seatedView?.Recenter(); });
                    Slider("Наклон взгляда на ПК, °", Options.seatPitch, -15, 15, 1, "F0", v => Options.seatPitch = v);
                    Slider("Скорость камеры ПК, °/с", Options.cameraSpeed, 90, 900, 30, "F0", v => Options.cameraSpeed = v);
                    Slider("Сглаживание тряски ПК", Options.shakeFilter, 0, 1, .1f, "P0", v => Options.shakeFilter = v);
                    Slider("Дистанция меню VR", Options.menuDistance, .65f, 1.4f, .05f, "F2", SetMenuDistance);
                    Slider("Разрешение VR", Options.xrScale, .65f, 1.25f, .05f, "P0", v => { Options.xrScale = v; ApplyGraphics(); });
                    Slider("Виньетка VR при падении", Options.comfort, 0, .8f, .05f, "P0", v => Options.comfort = v);
                    if (xr) layout.Button("Центрировать посадку", () => seatedView?.Recenter());
                    break;
                case "Интерфейс":
                    Slider("Масштаб меню", Options.menuSize, .8f, 1.1f, .05f, "P0", v => { Options.menuSize = v; ConfigureCanvas(xr); });
                    Choice("Размер текста", Options.textSize.ToString("P0"), () => Options.textSize = Cycle(Mathf.RoundToInt(Options.textSize * 100), 90, 100, 110, 120) / 100f);
                    Slider("Размер прицела", Options.sightSize, .65f, 2, .05f, "P0", v => Options.sightSize = v);
                    Choice("Форма прицела", new[] { "Кольцо", "Крест", "Точка" }[Options.sightShape], () => Options.sightShape = (Options.sightShape + 1) % 3);
                    Switch("Контрастный прицел", Options.contrast, v => Options.contrast = v);
                    Switch("Цветовой сигнал зацепа", Options.signals, v => Options.signals = v);
                    Slider("Толщина шкалы присоски", Options.gaugeSize, 1, 2, .1f, "P0", v => Options.gaugeSize = v);
                    break;
                case "Игра":
                    Switch("Подсказки в журнале", Options.hints, v => Options.hints = v);
                    Switch("Подтверждать возврат", Options.confirmReturn, v => Options.confirmReturn = v);
                    layout.Button("Повторить обучение", () => OpenOptions("Обучение"));
                    if (workshop || puzzle) layout.Button("Журнал задания", () => OpenOptions("Журнал"));
                    break;
                case "Журнал":
                    if (workshop)
                    {
                        layout.ShowReadings(workshop.Objective);
                        if (workshop.HasHarpoon)
                            layout.Button("Схемы управления", () => OpenOptions("Обучение", journalFromPause));
                        break;
                    }
                    layout.ShowReadings(puzzle.Completed ? "Поезд прибыл на станцию." : puzzle.SignalSet ? "Поезд в пути." : puzzle.SwitchSet ? "Стрелка переведена. Включи сигнал." : "Вечерний поезд ждёт перевода стрелки.");
                    if (Options.hints && !puzzle.SignalSet) layout.ShowDevices(puzzle.SwitchSet ? "Прижмись присоской к сигнальному контакту и отпусти крюк." : "Подтяни рычаг стрелки лебёдкой.");
                    break;
                case "Обучение":
                    layout.Equipment(input, handbookPage);
                    if (!handbookFromJournal || workshop.HasBattery)
                    {
                        bool winchPage = handbookPage == EquipmentGuide.Tool.Winch;
                        layout.Button(winchPage ? "Присоска →" : "← Гарпун и лебёдка", () =>
                        {
                            handbookPage = winchPage ? EquipmentGuide.Tool.Suction : EquipmentGuide.Tool.Winch;
                            Refresh();
                        });
                    }
                    break;
                case VestSection:
                    layout.ShowDevices(vest.Status);
                    Switch("Тактильная отдача", Options.vestEnabled, value =>
                    {
                        Options.vestEnabled = value;
                        vest.Configure();
                    });
                    Slider("Сила вибрации", Options.vestIntensity, 0f, 1f, .05f, "P0", value =>
                    {
                        Options.vestIntensity = value;
                        vest.Configure();
                    });
                    Choice("Сценарий", $"{vestEffect + 1} · {VestPatterns.All[vestEffect].Name}",
                        () => vestEffect = (vestEffect + 1) % VestPatterns.All.Length);
                    layout.Button("Проверить эффект", () => vest.Preview(vestEffect));
                    break;
                case "Стенд":
                    layout.Button("Платформа 4DoF", () => OpenTuning(4));
                    layout.Button("Отдача руля", () => OpenTuning(10));
                    layout.Button("Проверка устройств", () => OpenTuning(12));
                    layout.Button(VestSection, () => OpenOptions(VestSection));
                    if (stand)
                    {
                        layout.Button("Тест платформы", () => Confirm("Запустить тест платформы?", () =>
                        {
                            SetScreen(Screen.PlatformTest);
                            stand.StartAxisTest();
                        }, "Проверка шести каналов займёт 36 секунд. Платформа будет двигаться даже при нулевой интенсивности."));
                        layout.Button("Центровка 4DOF", () => Confirm("Центрировать платформу?", () =>
                        {
                            SetScreen(Screen.PlatformCentering);
                            stand.StartCentering();
                        }, "Платформа получит команду перейти в нейтральное положение."));
                    }
                    break;
                case "Служебные кнопки":
                    Choice("Устройство", captureStand ? "Руль / РУД" : "Клавиатура", () => captureStand = !captureStand);
                    KeyBinding("Пауза", Options.pauseKey, Options.pauseButton);
                    KeyBinding("Центрировать VR", Options.recenterKey, Options.recenterButton);
                    KeyBinding("К чекпоинту", Options.checkpointKey, Options.checkpointButton);
                    break;
            }
            layout.Button("Назад", Back);
        }

        private void SetMenuDistance(float distance)
        {
            if (headsetMenuAnchor is Pose anchor)
            {
                anchor.position += anchor.rotation * Vector3.forward *
                    (view.transform.lossyScale.x * (distance - Options.menuDistance));
                headsetMenuAnchor = anchor;
            }
            Options.menuDistance = distance;
            ConfigureCanvas(xr);
        }

        private void Channel(string label, float value, Action<float> change) => Slider(label, value, 0, 1, .05f, "P0", change);
        private void KeyBinding(string label, string key, int button)
        {
            string value = captureStand ? (button == 0 ? "Назначить" : button > 0 ? $"MOZA {button}" : $"{input.FlightName} {-button}") : key;
            layout.Binding(label, value == "None" ? "Назначить" : value, () =>
        {
                waitingKey = label;
                layout.ShowPrompt(captureStand ? "Нажми кнопку на руле или РУД" : "Нажми клавишу · Esc для отмены");
                layout.CancelPrompt(CancelKey);
            });
        }

        private static void RestoreDefaultDisplay()
        {
            Application.targetFrameRate = -1;
            if (defaultVSync.HasValue) QualitySettings.vSyncCount = defaultVSync.Value;
            XRSettings.eyeTextureResolutionScale = 1f;
            // Match the default player window in Project Settings.
            if (!Application.isEditor) Display.SetResolution(1024, 768, FullScreenMode.FullScreenWindow);
        }

        private void GraphicsPreset(float scale, int samples, float shadows)
        {
            Options.renderScale = scale;
            Options.aa = samples;
            Options.shadows = shadows;
            Options.Save();
            ApplyGraphics();
            OpenOptions("Экран и графика");
        }

        private void DrawDisplay()
        {
            if (displayPending)
            {
                layout.Header("Оставить изменения?", "Через 12 секунд вернётся прежний режим.");
                layout.Button("Оставить", () =>
                {
                    displayPending = false;
                    Options.width = Display.width;
                    Options.height = Display.height;
                    Options.displayMode = (int)Display.fullScreenMode;
                    Options.Save();
                    Refresh();
                });
                return;
            }
            layout.Binding("Режим окна", Display.fullScreen ? "Полный экран" : "Окно", () =>
                TryDisplay(Display.width, Display.height, Display.fullScreen ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow));
            var sizes = Display.resolutions.Select(r => new Vector2Int(r.width, r.height)).Distinct().ToList();
            if (sizes.Count > 0) layout.Binding("Разрешение", $"{Display.width} × {Display.height}", () =>
            {
                var next = sizes[(sizes.IndexOf(new Vector2Int(Display.width, Display.height)) + 1) % sizes.Count];
                TryDisplay(next.x, next.y, Display.fullScreenMode);
            });
        }

        private void TryDisplay(int width, int height, FullScreenMode mode)
        {
            oldWidth = Display.width;
            oldHeight = Display.height;
            oldMode = Display.fullScreenMode;
            displayDeadline = Time.unscaledTime + 12;
            displayPending = true;
            Display.SetResolution(width, height, mode);
            Refresh();
        }

        private void RestoreDisplay()
        {
            displayPending = false;
            Display.SetResolution(oldWidth, oldHeight, oldMode);
        }

        private void RevertDisplay() { RestoreDisplay(); Refresh(); }
    }
}
