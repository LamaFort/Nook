// SPEC: §10–11. Связывает состояние машины с симуляторами и адаптерами стенда.
using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Nook
{
    [RequireComponent(typeof(CarController), typeof(InputMapper), typeof(Rigidbody))]
    [DefaultExecutionOrder(20)]
    public sealed class StandFeedback : MonoBehaviour
    {
        private const float CenteringDuration = 2f;
        private static bool platformEmergencyStopped;
        private enum PlatformOperation { None, AxisTest, Centering }
        private CarController car;
        private InputMapper input;
        private Rigidbody body;
        private WinchController winch;
        private SuctionController suction;
        private PlatformController platform;
        private ForceFeedbackController feedback;
        private PluginPlatformAdapter plugin;
        private MozaPackageAdapter wheel;
        private SimulatorPlatform simMotion;
        private SimulatorFFB simWheel;
        private Vector3 previousVelocity;
        private int previousContacts;
        private WinchState previousWinch;
        private bool previousSuction, previousAdhered;
        private float pulse;
        private GameplayMotionCues motionCues;
        private int lastLandingSequence;
        private float armedTime, nextLog;
        private bool motionEnabled, motionArmed, wheelArmed, motionStarted, motionFault, wheelFault, logTelemetry;
        private bool applicationPaused;
        private PlatformOperation operation;
        private float axisTestStarted, axisTestStreamingAt, nextAxisLog;
        private long axisTestFirstPacket, initialOverwrites;
        private readonly double[] axisReadback = new double[_4DOF.MotionTelemetryData.ChannelCount];
        internal string PlatformOperationStatus { get; private set; } = "Шесть каналов X-DOF · 36 секунд";
        internal bool GameplayActive { get; private set; }
        private bool Armed => motionArmed || wheelArmed;

        public MotionCommand SimulatedMotion => simMotion.Latest;
        public float SimulatedForce => simWheel.Latest;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetEmergencyStop() => platformEmergencyStopped = false;

        private void Awake()
        {
            car = GetComponent<CarController>();
            input = GetComponent<InputMapper>();
            body = GetComponent<Rigidbody>();
            lastLandingSequence = car.LandingSequence;
            winch = GetComponent<WinchController>();
            suction = GetComponent<SuctionController>();
            if (suction) suction.Rejected += OnRejected;
            string[] args = Environment.GetCommandLineArgs();
            logTelemetry = Array.Exists(args, arg => arg == "-nook-telemetry");
            simMotion = new SimulatorPlatform();
            simWheel = new SimulatorFFB();
            platform = new PlatformController(simMotion, input.Settings);
            feedback = new ForceFeedbackController(simWheel, input.Settings);
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            motionEnabled = true;
#elif UNITY_EDITOR_WIN
            motionEnabled = Array.Exists(args, arg => arg == "-nook-motion");
#endif
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            if (Array.Exists(args, arg => arg == "-nook-ffb")) wheel = new MozaPackageAdapter();
#endif
        }

        private void Update()
        {
            if (Keyboard.current?.f9Key.wasPressedThisFrame == true) EmergencyStopPlatform();
            if (operation != PlatformOperation.None)
            {
                UpdatePlatformOperation();
                return;
            }

            if (!GameplayActive || input.Suspended || !Application.isFocused || applicationPaused) return;
            if (motionEnabled && !platformEmergencyStopped && !motionFault && !motionArmed)
            {
                plugin ??= new PluginPlatformAdapter();
                platform.Stop();
                motionArmed = true;
                armedTime = Time.unscaledTime;
                plugin.Calibrate();
            }
            if (wheel != null && StandInputAvailable && !wheelArmed && !wheelFault)
                wheelArmed = true;
        }

        internal void SetGameplayActive(bool active)
        {
            if (GameplayActive == active) return;
            GameplayActive = active;
            if (active) motionFault = wheelFault = false;
            else StopHardware();
        }

        internal void EmergencyStopPlatform()
        {
            if (platformEmergencyStopped) return;
            platformEmergencyStopped = true;
            const string status = "Платформа отключена по F9 до перезапуска игры";
            StopPlatformOperation(status);
            StopMotion();
            PlatformOperationStatus = status;
            Debug.LogWarning($"Nook X-DOF: {status}.");
        }

        internal void StartAxisTest() => StartPlatformOperation(PlatformOperation.AxisTest);

        internal void StartCentering() => StartPlatformOperation(PlatformOperation.Centering);

        private void StartPlatformOperation(PlatformOperation requestedOperation)
        {
            if (platformEmergencyStopped)
            {
                PlatformOperationStatus = "Платформа отключена по F9 до перезапуска игры";
                return;
            }
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            if (!CanOperateFromMenu)
            {
                PlatformOperationStatus = "Открой настройки в активном окне игры или в VR";
                return;
            }
            StopHardware();
            plugin ??= new PluginPlatformAdapter();
            operation = requestedOperation;
            axisTestStarted = Time.unscaledTime;
            axisTestStreamingAt = -1f;
            nextAxisLog = 0f;
            plugin.Calibrate();
            PlatformOperationStatus = "Открываю канал X-DOF…";
#else
            PlatformOperationStatus = "Управление платформой доступно в Windows";
#endif
        }

        internal void StopPlatformOperation(string status = "Управление платформой остановлено")
        {
            if (operation == PlatformOperation.None) return;
            long packets = axisTestStreamingAt >= 0f ? plugin.PacketsWritten - axisTestFirstPacket : 0;
            operation = PlatformOperation.None;
            plugin.Stop();
            PlatformOperationStatus = status;
            Debug.Log($"Nook X-DOF: {status}. Пакетов отправлено: {packets}.");
        }

        private bool CanOperateFromMenu => (Application.isFocused || input.HeadsetActive) &&
            !applicationPaused && input.Suspended && !GameplayActive;

        private void UpdatePlatformOperation()
        {
            if (!CanOperateFromMenu)
            {
                StopPlatformOperation("Операция остановлена: окно потеряло фокус или меню закрылось");
                return;
            }

            float now = Time.unscaledTime;
            if (!plugin.Ready)
            {
                if (plugin.Error != null || axisTestStreamingAt >= 0f || now - axisTestStarted > 2f)
                    StopPlatformOperation(PlatformError());
                else
                    plugin.Calibrate();
                return;
            }

            if (axisTestStreamingAt < 0f)
            {
                axisTestStreamingAt = now;
                axisTestFirstPacket = plugin.PacketsWritten;
                initialOverwrites = plugin.OverwrittenPackets;
                Debug.Log($"Nook X-DOF: {operation} · {_4DOF.MotionTelemetrySender.MapName} · Windows {Application.platform}.");
            }

            if (MappingOverwritten)
            {
                StopPlatformOperation("Управление остановлено: другой процесс перезаписывает общую память X-DOF");
                return;
            }

            float elapsed = now - axisTestStreamingAt;
            bool centering = operation == PlatformOperation.Centering;
            if (elapsed >= (centering ? CenteringDuration : PlatformController.AxisTestDuration))
            {
                StopPlatformOperation(centering ? "Нейтральные команды отправлены" : "Тест платформы завершён · выход в нейтрали");
                return;
            }

            if (!plugin.Send(centering ? default : PlatformController.AxisTestCommand(elapsed, input.Settings.motion)))
            {
                StopPlatformOperation(PlatformError());
                return;
            }

            if (now < nextAxisLog) return;
            nextAxisLog = now + .5f;
            int channel = (int)(elapsed / PlatformController.AxisTestStep);
            try
            {
                PluginPlatformAdapter.ReadExisting(axisReadback);
                string phase = centering ? "Центровка · команда нейтрали" : $"Тест {channel + 1}/6 · {PlatformController.AxisTestNames[channel]}";
                PlatformOperationStatus = $"{phase} · F9 для остановки\n" +
                    $"Прочитано из памяти · пакетов {plugin.PacketsWritten - axisTestFirstPacket}\n" +
                    $"Pitch {axisReadback[0]:F2}° · Roll {axisReadback[1]:F2}° · Yaw {axisReadback[2]:F2}°/с\n" +
                    $"Surge {axisReadback[3]:F2} · Sway {axisReadback[4]:F2} · Heave {axisReadback[5]:F2} м/с²";
                Debug.Log($"Nook X-DOF: {PlatformOperationStatus.Replace('\n', ' ')}");
            }
            catch (Exception exception)
            {
                StopPlatformOperation($"Чтение общей памяти не удалось: {exception.Message}");
            }
        }

        private bool MappingOverwritten => plugin.OverwrittenPackets - initialOverwrites > 10;

        private string PlatformError() => plugin.Error is UnauthorizedAccessException or System.IO.IOException
            ? $"Ошибка общей памяти: {plugin.Error.Message}. Проверь права запуска Nook и X-DOF."
            : $"Канал X-DOF недоступен. {plugin.Error?.Message}";

        private bool StandInputAvailable => input.Source == InputSource.Stand && input.StandConnected;

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            Vector3 velocity = body.linearVelocity;
            Vector3 worldAcceleration = (velocity - previousVelocity) / dt;
            previousVelocity = velocity;
            int contacts = car.GroundedWheels;
            var state = winch ? winch.State : WinchState.Idle;
            bool suctionOn = suction && suction.IsOn;
            bool adhered = suction && suction.Adhered;
            if ((contacts >= 2) != (previousContacts >= 2) || (suctionOn && !previousSuction) ||
                (!adhered && previousAdhered) || (state != previousWinch && state == WinchState.AttachedHolding &&
                previousWinch == WinchState.Idle)) pulse = 1f;
            previousContacts = contacts;
            previousWinch = state;
            previousSuction = suctionOn;
            previousAdhered = adhered;
            bool landed = car.LandingSequence != lastLandingSequence;
            lastLandingSequence = car.LandingSequence;
            if (motionCues.ShouldMute(car.IsFalling || car.IsSettlingAfterFall, car.IsRespawning, landed, dt, out float landingHeave))
            {
                pulse = 0f;
                platform.Stop();
                feedback.Stop();
                if (Armed) SendHardware(muteWheel: true);
                return;
            }

            pulse = Mathf.MoveTowards(pulse, 0f, dt * 5f);

            var localAcceleration = transform.InverseTransformDirection(worldAcceleration);
            var forward = transform.forward;
            var right = transform.right;
            var angles = new Vector3(-Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg * .08f - localAcceleration.z * 1.1f,
                Mathf.Asin(Mathf.Clamp(right.y, -1f, 1f)) * Mathf.Rad2Deg * .08f - localAcceleration.x * .9f,
                transform.InverseTransformDirection(body.angularVelocity).y * Mathf.Rad2Deg * .18f);
            var surface = car.CurrentSurface;
            float traction = winch && winch.IsTaut && state == WinchState.Retracting ? 1f : 0f;
            bool supported = contacts >= 2 || adhered;
            angles = GameplayMotionCues.OrientForWall(angles, transform.up.y, supported);
            float motionGain = GameplayMotionCues.MovementGain(transform.up.y, supported || traction > 0f);
            float vibrationWave = Mathf.Sin(Time.fixedTime * (surface ? surface.VibrationFrequency : 1f) * 2f * Mathf.PI);
            float road = (surface ? surface.VibrationAmplitude : 0f) * Mathf.Clamp01(velocity.magnitude) *
                input.Settings.motion.roadVibration;
            float events = vibrationWave * pulse * GameplayMotionCues.EventAmplitude + landingHeave;
            localAcceleration *= motionGain;
            localAcceleration.y += vibrationWave * road * motionGain + events * input.Settings.motion.eventVibration;
            platform.Step(new MotionCommand(angles * motionGain, localAcceleration), dt);
            feedback.Step(input.Current.Steer, velocity.magnitude, surface, traction, pulse, dt);
            if (Armed) SendHardware();

            if (logTelemetry && Time.unscaledTime >= nextLog)
            {
                nextLog = Time.unscaledTime + .5f;
                Debug.Log($"Nook motion {SimulatedMotion.AnglesAndYawRate:F2} / {SimulatedMotion.Acceleration:F2}, FFB {SimulatedForce:F3}, stand ready {input.StandConnected}");
            }
        }

        private void SendHardware(bool muteWheel = false)
        {
            if (!GameplayActive || input.Suspended || !Application.isFocused || applicationPaused)
            {
                StopHardware();
                return;
            }

            if (motionArmed)
            {
                if (motionStarted && MappingOverwritten)
                {
                    Debug.LogWarning("Nook X-DOF: другой процесс перезаписывает общую память. Вывод платформы остановлен.");
                    motionFault = true;
                    StopMotion();
                }
                else if (plugin.Send(SimulatedMotion))
                {
                    if (!motionStarted)
                    {
                        initialOverwrites = plugin.OverwrittenPackets;
                        Debug.Log("Nook: запись в общую память X-DOF началась.");
                    }
                    motionStarted = true;
                }
                else if (plugin.Error != null || motionStarted || Time.unscaledTime - armedTime > 2f)
                {
                    Debug.LogWarning($"Nook X-DOF: {PlatformError()}");
                    motionFault = true;
                    StopMotion();
                }
                else plugin.Calibrate();
            }

            if (!wheelArmed) return;
            if (muteWheel)
            {
                wheel.Stop();
                return;
            }
            if (!StandInputAvailable || !wheel.Send(SimulatedForce))
            {
                Debug.LogWarning("Nook: отдача MOZA отключена. Проверь подключение руля и профиль стенда.");
                wheelFault = true;
                wheelArmed = false;
                wheel.Stop();
            }
        }

        private void OnRejected() => pulse = 1f;
        private void OnApplicationFocus(bool focused) { if (!focused) StopHardware(); }
        private void OnApplicationPause(bool paused)
        {
            applicationPaused = paused;
            if (paused) StopHardware();
        }
        private void OnDisable()
        {
            GameplayActive = false;
            StopHardware();
        }

        private void OnDestroy() { if (suction) suction.Rejected -= OnRejected; }

        private void StopMotion()
        {
            if (!motionArmed) return;
            motionArmed = motionStarted = false;
            plugin.Stop();
            platform.Stop();
        }

        private void StopHardware()
        {
            motionCues.CancelLanding();
            StopPlatformOperation();
            StopMotion();
            if (!wheelArmed) return;
            wheelArmed = false;
            wheel.Stop();
            feedback.Stop();
        }
    }
}
