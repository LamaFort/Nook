// Ответственность: проверка езды, выбора источника ввода и различий поверхностей в Play Mode.
// SPEC: §3.1, §4, §5, §15 M1
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Nook.Tests
{
    /// <summary>Проверки реальной сцены через виртуальную клавиатуру Input System.</summary>
    public sealed class DrivingTests
    {
        private Keyboard keyboard;
        private CarController car;
        private InputMapper input;
        private Rigidbody body;
        private InputSettings.BackgroundBehavior previousBackgroundBehavior;
        private InputSettings.EditorInputBehaviorInPlayMode previousEditorInputBehavior;

        /// <summary>Загружает сцену и создаёт изолированное устройство ввода.</summary>
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            previousBackgroundBehavior = InputSystem.settings.backgroundBehavior;
            previousEditorInputBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            keyboard = InputSystem.AddDevice<Keyboard>();
            yield return SceneManager.LoadSceneAsync("NookDriving");
            car = Object.FindFirstObjectByType<CarController>();
            input = car.GetComponent<InputMapper>(); body = car.GetComponent<Rigidbody>();
            yield return WaitTicks(30);
        }

        private static IEnumerator LoadRoomForDriving()
        {
            yield return SceneManager.LoadSceneAsync("NookRoom");
            Object.FindFirstObjectByType<GameMenu>().SetScreen(GameMenu.Screen.Playing);
        }

        /// <summary>Удаляет виртуальную клавиатуру после каждой проверки.</summary>
        [TearDown]
        public void TearDown()
        {
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            InputSystem.settings.backgroundBehavior = previousBackgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = previousEditorInputBehavior;
        }

        /// <summary>Без газа машина остаётся на четырёх колёсах без самопроизвольного движения.</summary>
        [UnityTest]
        public IEnumerator NoAutoThrottleAndSuspensionIsStable()
        {
            var start = body.position;
            yield return WaitTicks(100);
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
            Assert.That(body.position.y, Is.InRange(0.09f, 0.14f));
            Assert.That(Vector3.Distance(body.position, start), Is.LessThan(0.01f));
            Assert.That(input.Current.Throttle, Is.Zero);
            var origin = car.GetComponentInChildren<Unity.XR.CoreUtils.XROrigin>();
            Assert.That(origin.CameraInOriginSpaceHeight, Is.InRange(0.09f, 0.11f), "Без шлема камера должна находиться в кабине игрушки.");
        }

        /// <summary>Газ разгоняет, тормоз останавливает и затем включает задний ход.</summary>
        [UnityTest]
        public IEnumerator ThrottleDrivesAndBrakeEventuallyReverses()
        {
            var start = body.position;
            Press(Key.W); yield return null;
            Assert.That(keyboard.wKey.isPressed, Is.True, "Виртуальное устройство должно получить W.");
            Assert.That(input.Current.Throttle, Is.GreaterThan(0.9f), "InputMapper должен прочитать действие Throttle.");
            yield return WaitTicks(100);
            Assert.That(body.position.z - start.z, Is.GreaterThan(0.5f));
            Assert.That(body.linearVelocity.z, Is.InRange(0.3f, 1.15f));
            Press(Key.S); yield return WaitTicks(120);
            Assert.That(input.Current.Throttle, Is.Zero);
            Assert.That(body.linearVelocity.z, Is.LessThan(-0.1f));
        }

        /// <summary>Руль меняет направление только при движении, источники не складываются.</summary>
        [UnityTest]
        public IEnumerator SteeringWorksAndStandIgnoresDebugKeys()
        {
            Press(Key.W, Key.D); yield return WaitTicks(75);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(0f, body.rotation.eulerAngles.y)), Is.GreaterThan(10f));
            input.SelectSource(InputSource.Stand); yield return WaitTicks(10);
            Assert.That(input.Current.Throttle, Is.Zero);
            Assert.That(input.Current.Steer, Is.Zero);
            Assert.That(car.SteeringAngle, Is.Zero);
            input.SelectSource(InputSource.Debug); yield return WaitTicks(5);
            Assert.That(input.Current.Throttle, Is.GreaterThan(0.9f));
        }

        [UnityTest]
        public IEnumerator KeyboardSteeringReturnsProgressivelyAndCountersFasterUntilCentred()
        {
            Press(Key.W, Key.D);
            yield return WaitTicks(40);
            float fullLock = car.SteeringAngle;
            Assert.That(fullLock, Is.GreaterThan(20f));

            Press(Key.W);
            yield return WaitTicks(5);
            float initialReturn = fullLock - car.SteeringAngle;
            Assert.That(initialReturn, Is.Positive);
            for (int tick = 0; tick < 120 && car.SteeringAngle > 8f; tick++)
                yield return new WaitForFixedUpdate();
            float nearCentre = car.SteeringAngle;
            Assert.That(nearCentre, Is.InRange(1f, 8f));
            yield return WaitTicks(5);
            Assert.That(nearCentre - car.SteeringAngle, Is.LessThan(initialReturn));

            Press();
            car.ReturnToCheckpoint();
            yield return WaitTicks(50);
            Press(Key.D);
            yield return WaitTicks(40);
            fullLock = car.SteeringAngle;
            Assert.That(fullLock, Is.GreaterThan(20f));
            Press(Key.A);
            yield return WaitTicks(5);
            Assert.That(fullLock - car.SteeringAngle, Is.GreaterThan(initialReturn));
            for (int tick = 0; tick < 30 && car.SteeringAngle >= 0f; tick++)
                yield return new WaitForFixedUpdate();
            float opposite = car.SteeringAngle;
            Assert.That(opposite, Is.Negative);
            yield return WaitTicks(5);
            Assert.That(opposite - car.SteeringAngle, Is.EqualTo(5.1f).Within(.15f));
        }

        /// <summary>Три профиля дают различимую скорость; пористый профиль запрещает присоску.</summary>
        [UnityTest]
        public IEnumerator SurfaceProfilesChangeDrivingSpeed()
        {
            var speeds = new float[3];
            var centers = new[] { -2.5f, 1.5f, 5.5f };
            for (var i = 0; i < centers.Length; i++)
            {
                Press(); yield return WaitTicks(1);
                body.position = new Vector3(0f, 0.12f, centers[i] - 1.3f);
                body.rotation = Quaternion.identity; body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
                yield return WaitTicks(25);
                Press(Key.W); yield return WaitTicks(100);
                Assert.That(car.CurrentSurface, Is.Not.Null);
                Assert.That((int)car.CurrentSurface.Kind, Is.EqualTo(i));
                speeds[i] = body.linearVelocity.z;
                if (i == 2) Assert.That(car.CurrentSurface.SuctionAllowed, Is.False);
            }
            Assert.That(speeds[0], Is.GreaterThan(speeds[1] * 1.1f));
            Assert.That(speeds[1], Is.GreaterThan(speeds[2] * 1.1f));
            Debug.Log($"Nook M1 speeds: Smooth={speeds[0]:F3}, Rough={speeds[1]:F3}, Porous={speeds[2]:F3} m/s");
        }

        /// <summary>Отпускание газа быстро останавливает машину без самопроизвольного заднего хода.</summary>
        [UnityTest]
        public IEnumerator ReleasingThrottleAutomaticallyStopsCar() => VerifyReleaseStop(Key.W, 1f);

        /// <summary>Отпускание тормоза/заднего хода также автоматически останавливает машину.</summary>
        [UnityTest]
        public IEnumerator ReleasingReverseAutomaticallyStopsCar() => VerifyReleaseStop(Key.S, -1f);

        private IEnumerator VerifyReleaseStop(Key key, float direction)
        {
            // Разгон в обе стороны проверяется вдали от задней стены стартовой зоны.
            body.position = new Vector3(0f, .12f, -2.5f);
            body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
            yield return WaitTicks(25);
            Press(key); yield return WaitTicks(100);
            Assert.That(body.linearVelocity.z * direction, Is.GreaterThan(.2f));
            var releasedAt = body.position;
            Press();
            for (var i = 0; i < 30; i++)
            {
                yield return new WaitForFixedUpdate();
                Assert.That(body.linearVelocity.z * direction, Is.GreaterThanOrEqualTo(-.005f), "Автоторможение не должно включать обратную тягу.");
            }
            Assert.That(Mathf.Abs(body.linearVelocity.z), Is.LessThan(.01f), "Остановка должна завершиться за 0.6 с.");
            var distance = Vector3.Distance(releasedAt, body.position);
            if (direction > 0f) Assert.That(distance, Is.EqualTo(.20f).Within(.02f));
            else Assert.That(distance, Is.LessThan(.08f));
            yield return WaitTicks(40);
            Assert.That(Vector3.Distance(releasedAt, body.position), Is.EqualTo(distance).Within(.005f), "После остановки машина должна оставаться на месте.");
            Debug.Log($"NOOK_RELEASE_STOP_OK key={key} distance={distance:F4}m speed={body.linearVelocity.z:F5}m/s");
        }

#if UNITY_EDITOR
        /// <summary>Разрешённая в отладке G переводит машину на подходящую опору.</summary>
        [UnityTest]
        public IEnumerator DebugTransitionDrivesOnWallAndCeiling()
        {
            Press(Key.G); yield return WaitTicks(32);
            Assert.That(Vector3.Dot(body.rotation * Vector3.up, Vector3.up), Is.GreaterThan(.99f));
            Press(); yield return null;
            body.position = new Vector3(0f,.12f,7.1f);
            body.linearVelocity = Vector3.zero;
            yield return WaitTicks(25);
            Assert.That(car.GroundedWheels, Is.EqualTo(4));

            Press(Key.G); yield return WaitTicks(32);
            Assert.That(Vector3.Dot(body.rotation * Vector3.up, Vector3.up), Is.GreaterThan(.99f));
            Press(); yield return null;
            car.AllowEditorSurfaceTransition = true;
            Press(Key.G); yield return WaitTicks(12);
            var midUp=body.rotation*Vector3.up;
            Assert.That(midUp.y, Is.InRange(.2f,.98f), "Переход должен быть плавным.");
            Assert.That(midUp.z, Is.LessThan(-.2f));
            Press(); yield return WaitTicks(25);
            Assert.That(Vector3.Dot(body.rotation * Vector3.up,Vector3.back),Is.GreaterThan(.99f));
            Assert.That(car.GroundedWheels,Is.EqualTo(4));
            float wallStart=body.position.y;
            for(int i=0;i<220 && body.position.y<2.50f;i++)
            {
                Press(Key.W);
                yield return new WaitForFixedUpdate();
            }
            Press(); yield return WaitTicks(25);
            Assert.That(body.position.y-wallStart,Is.GreaterThan(1.9f));
            Assert.That(body.position.y,Is.InRange(2.45f,2.74f));

            Press(Key.G); yield return WaitTicks(36);
            Press(); yield return null;
            Assert.That(Vector3.Dot(body.rotation * Vector3.up,Vector3.down),Is.GreaterThan(.99f));
            Assert.That(car.GroundedWheels,Is.EqualTo(4));
            var ceilingStart=body.position;
            var ceilingHeading=body.rotation*Vector3.forward;
            for(int i=0;i<50;i++)
            {
                Press(Key.W,Key.D);
                yield return new WaitForFixedUpdate();
            }
            Assert.That(Vector3.Distance(body.position,ceilingStart),Is.GreaterThan(.15f));
            Assert.That(Vector3.Angle(ceilingHeading,body.rotation*Vector3.forward),Is.GreaterThan(12f));
            Assert.That(car.GroundedWheels,Is.EqualTo(4));

            input.SelectSource(InputSource.Stand);
            Press(Key.G);yield return WaitTicks(65);
            Assert.That(Vector3.Dot(body.rotation * Vector3.up,Vector3.up),Is.GreaterThan(.99f));
            Assert.That(body.position.y,Is.LessThan(.3f),"При отключении Debug машина должна упасть с потолка.");
        }
#endif

        [UnityTest]
        public IEnumerator WinchClimbsWallAndHoldsUntilManualRelease()
        {
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                var winch = car.GetComponent<WinchController>();
                body.position = new Vector3(0f, .12f, 6.25f);
                body.rotation = Quaternion.identity;
                yield return WaitTicks(12);
                InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(0f, 52f / .17f) });
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                yield return WaitTicks(4);
                Assert.That(winch.Attached, Is.True);
                Assert.That(winch.Anchor.name, Is.EqualTo("Wall Winch Anchor"));
                for (int tick = 0; tick < 320; tick++)
                {
                    Press(Key.X);
                    yield return new WaitForFixedUpdate();
                }
                Press();
                yield return WaitTicks(30);
                Assert.That(winch.CableLength, Is.EqualTo(.25f).Within(.005f), $"Position: {body.position}, up: {body.rotation * Vector3.up}");
                Assert.That(winch.Attached, Is.True);
                Assert.That(GameObject.Find("Winch Reticle").GetComponent<Renderer>().enabled, Is.True);
                Assert.That(body.position.y, Is.GreaterThan(1.15f), body.position.ToString());
                Assert.That(Vector3.Dot(body.rotation * Vector3.up, Vector3.back), Is.GreaterThan(.98f));
                Assert.That(car.GroundedWheels, Is.EqualTo(4));
                var camera = car.GetComponentInChildren<Camera>().transform;
                var beforeLook = camera.localRotation;
                InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(120f, 0f) }.WithButton(MouseButton.Left));
                yield return WaitTicks(15);
                Assert.That(Quaternion.Angle(beforeLook, camera.localRotation), Is.GreaterThan(15f));
                Assert.That(winch.Attached, Is.True);
                var attachedView = camera.localRotation;
                var heldHeight = body.position.y;
                for (int tick = 0; tick < 35; tick++)
                {
                    Press(Key.Z);
                    yield return new WaitForFixedUpdate();
                }
                Press();
                yield return WaitTicks(20);
                Assert.That(winch.Attached, Is.True);
                Assert.That(body.position.y, Is.LessThan(heldHeight - .12f));
                Assert.That(car.GroundedWheels, Is.EqualTo(4));
                InputSystem.QueueStateEvent(mouse, new MouseState());
                yield return WaitTicks(3);
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                yield return WaitTicks(3);
                Assert.That(Quaternion.Angle(attachedView, camera.localRotation), Is.LessThan(1f));
                var departure = body.position;
                yield return WaitTicks(65);
                Assert.That(winch.State, Is.EqualTo(WinchState.Idle));
                Assert.That(car.IsRespawning, Is.False);
                Assert.That(car.GroundedWheels, Is.EqualTo(4));
                Assert.That(Vector3.ProjectOnPlane(body.position - departure, Vector3.up).magnitude, Is.LessThan(.40f));
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
            }
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator WinchTransfersFromWallToCeiling()
        {
            car.AllowEditorSurfaceTransition = true;
            body.position = new Vector3(0f, .12f, 7.1f);
            yield return WaitTicks(25);
            Press(Key.G);
            yield return WaitTicks(36);
            for (int tick = 0; tick < 220 && body.position.y < 1.65f; tick++)
            {
                Press(Key.W);
                yield return new WaitForFixedUpdate();
            }
            Press();
            yield return WaitTicks(25);
            Assert.That(Vector3.Dot(body.rotation * Vector3.up, Vector3.back), Is.GreaterThan(.98f));
            yield return HookAndReel("Ceiling Winch Anchor", 325);
            Assert.That(Vector3.Dot(body.rotation * Vector3.up, Vector3.down), Is.GreaterThan(.98f));
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
            Assert.That(car.GetComponent<WinchController>().CableLength, Is.EqualTo(.25f).Within(.005f));
        }
#endif

        [UnityTest]
        public IEnumerator WinchPullsCrateAlongItsGuide()
        {
            body.position = new Vector3(1.7f, .12f, -2.95f);
            yield return WaitTicks(20);
            var crate = GameObject.Find("Winch Practice Crate").transform;
            var initial = crate.position;
            yield return HookAndReel("Crate Handle", 105);
            Assert.That(Vector3.Distance(crate.position, initial + Vector3.back * .6f), Is.LessThan(.005f));
        }

        [UnityTest]
        public IEnumerator WinchPullsCarUpIncline()
        {
            body.position = new Vector3(-1.65f, .12f, 1.05f);
            yield return WaitTicks(20);
            yield return HookAndReel("Incline Winch Anchor", 260);
            Assert.That(body.position.y, Is.GreaterThan(.24f), body.position.ToString());
        }

        [UnityTest]
        public IEnumerator WinchClimbsRoomWallWithImportedCar()
        {
            yield return LoadRoomForDriving();
            Object.FindFirstObjectByType<WorkshopRoute>().GrantHarpoon();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            body.position = new Vector3(-2.35f, .12f, -3.1f);
            body.rotation = Quaternion.Euler(0f, -90f, 0f);
            yield return WaitTicks(25);
            yield return HookAndReel("Left Wall", 250, new Vector3(-3.06f, 1.56f, -3.1f));
            Assert.That(Vector3.Dot(body.rotation * Vector3.up, Vector3.right), Is.GreaterThan(.98f), body.position.ToString());
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator SuctionUsesChargeOnTheFloorAndRechargesWhenSwitchedOff()
        {
            var suction = car.GetComponent<SuctionController>();
            Press(Key.C, Key.W);
            yield return WaitTicks(45);
            Assert.That(body.linearVelocity.z, Is.GreaterThan(.2f));
            Assert.That(suction.IsOn, Is.True);
            Assert.That(suction.Reserve, Is.LessThan(.98f));
            Assert.That(suction.Adhered, Is.False);

            Press();
            yield return WaitTicks(2);
            Press(Key.C);
            yield return WaitTicks(10);
            Assert.That(suction.IsOn, Is.False);
            Assert.That(suction.Reserve, Is.GreaterThan(.98f));
        }

        [UnityTest]
        public IEnumerator PoweredSuctionDrivesFromRoomFloorToWallAndCeiling()
        {
            yield return LoadRoomForDriving();
            Object.FindFirstObjectByType<WorkshopRoute>().GrantBattery();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            var suction = car.GetComponent<SuctionController>();
            body.position = new Vector3(-2.45f, .12f, -3.1f);
            body.rotation = Quaternion.LookRotation(Vector3.left);
            yield return WaitTicks(25);

            Press(Key.W);
            yield return WaitTicks(100);
            Assert.That(Vector3.Dot(body.rotation * Vector3.up, Vector3.up), Is.GreaterThan(.98f));
            Assert.That(body.position.x, Is.LessThan(-2.80f));

            Press(Key.C, Key.W);
            for (int tick = 0; tick < 180 && Vector3.Dot(body.rotation * Vector3.up, Vector3.right) < .97f; tick++)
                yield return new WaitForFixedUpdate();
            Assert.That(Vector3.Dot(body.rotation * Vector3.up, Vector3.right), Is.GreaterThan(.97f),
                $"Wall: {body.position:F3}, {body.rotation.eulerAngles:F1}");

            Press(Key.W);
            for (int tick = 0; tick < 390 && Vector3.Dot(body.rotation * Vector3.up, Vector3.down) < .97f; tick++)
                yield return new WaitForFixedUpdate();
            Assert.That(Vector3.Dot(body.rotation * Vector3.up, Vector3.down), Is.GreaterThan(.97f),
                $"Ceiling: {body.position:F3}, {body.rotation.eulerAngles:F1}");
            yield return WaitTicks(40);
            Assert.That(suction.Adhered, Is.True);
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
            Assert.That(car.GetComponent<WinchController>().Attached, Is.False);

            Press(Key.C);
            yield return WaitTicks(3);
            Assert.That(suction.IsOn, Is.False);
            Assert.That(car.IsFalling, Is.True);
            Assert.That(Vector3.Angle(Vector3.up, body.rotation * Vector3.up), Is.GreaterThan(155f));
            Press();
            yield return WaitTicks(10);
            Assert.That(Vector3.Angle(Vector3.up, body.rotation * Vector3.up), Is.InRange(25f, 155f));
        }

        [UnityTest]
        public IEnumerator PoweredSuctionCannotDriveOntoAPorousWall()
        {
            yield return LoadRoomForDriving();
            Object.FindFirstObjectByType<WorkshopRoute>().GrantBattery();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            var rug = GameObject.Find("Soft Play Rug").GetComponent<SurfaceSystem>();
            GameObject.Find("Left Wall").GetComponent<SurfaceSystem>().Configure(rug.Profile);
            body.position = new Vector3(-2.45f, .12f, -3.1f);
            body.rotation = Quaternion.LookRotation(Vector3.left);
            yield return WaitTicks(25);
            Press(Key.C, Key.W);
            yield return WaitTicks(140);
            Assert.That(car.GetComponent<SuctionController>().IsOn, Is.True);
            Assert.That(Vector3.Dot(body.rotation * Vector3.up, Vector3.up), Is.GreaterThan(.98f));
            Assert.That(body.position.x, Is.LessThan(-2.80f));
        }

        [UnityTest]
        public IEnumerator SuctionTakesOverWallAndCeilingWithoutDebugKey()
        {
            var stand = car.GetComponent<StandFeedback>() ?? car.gameObject.AddComponent<StandFeedback>();
            body.position = new Vector3(0f, .12f, 6.25f);
            yield return WaitTicks(20);
            yield return HookAndReel("Wall Winch Anchor", 230);
            var suction = car.GetComponent<SuctionController>();
            var winch = car.GetComponent<WinchController>();
            Press(Key.C);
            yield return WaitTicks(20);
            Assert.That(suction.Adhered, Is.True);
            Assert.That(suction.Reserve, Is.LessThan(.99f));

            Press();
            yield return WaitTicks(3);
            Press(Key.C);
            yield return WaitTicks(5);
            var charge = suction.Reserve;
            Press();
            yield return WaitTicks(15);
            Assert.That(suction.Reserve, Is.GreaterThan(charge));
            Assert.That(car.GroundedWheels, Is.EqualTo(4));

            Press(Key.C);
            yield return WaitTicks(5);
            yield return ReleaseHook();
            Assert.That(winch.Attached, Is.False);
            Assert.That(suction.Adhered, Is.True);
            var wallHeight = body.position.y;
            for (int tick = 0; tick < 155 && body.position.y < 1.72f; tick++)
            {
                Press(Key.W);
                yield return new WaitForFixedUpdate();
            }
            Press();
            yield return WaitTicks(20);
            Assert.That(body.position.y, Is.GreaterThan(wallHeight + .25f));
            yield return HookAndReel("Ceiling Winch Anchor", 325);
            yield return WaitTicks(32);
            Assert.That(suction.Adhered, Is.True, $"До отцепки {body.position}, контакты {car.GroundedWheels}");
            yield return ReleaseHook();
            Assert.That(suction.Adhered, Is.True, $"Position {body.position}, up {body.rotation * Vector3.up}, reserve {suction.Reserve:F3}");
            Assert.That(Vector3.Dot(body.rotation * Vector3.up, Vector3.down), Is.GreaterThan(.98f));
            Assert.That(winch.Attached, Is.False);
            suction.UnlimitedReserve = true;
            yield return WaitTicks(20);
            Assert.That(suction.Adhered, Is.True);
            Assert.That(suction.Reserve, Is.EqualTo(1f));
            suction.UnlimitedReserve = false;
            for (int tick = 0; tick < 940 && suction.IsOn; tick++)
                yield return new WaitForFixedUpdate();
            Assert.That(suction.IsOn, Is.False);
            Assert.That(suction.Adhered, Is.False);
            Assert.That(suction.Reserve, Is.LessThan(.01f));
            yield return WaitTicks(3);
            Assert.That(Vector3.Dot(body.rotation * Vector3.up, Vector3.down), Is.GreaterThan(.95f));
            yield return WaitTicks(21);
            Assert.That(car.IsFalling, Is.True);
            Assert.That(Vector3.Angle(body.rotation * Vector3.up, Vector3.up), Is.InRange(10f, 160f));
            Assert.That(car.IsRespawning, Is.False);
            Assert.That(stand.SimulatedMotion.Acceleration, Is.EqualTo(Vector3.zero));
            yield return WaitTicks(90);
            Assert.That(body.position.y, Is.LessThan(.3f));
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
            Assert.That(Vector3.Dot(body.rotation * Vector3.up, Vector3.up), Is.GreaterThan(.999f));
        }

        [UnityTest]
        public IEnumerator SuctionRejectsPorousContact()
        {
            var suction = car.GetComponent<SuctionController>();
            suction.UnlimitedReserve = true;
            int refusals = 0;
            suction.Rejected += () => refusals++;
            var panel = GameObject.Find("Porous Suction Test Panel").GetComponent<SurfaceSystem>();
            GameObject.Find("Wall Front").GetComponent<SurfaceSystem>().Configure(panel.Profile);
            body.position = new Vector3(0f, .12f, 6.25f);
            yield return WaitTicks(20);
            yield return HookAndReel("Wall Winch Anchor", 230);
            Assert.That(car.CurrentSurface.Kind, Is.EqualTo(SurfaceKind.Porous));
            Press(Key.C);
            yield return WaitTicks(5);
            Assert.That(refusals, Is.EqualTo(1));
            Assert.That(suction.IsOn, Is.False);
            Assert.That(suction.Reserve, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator RouteRevealsTrainControlAfterSixtySecondsWithoutAFall()
        {
            yield return LoadRoomForDriving();
            var driver = Object.FindFirstObjectByType<CarController>();
            var route = Object.FindFirstObjectByType<WorkshopRoute>();
            route.Begin(driver);
            route.CheckControlHintTimeout(60f);
            Assert.That(route.Objective, Does.Not.Contain("Пульт"));

            route.GrantHarpoon();
            route.CheckControlHintTimeout(59.99f);
            Assert.That(route.Objective, Does.Not.Contain("Пульт"));
            route.CheckControlHintTimeout(60f);
            Assert.That(route.Objective, Does.Contain("Пульт"));
            route.GrantBattery();
            route.CheckControlHintTimeout(59.99f);
            Assert.That(route.ControlHintReady, Is.False);
            route.CheckControlHintTimeout(60f);
            Assert.That(route.Objective, Does.Contain("кнопку"));
        }

        [UnityTest]
        public IEnumerator ParkedTrainDeflectsLandingFromOverlook()
        {
            yield return LoadRoomForDriving();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            var route = Object.FindFirstObjectByType<WorkshopRoute>();
            route.GrantHarpoon();
            var toys = route.rally.toyControls;
            var ledge = GameObject.Find("Railway overlook eye").GetComponent<WinchAnchor>().Support.bounds;
            var start = new Vector3(2.84f, ledge.max.y + .11f, ledge.max.z - .35f);
            car.PlaceAtCheckpoint(new Pose(start, Quaternion.identity));
            yield return WaitTicks(30);
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
            Press(Key.W);
            for (int tick = 0; tick < 120 && body.position.y > ledge.max.y; tick++)
                yield return new WaitForFixedUpdate();
            Press();
            yield return WaitTicks(150);
            Assert.That(toys.TrainMoving, Is.False);
            Assert.That(body.position.y, Is.LessThan(1f), $"Stuck on train at {body.position:F3}");
            Assert.That(route.ControlHintReady, Is.True);
        }

        [UnityTest]
        public IEnumerator RouteOnlyRevealsControlsWhenTheyAreRelevant()
        {
            yield return LoadRoomForDriving();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            var route = Object.FindFirstObjectByType<WorkshopRoute>();
            route.Begin(car);
            route.GrantHarpoon();
            Assert.That(route.Objective, Does.Not.Contain("пульт"));

            var toys = route.rally.toyControls;
            var trainShape = toys.trainEngine.GetComponentInChildren<Collider>();
            body.position = trainShape.bounds.center + Vector3.up * .23f;
            yield return WaitTicks(2);
            Assert.That(route.Objective, Does.Not.Contain("пульт"));
            body.position = trainShape.bounds.center + Vector3.down * .60f;
            yield return WaitTicks(2);
            Assert.That(route.ControlHintReady, Is.True);
            Assert.That(route.Objective, Does.Contain("пульт"));

            route.GrantBattery();
            Assert.That(route.Objective, Does.Not.Contain("кнопку"));
            body.position = toys.launchButton.position + Vector3.up * .30f;
            yield return WaitTicks(2);
            Assert.That(route.ControlHintReady, Is.False);
            body.position = toys.launchButton.position + Vector3.down * .60f;
            yield return WaitTicks(2);
            Assert.That(route.ControlHintReady, Is.True);
            Assert.That(route.Objective, Does.Contain("кнопку"));
        }

        [UnityTest]
        public IEnumerator RouteStartsQuietlyAndExplainsNewEquipmentImmediately()
        {
            yield return LoadRoomForDriving();
            yield return null;
            Assert.That(GameObject.Find("Route hint"), Is.Null);
            var route = Object.FindFirstObjectByType<WorkshopRoute>();

            route.GrantHarpoon();
            yield return null;
            yield return null;
            var hint = GameObject.Find("Route hint").GetComponentInChildren<UnityEngine.UI.Text>();
            Assert.That(hint.text, Does.Contain("Выстрели").IgnoreCase);

            route.GrantBattery();
            yield return null;
            yield return null;
            Assert.That(hint.text, Does.Contain("Включи её"));
        }

        [UnityTest]
        public IEnumerator RailShelfWinchCanRetrieveSealedParcelAndDropBatteryOnParquet()
        {
            yield return LoadRoomForDriving();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            var route = Object.FindFirstObjectByType<WorkshopRoute>();
            var winch = car.GetComponent<WinchController>();
            route.Begin(car);
            route.GrantHarpoon();
            var firingPosition = new Vector3(2.889f, 1.38f, -.173f);
            var towardParcel = Vector3.ProjectOnPlane(route.parcel.transform.position - firingPosition, Vector3.up);
            car.PlaceAtCheckpoint(new Pose(firingPosition, Quaternion.LookRotation(towardParcel)));
            yield return WaitTicks(150);
            Assert.That(route.parcel.Opened, Is.False);
            Assert.That(route.parcel.transform.position.y, Is.GreaterThan(2f));
            yield return HookAndReel(route.parcel.name, 38, route.parcel.transform.position + Vector3.up * .092f);
            Assert.That(winch.AttachedSurface.attachedRigidbody, Is.EqualTo(route.parcel.GetComponent<Rigidbody>()));
            yield return ReleaseHook();
            for (int tick = 0; tick < 180 && !route.parcel.Released; tick++)
                yield return new WaitForFixedUpdate();
            Assert.That(route.parcel.Released, Is.True, $"Parcel stopped at {route.parcel.transform.position}");
            yield return WaitTicks(55);
            Assert.That(route.parcel.cell.position.y, Is.InRange(.005f, .065f));
            Vector3 cellCenter = route.parcel.cell.worldCenterOfMass;
            Assert.That(route.parcel.GetComponentsInChildren<Collider>().Any(shape =>
                shape.enabled && (shape.ClosestPoint(cellCenter) - cellCenter).sqrMagnitude < .000001f), Is.False,
                $"Released cell must be outside the carton at {cellCenter:F3}");
            Assert.That(route.HasBattery, Is.False, "The player is still on the rail shelf.");
            // Leave the rail shelf and approach the loose cell on the parquet.
            for (int tick = 0; tick < 220 && body.position.y > .18f; tick++)
            {
                if (tick < 38) Press(Key.W,Key.A); else Press(Key.W);
                yield return new WaitForFixedUpdate();
            }
            Press();
            yield return WaitTicks(20);
            Assert.That(body.position.y, Is.LessThan(.18f), $"Descent ended at {body.position}");
            for (int tick = 0; tick < 400 && !route.HasBattery; tick++)
            {
                Vector3 toCell = Vector3.ProjectOnPlane(route.parcel.cell.position - body.position, Vector3.up);
                float angle = Vector3.SignedAngle(body.rotation * Vector3.forward, toCell, Vector3.up);
                bool reverse = Mathf.Abs(angle) > 90f;
                Key throttle = reverse ? Key.S : Key.W;
                if (reverse) angle = -Mathf.DeltaAngle(180f, angle);
                if (body.linearVelocity.magnitude > .45f) Press();
                else if (angle > 6f) Press(throttle, Key.D);
                else if (angle < -6f) Press(throttle, Key.A);
                else Press(throttle);
                yield return new WaitForFixedUpdate();
            }
            Press();
            Assert.That(route.Stage, Is.EqualTo(WorkshopRoute.Phase.Traverse), $"Car {body.position}, cell {route.parcel.cell.position}");
            Assert.That(car.GetComponent<SuctionController>().PowerAvailable, Is.True);
            yield return null;
            yield return null;
            var fill = car.transform.Find("Vuena Convertible/NookCarVisual/SuctionGauge_Fill");
            Assert.That(fill.localScale.x, Is.EqualTo(1f).Within(.001f));
            Press(Key.C);
            yield return WaitTicks(5);
            Press();
            Assert.That(car.GetComponent<SuctionController>().IsOn, Is.True);
        }

        [UnityTest]
        public IEnumerator TwoWinchEyesConnectTheCornerShelves()
        {
            yield return LoadRoomForDriving();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            Object.FindFirstObjectByType<WorkshopRoute>().GrantHarpoon();
            car.PlaceAtCheckpoint(new Pose(new Vector3(1.43f, 1.14f, -3.25f),
                Quaternion.LookRotation(Vector3.right)));
            yield return WaitTicks(30);

            foreach (string eyeName in new[] { "Corner shelf eye", "Railway overlook eye" })
            {
                var eye = GameObject.Find(eyeName).GetComponent<WinchAnchor>();
                Bounds shelf = eye.Support.bounds;
                var star = eye.transform.Find("Painted maple star");
                Assert.That(star, Is.Not.Null);
                Assert.That(eye.VisualPoint, Is.EqualTo(star.position));
                if (eyeName == "Railway overlook eye")
                {
                    Vector3 towardRailway = Vector3.ProjectOnPlane(eye.transform.position - body.position, Vector3.up);
                    car.PlaceAtCheckpoint(new Pose(body.position, Quaternion.LookRotation(towardRailway)));
                    yield return WaitTicks(10);
                }
                yield return HookAndReel(eyeName, 0);
                Assert.That(car.GetComponent<WinchController>().TryGetAimHit(out _), Is.False,
                    "The shelf ornament must not override cockpit aim.");
                var winch = car.GetComponent<WinchController>();
                var last = new Pose(body.position, body.rotation);
                int liftTicks = 0;
                for (int tick = 0; tick < 260; tick++)
                {
                    Vector3 position = body.position;
                    if (body.isKinematic)
                    {
                        Assert.That(Vector3.Distance(last.position, position), Is.LessThan(.72f * Time.fixedDeltaTime), eyeName);
                        Assert.That(Quaternion.Angle(last.rotation, body.rotation), Is.LessThan(110f * Time.fixedDeltaTime), eyeName);
                        if (++liftTicks == 30)
                        {
                            Press();
                            yield return null;
                            yield return WaitTicks(4);
                            Assert.That(winch.State, Is.EqualTo(WinchState.AttachedHolding));
                            var held = new Pose(body.position, body.rotation);
                            yield return WaitTicks(8);
                            Assert.That(Vector3.Distance(held.position, body.position), Is.LessThan(.001f));
                            Assert.That(Quaternion.Angle(held.rotation, body.rotation), Is.LessThan(.1f));
                        }
                    }
                    Press(Key.X);
                    last = new Pose(body.position, body.rotation);
                    if (!body.isKinematic && body.linearVelocity.magnitude < .18f &&
                        car.GroundedWheels >= 3 && position.y > shelf.max.y &&
                        shelf.Contains(new Vector3(position.x, shelf.center.y, position.z))) break;
                    yield return new WaitForFixedUpdate();
                }
                Assert.That(liftTicks, Is.GreaterThan(30), eyeName);
                Assert.That(winch.IsRestingOnShelf, Is.True, eyeName);
                Press();
                Assert.That(body.position.y, Is.GreaterThan(shelf.max.y),
                    $"Above {eyeName} before release: {body.position}, grounded {car.GroundedWheels}");
                yield return ReleaseHook();
                yield return WaitTicks(25);
                Assert.That(shelf.Contains(new Vector3(body.position.x, shelf.center.y, body.position.z)), Is.True,
                    $"Landing for {eyeName}: {body.position}");
                Assert.That(body.position.y, Is.GreaterThan(shelf.max.y));
                Assert.That(car.GroundedWheels, Is.GreaterThanOrEqualTo(2));
            }
        }

        [UnityTest]
        public IEnumerator CableBendsAroundTheCornerShelf()
        {
            yield return LoadRoomForDriving();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            Object.FindFirstObjectByType<WorkshopRoute>().GrantHarpoon();
            var eye = GameObject.Find("Corner shelf eye").GetComponent<WinchAnchor>();
            var heading = Quaternion.LookRotation(Vector3.right);
            car.PlaceAtCheckpoint(new Pose(new Vector3(1.43f, 1.14f, -3.25f), heading));
            yield return WaitTicks(30);
            yield return HookAndReel(eye.name, 0);

            car.PlaceAtCheckpoint(new Pose(new Vector3(2.43f, 1.28f, -3.15f), heading));
            yield return WaitTicks(2);
            yield return null;
            var cable = car.transform.Find("Winch Visuals").GetComponent<LineRenderer>();
            Assert.That(cable.positionCount, Is.GreaterThan(2));
            for (int i = 1; i < cable.positionCount; i++)
            {
                Vector3 start = cable.GetPosition(i - 1);
                Vector3 delta = cable.GetPosition(i) - start;
                Assert.That(eye.Support.Raycast(new Ray(start, delta.normalized), out _, delta.magnitude - .002f),
                    Is.False);
            }
        }

        [UnityTest]
        public IEnumerator GarageRequiresPlaneLaunchAndEntryAfterDrumTraverse()
        {
            yield return LoadRoomForDriving();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            var route = Object.FindFirstObjectByType<WorkshopRoute>();
            route.Begin(car);
            route.GrantBattery();
            var rally = route.rally;
            var suction = car.GetComponent<SuctionController>();
            void Place(Vector3 position, Quaternion rotation)
            {
                body.position = position;
                body.rotation = rotation;
                body.linearVelocity = body.angularVelocity = Vector3.zero;
                Physics.SyncTransforms();
            }
            // Landing on the trophy shelf ahead of the field must leave the shutter closed.
            Place(rally.landing.position, Quaternion.identity);
            yield return WaitTicks(16);
            Assert.That(route.Stage, Is.EqualTo(WorkshopRoute.Phase.Traverse));
            Assert.That(rally.toyControls.GateBroken, Is.False);
            Assert.That(rally.toyControls.gate.gameObject.activeSelf, Is.True);

            // The same trajectory over the shelf is a shortcut, including entry and exit in order.
            Place(rally.undersideEntry.position + Vector3.up*.28f, Quaternion.LookRotation(Vector3.left));
            yield return WaitTicks(12);
            Place(rally.undersideExit.position + Vector3.up*.28f, Quaternion.LookRotation(Vector3.left));
            yield return WaitTicks(12);
            Assert.That(route.Stage, Is.EqualTo(WorkshopRoute.Phase.Traverse));

            Place(rally.undersideEntry.position, Quaternion.LookRotation(Vector3.left, Vector3.down));
            Press(Key.C); yield return WaitTicks(5); Press(); yield return WaitTicks(6);
            Assert.That(suction.Adhered, Is.True, $"Underside entry {body.position}");
            Press(Key.W);
            for (int i=0;i<210 && route.Stage == WorkshopRoute.Phase.Traverse;i++) yield return new WaitForFixedUpdate();
            Press();
            Assert.That(route.Stage, Is.EqualTo(WorkshopRoute.Phase.Descent), $"Under the drum {body.position}");
            Press(Key.C); yield return WaitTicks(3); Press();
            Place(rally.landing.position, Quaternion.identity);
            yield return WaitTicks(20);
            Assert.That(route.Stage, Is.EqualTo(WorkshopRoute.Phase.Descent));

            car.ReturnToCheckpoint();
            yield return WaitTicks(80);
            Assert.That(Vector3.Distance(body.position, rally.lowerRest.position), Is.LessThan(.06f));
            yield return DriveFromLedgeToCeiling();
            // The old belay was removed. Landing alone does not open the garage.
            Place(rally.landing.position, Quaternion.identity);
            yield return WaitTicks(30);
            Assert.That(rally.toyControls.GateBroken, Is.False);
            // The garage is now on the opposite wall, separate from the belay landing.
            var heading = -rally.toyControls.gateContact.forward;
            var shelfPose = new Pose(rally.finish.position - heading * .19f, Quaternion.LookRotation(heading));
            Place(rally.toyControls.launchButton.position + new Vector3(0f, .058f, -.104f), Quaternion.identity);
            for (int tick = 0; tick < 430 && !rally.toyControls.GateBroken; tick++)
                yield return new WaitForFixedUpdate();
            Assert.That(rally.toyControls.GateBroken, Is.True);
            Place(shelfPose.position, shelfPose.rotation);
            // Turn toward the opening; the car can settle facing either way after it unhooks.
            string arrival = $"arrival {body.position}, yaw {body.rotation.eulerAngles.y:F1}";
            Vector3 toOpening = Vector3.ProjectOnPlane(rally.finish.position - body.position, Vector3.up);
            bool backIn = Vector3.Dot(car.transform.forward, toOpening) < 0f;
            if (backIn && Vector3.Angle(-car.transform.forward, toOpening) > 32f)
            {
                float sense = Vector3.SignedAngle(car.transform.forward, Vector3.left, Vector3.up);
                Press(sense > 0f ? Key.D : Key.A);
                yield return WaitTicks(38);
                for (int i = 0; i < 110 && body.position.x > rally.landing.position.x - .12f &&
                    Vector3.Angle(car.transform.forward, Vector3.left) > 10f; i++)
                {
                    Press(Key.W, sense > 0f ? Key.D : Key.A);
                    yield return new WaitForFixedUpdate();
                }
                Press();
                yield return WaitTicks(18);
            }
            int previousCompletion = PlayerPrefs.GetInt(WorkshopRoute.CompletionPreference, -1);
            PlayerPrefs.DeleteKey(WorkshopRoute.CompletionPreference);
            try
            {
                yield return DriveToFinish();
                Assert.That(route.Stage, Is.EqualTo(WorkshopRoute.Phase.FreeDrive), $"{arrival}, finish {body.position}, heading {body.rotation.eulerAngles}");
                Assert.That(rally.ribbon.gameObject.activeSelf, Is.False);
                Assert.That(WorkshopRoute.FreeModeUnlocked, Is.True);
                if (car.TryGetComponent<GameMenu>(out var menu))
                {
                    yield return null;
                    Assert.That(menu.CurrentScreen, Is.EqualTo(GameMenu.Screen.Finished));
                    Vector3 finishPosition = body.position;
                    float deadline = Time.realtimeSinceStartup + 8f;
                    GameObject continueButton = GameObject.Find("Продолжить в свободном режиме");
                    while (!continueButton && Time.realtimeSinceStartup < deadline)
                    {
                        yield return null;
                        continueButton = GameObject.Find("Продолжить в свободном режиме");
                    }
                    Assert.That(continueButton, Is.Not.Null);
                    continueButton.GetComponentInParent<UnityEngine.UI.Button>().onClick.Invoke();
                    Assert.That(menu.CurrentScreen, Is.EqualTo(GameMenu.Screen.Playing));
                    Assert.That(body.position, Is.EqualTo(finishPosition));
                }
            }
            finally
            {
                if (previousCompletion < 0) PlayerPrefs.DeleteKey(WorkshopRoute.CompletionPreference);
                else PlayerPrefs.SetInt(WorkshopRoute.CompletionPreference, previousCompletion);
                PlayerPrefs.Save();
            }

            IEnumerator DriveToFinish()
            {
                for (int i = 0; i < 270 && route.Stage != WorkshopRoute.Phase.FreeDrive; i++)
                {
                    var toGate = Vector3.ProjectOnPlane(rally.finish.position - body.position, Vector3.up);
                    float angle = Vector3.SignedAngle(body.rotation * Vector3.forward, toGate, Vector3.up);
                    Key motion = backIn ? Key.S : Key.W;
                    float steer = backIn ? -Mathf.DeltaAngle(180f, angle) : angle;
                    if (Mathf.Abs(steer) > 10f && body.linearVelocity.magnitude > .28f)
                        Press(steer > 0f ? Key.D : Key.A);
                    else if (Mathf.Abs(steer) > 5f) Press(motion, steer > 0f ? Key.D : Key.A);
                    else Press(motion);
                    yield return new WaitForFixedUpdate();
                }
                Press();
            }
        }

        [UnityTest]
        public IEnumerator CampaignStartsOnBooksAndCollectsHarpoonAcrossBedBridge()
        {
            yield return LoadRoomForDriving();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            var route = Object.FindFirstObjectByType<WorkshopRoute>();
            route.Begin(car);
            route.PlaceAtStart();
            var winch = car.GetComponent<WinchController>();
            Assert.That(body.position.y, Is.GreaterThan(.26f));
            Assert.That(route.Stage, Is.EqualTo(WorkshopRoute.Phase.Drive));
            Assert.That(winch.Available || route.HasBattery, Is.False);
            winch.Step(default, true, new Vector3(3.9f, .4f, -3f), Quaternion.LookRotation(Vector3.right), Time.fixedDeltaTime);
            Assert.That(winch.Attached, Is.False);
            yield return WaitTicks(30);

            Press(Key.W);
            for (int tick = 0; tick < 280 && body.position.z < -.3375f; tick++)
                yield return new WaitForFixedUpdate();
            Press();
            Assert.That(route.Stage, Is.EqualTo(WorkshopRoute.Phase.Seesaw), $"Ruler exit {body.position:F3}");
            car.PlaceAtCheckpoint(new Pose(new Vector3(-.288f, .107f, 2.4255f), Quaternion.LookRotation(Vector3.left)));
            yield return WaitTicks(16);
            Press(Key.W);
            for (int tick = 0; tick < 250 && body.position.x > -2.25f; tick++)
                yield return new WaitForFixedUpdate();
            Press();
            Assert.That(body.position.x, Is.LessThan(-2.106f), "Reached the blanket");
            Assert.That(body.position.y, Is.GreaterThan(.49f));
            Assert.That(winch.Available, Is.False);

            car.PlaceAtCheckpoint(new Pose(new Vector3(-2.6712f, .56f, 1.6785f), Quaternion.LookRotation(Vector3.back)));
            yield return WaitTicks(16);
            Press(Key.W);
            for (int tick = 0; tick < 320 && !winch.Available; tick++)
                yield return new WaitForFixedUpdate();
            Press();
            Assert.That(route.Stage, Is.EqualTo(WorkshopRoute.Phase.Parcel), $"Robot cabinet {body.position:F3}");
            Assert.That(winch.Available, Is.True);
            Assert.That(route.HasBattery, Is.False);
            Assert.That(route.rally.harpoonPickup.gameObject.activeSelf, Is.False);
            Assert.That(winch.Attached, Is.False);
        }

        [UnityTest]
        public IEnumerator FormerRockerLocationIsClear()
        {
            yield return StartPoweredRallyAt(new Vector3(2.205f, .108f, -1.0935f), Vector3.forward);
            Assert.That(GameObject.Find("Wooden rocker"), Is.Null);
            Assert.That(GameObject.Find("Desk pennant"), Is.Null);
            Press(Key.W);
            for (int tick = 0; tick < 220 && body.position.z < -.4365f; tick++)
                yield return new WaitForFixedUpdate();
            Press();
            Assert.That(body.position.z, Is.GreaterThan(-.4725f));
            Assert.That(body.position.y, Is.InRange(.09f, .14f));
        }

        [UnityTest]
        public IEnumerator RallyWindowWallConnectsLowerLedgeToCeiling()
        {
            yield return StartPoweredRallyAt(new Vector3(1.502f, 1.088f, 3.128f), Vector3.forward);
            yield return DriveFromLedgeToCeiling();
        }

        private IEnumerator DriveFromLedgeToCeiling()
        {
            var suction = car.GetComponent<SuctionController>();
            Press(Key.C, Key.W);
            for (int i=0; i<680 && car.transform.up.y > -.94f; i++) yield return new WaitForFixedUpdate();
            Press(); yield return WaitTicks(12);
            Assert.That(body.position.y, Is.EqualTo(GameObject.Find("Ceiling").GetComponent<Collider>().bounds.min.y - .11f).Within(.05f), $"Wall climb ended at {body.position}, up {car.transform.up}");
            Assert.That(suction.Adhered, Is.True);
            Assert.That(car.transform.up.y, Is.LessThan(-.94f));

        }

        private IEnumerator StartPoweredRallyAt(Vector3 position, Vector3 heading)
        {
            yield return LoadRoomForDriving();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            var route = Object.FindFirstObjectByType<WorkshopRoute>();
            route.Begin(car);
            route.GrantBattery();
            body.position = position;
            body.rotation = Quaternion.LookRotation(heading);
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            yield return WaitTicks(12);
        }

        private IEnumerator DriveToward(Vector3 target, int ticks, float tolerance)
        {
            for (int i = 0; i < ticks; i++)
            {
                Vector3 toTarget = Vector3.ProjectOnPlane(target - body.position, Vector3.up);
                if (toTarget.magnitude <= tolerance) yield break;
                if (target.z < -1f && target.x < -2f)
                    toTarget.z = Mathf.Max(toTarget.z, -.38f);
                float turn = Vector3.SignedAngle(car.transform.forward, toTarget, Vector3.up);
                float angle = turn - car.SteeringAngle * .85f - body.angularVelocity.y * 3f;
                bool coast = body.linearVelocity.magnitude > (Mathf.Abs(turn) > 12f ? .34f : .52f);
                if (Mathf.Abs(angle) <= 3f)
                {
                    if (coast) Press();
                    else Press(Key.W);
                }
                else if (coast) Press(angle > 0f ? Key.D : Key.A);
                else Press(Key.W, angle > 0f ? Key.D : Key.A);
                yield return new WaitForFixedUpdate();
            }
        }

        [UnityTest]
        public IEnumerator NewGameDrivesFromAtlasToHarpoonWithoutCheckpoints()
        {
            float originalDelta = Time.captureDeltaTime;
            int previous = PlayerPrefs.GetInt(WorkshopRoute.CompletionPreference, -1);
            PlayerPrefs.DeleteKey(WorkshopRoute.CompletionPreference);
            try
            {
                yield return SceneManager.LoadSceneAsync("NookRoom");
                var menu = Object.FindFirstObjectByType<GameMenu>();
                car = Object.FindFirstObjectByType<CarController>();
                body = car.GetComponent<Rigidbody>();
                var route = Object.FindFirstObjectByType<WorkshopRoute>();
                yield return null;
                GameObject.Find("Играть").GetComponentInParent<UnityEngine.UI.Button>().onClick.Invoke();
                float deadline = Time.realtimeSinceStartup + 8f;
                while (menu.CurrentScreen != GameMenu.Screen.Playing && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.That(menu.CurrentScreen, Is.EqualTo(GameMenu.Screen.Playing));
                Assert.That(route.HasBattery || route.HasHarpoon || WorkshopRoute.FreeModeUnlocked, Is.False);
                while (car.GetComponent<InputMapper>().Suspended && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.That(car.GetComponent<InputMapper>().Suspended, Is.False);
                // Keep the keyboard sequence reproducible even when the editor runs in the background.
                Time.captureDeltaTime = 3f * Time.fixedDeltaTime;
                yield return WaitTicks(10);
                for (int i = 0; i < 300 && route.Stage == WorkshopRoute.Phase.Drive; i++)
                {
                    Press(Key.W);
                    yield return new WaitForFixedUpdate();
                }
                Assert.That(route.Stage, Is.EqualTo(WorkshopRoute.Phase.Seesaw), $"Atlas exit {body.position:F3}");

                // World X/Z steering targets. Only the keyboard drives the car between them.
                Vector2[] path = {
                    new(1.37f, .24f), new(.96f, 1.4f), new(.66f, 1.93f), new(.24f, 2.36f),
                    new(-.07f, 2.43f), new(-.45f, 2.43f), new(-2.39f, 2.43f),
                    new(-2.67f, 2.09f), new(-2.67f, 1.53f), new(-2.68f, -1.08f)
                };
                foreach (var point in path)
                {
                    var target = new Vector3(point.x, 0, point.y);
                    // Leave room to turn on the open floor before lining up with the ramp.
                    float tolerance = point.x > .5f && point.y > 1.8f ? .17f : .115f;
                    yield return DriveToward(target, 520, tolerance);
                    Assert.That(Vector3.ProjectOnPlane(target - body.position, Vector3.up).magnitude,
                        Is.LessThan(tolerance + .045f), $"Target {point} at {body.position:F3}");
                }
                for (int tick = 0; tick < 15 && !route.HasHarpoon; tick++)
                {
                    Press(Key.W);
                    yield return new WaitForFixedUpdate();
                }
                Press();
                yield return WaitTicks(25);
                Assert.That(route.HasHarpoon, Is.True, $"Pickup at {body.position:F3}");
                Assert.That(route.Stage, Is.EqualTo(WorkshopRoute.Phase.Parcel));
            }
            finally
            {
                Time.captureDeltaTime = originalDelta;
                if (previous < 0) PlayerPrefs.DeleteKey(WorkshopRoute.CompletionPreference);
                else PlayerPrefs.SetInt(WorkshopRoute.CompletionPreference, previous);
                PlayerPrefs.Save();
            }
        }

        [UnityTest]
        public IEnumerator WinchLandsOnEaselBookBeforeBatteryPickup()
        {
            yield return LoadRoomForDriving();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            var route = Object.FindFirstObjectByType<WorkshopRoute>();
            route.GrantHarpoon();
            Assert.That(route.HasBattery, Is.False);
            var winch = car.GetComponent<WinchController>();
            var book = Object.FindObjectsByType<WinchSurface>(FindObjectsSortMode.None)
                .Single(surface => surface.LandingSurface && surface.transform.position.z < -2.9f);
            var cover = book.LandingSurface;
            var edge = cover.bounds.center + Vector3.forward * (cover.bounds.extents.z - .03f) - Vector3.up * .003f;
            car.PlaceAtCheckpoint(new Pose(new Vector3(.557f, .108f, -1.94f), Quaternion.Euler(0, 176f, 0)));
            yield return WaitTicks(30);

            var ray = edge - winch.CableOrigin;
            Assert.That(Physics.Raycast(winch.CableOrigin, ray, out var hit, 2f), Is.True);
            Assert.That(hit.collider.GetComponentInParent<WinchSurface>(), Is.SameAs(book));
            yield return HookAndReel(hit.collider.name, 0, edge);
            Assert.That(winch.Support, Is.SameAs(cover));
            Press(Key.X);
            for (int tick = 0; tick < 400 && !winch.IsRestingOnShelf; tick++)
                yield return new WaitForFixedUpdate();
            Press();
            Assert.That(winch.IsRestingOnShelf, Is.True, $"Cable stopped at {body.position:F3}");
            yield return ReleaseHook();
            yield return WaitTicks(40);
            Assert.That(route.HasBattery, Is.False);
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
            Assert.That(body.position.y, Is.GreaterThan(cover.bounds.max.y));
            Assert.That(cover.bounds.Contains(new Vector3(body.position.x, cover.bounds.center.y, body.position.z)),
                Is.True, $"Landing outside the book at {body.position:F3}");
        }

        [UnityTest]
        public IEnumerator DriveFromLedgeViaCeilingToLaunchButton()
        {
            yield return LoadRoomForDriving();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            var route = Object.FindFirstObjectByType<WorkshopRoute>();
            route.GrantBattery();
            var toys = route.rally.toyControls;
            var button = toys.launchButton.position;
            var suction = car.GetComponent<SuctionController>();
            car.PlaceAtCheckpoint(new Pose(route.rally.lowerRest.position, Quaternion.identity));
            yield return WaitTicks(25);
            Assert.That(toys.GateBroken, Is.False);
            yield return DriveFromLedgeToCeiling();
            string origin = $"Start {body.position:F3} {car.transform.forward:F3}";
            Press(Key.A);
            yield return WaitTicks(30);
            for (int i = 0; i < 240 && (body.position.z < button.z - .09f || body.position.x < button.x - .20f); i++)
            {
                var goal = new Vector3(button.x - .10f, body.position.y, button.z + .08f);
                float turn = Vector3.SignedAngle(car.transform.forward, goal - body.position, car.transform.up);
                if (body.linearVelocity.magnitude > .32f) Press(turn > 0 ? Key.D : Key.A);
                else if (Mathf.Abs(turn) < 6f) Press(Key.W);
                else Press(Key.W, turn > 0 ? Key.D : Key.A);
                yield return new WaitForFixedUpdate();
            }
            Press();
            yield return WaitTicks(25);
            string drop = $"{origin}, drop {body.position:F3} direction {car.transform.forward:F3}, button {button:F3}";
            Assert.That(suction.Adhered, Is.True, drop);
            Press(Key.C);
            yield return WaitTicks(3);
            Press();
            yield return WaitTicks(75);
            Assert.That(car.GroundedWheels, Is.EqualTo(4), $"{drop}, landing {body.position:F3}");
            Assert.That(Mathf.Abs(body.position.y - button.y), Is.LessThan(.15f), $"{drop}, landing {body.position:F3}");

            for (int i = 0; i < 320 && !toys.GateBroken; i++) yield return new WaitForFixedUpdate();
            Assert.That(toys.GateBroken, Is.True, $"{drop}, car {body.position:F3} forward {car.transform.forward:F3}");
        }

        [UnityTest]
        public IEnumerator RallyWinchConnectsDeskToDrumShelf()
        {
            yield return LoadRoomForDriving();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            var route = Object.FindFirstObjectByType<WorkshopRoute>();
            route.Begin(car);
            route.GrantBattery();
            var rally = route.rally;
            var desk = GameObject.Find("Writing Desk — Plateau").GetComponent<Collider>().bounds;
            car.PlaceAtCheckpoint(new Pose(new Vector3(desk.min.x + .12f,
                desk.max.y + .12f, desk.max.z - .19f), Quaternion.identity));
            yield return WaitTicks(30);
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
            var target = rally.undersideEntry.position + new Vector3(0f, .107f, -.05f);
            var winch = car.GetComponent<WinchController>();
            Assert.That(Vector3.Distance(winch.CableOrigin, target), Is.LessThanOrEqualTo(2f),
                $"Shooting position {body.position:F3}, target {target:F3}");
            // Reel off the desk first. Save the suction charge for docking and driving underneath.
            yield return HookAndReel("Maple Shelf", 0, target);
            Press(Key.X);
            yield return WaitTicks(160);
            Press(Key.X, Key.C);
            yield return WaitTicks(3);
            Press(Key.X);
            yield return WaitTicks(397);
            Press();
            yield return WaitTicks(25);
            Assert.That(car.transform.up.y, Is.LessThan(-.85f), $"Winched to {body.position} from the desk");
            yield return ReleaseHook();
            Assert.That(car.GetComponent<SuctionController>().Adhered, Is.True);
            string dock = $"Dock {body.position}, forward {car.transform.forward}";
            Assert.That(car.GroundedWheels, Is.GreaterThanOrEqualTo(2), dock);
            var exitDirection = Vector3.ProjectOnPlane(rally.undersideExit.position - body.position, car.transform.up);
            // When the car docks nearly perpendicular to the shelf, turn towards its
            // wider side before driving across the exit gate.
            float alignment = Vector3.Dot(car.transform.forward, exitDirection.normalized);
            bool reverse = Mathf.Abs(alignment) < .30f ? car.transform.forward.z < 0f : alignment < 0f;
            float initialTurn = Vector3.SignedAngle(reverse ? -car.transform.forward : car.transform.forward,
                exitDirection, car.transform.up);
            if (Mathf.Abs(initialTurn) > 25f)
            {
                Press((reverse ? -initialTurn : initialTurn) > 0f ? Key.D : Key.A);
                yield return WaitTicks(32);
            }
            for (int i = 0; i < 400 && route.Stage == WorkshopRoute.Phase.Traverse; i++)
            {
                var direction = Vector3.ProjectOnPlane(rally.undersideExit.position - body.position, car.transform.up);
                float angle = Vector3.SignedAngle((reverse ? -1f : 1f) * car.transform.forward, direction, car.transform.up);
                Key motion = reverse ? Key.S : Key.W;
                Key steer = (reverse ? -angle : angle) > 0 ? Key.D : Key.A;
                float speed = body.linearVelocity.magnitude;
                if (!car.GetComponent<SuctionController>().Adhered) break;
                if (Mathf.Abs(angle) > 12f && speed > .13f) Press(steer);
                else if (speed > .18f) Press();
                else if (Mathf.Abs(angle) > 4f) Press(motion, steer);
                else Press(motion);
                yield return new WaitForFixedUpdate();
            }
            Press();
            Assert.That(car.GetComponent<SuctionController>().Adhered, Is.True, $"{dock}, traverse ended at {body.position}");
            Assert.That(route.Stage, Is.EqualTo(WorkshopRoute.Phase.Descent), $"{dock}, exit {body.position}");
        }

        [UnityTest]
        public IEnumerator RetiredWallWorkshopIsAbsent()
        {
            yield return LoadRoomForDriving();
            foreach (string name in new[] { "Bridge release", "Ruler hinge", "Shelf garage", "Wooden ruler" })
                Assert.That(GameObject.Find(name), Is.Null, name);
        }

        [UnityTest]
        public IEnumerator RoomKeepsTheToyTrainWithoutTheRailwayPuzzle()
        {
            yield return LoadRoomForDriving();
            Assert.That(GameObject.Find("Toy train and carriage"), Is.Not.Null);
            Assert.That(Object.FindFirstObjectByType<RoomPuzzle>(), Is.Null);
            Assert.That(GameObject.Find("Evening train station"), Is.Null);
        }

        [UnityTest]
        public IEnumerator ShortFallLandsWhereItDrops()
        {
            var spawn = body.position;
            var drop = spawn + new Vector3(.65f, .15f, 0f);
            body.position = drop;
            yield return WaitTicks(95);
            Assert.That(body.position.x, Is.EqualTo(drop.x).Within(.04f));
            Assert.That(body.position.y, Is.EqualTo(spawn.y).Within(.03f));
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator CrookedLandingSettlesWithoutRepeatedBouncing()
        {
            yield return LoadRoomForDriving();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            yield return WaitTicks(20);
            body.position += Vector3.up * .04f;
            body.rotation = Quaternion.Euler(31f, 12f, 133f);
            body.linearVelocity = new Vector3(.06f, 0f, .28f);
            body.angularVelocity = new Vector3(.8f, .05f, -.65f);
            for (int tick = 0; tick < 75; tick++)
            {
                yield return new WaitForFixedUpdate();
                Assert.That(car.IsRespawning, Is.False);
            }

            float peakSpin = 0f, minHeight = float.PositiveInfinity, maxHeight = float.NegativeInfinity;
            int airborne = 0;
            bool respawned = false;
            for (int tick = 0; tick < 100; tick++)
            {
                yield return new WaitForFixedUpdate();
                peakSpin = Mathf.Max(peakSpin, body.angularVelocity.magnitude);
                minHeight = Mathf.Min(minHeight, body.position.y);
                maxHeight = Mathf.Max(maxHeight, body.position.y);
                if (car.GroundedWheels < 3) airborne++;
                respawned |= car.IsRespawning;
            }
            Debug.Log($"LANDING spin={peakSpin:F4} heightBand={maxHeight - minHeight:F5} lostContactTicks={airborne}");
            Assert.That(respawned, Is.False);
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
            Assert.That(airborne, Is.Zero);
            Assert.That(peakSpin, Is.LessThan(.15f));
            Assert.That(maxHeight - minHeight, Is.LessThan(.008f));
        }

        [UnityTest]
        public IEnumerator DrivesAlongWallWithoutAlternatingPitch()
        {
            body.position = new Vector3(0f, .12f, 6.25f);
            yield return WaitTicks(20);
            yield return HookAndReel("Wall Winch Anchor", 245);
            Press(Key.C);
            yield return WaitTicks(15);
            Press();
            yield return ReleaseHook();
            var suction = car.GetComponent<SuctionController>();
            Assert.That(suction.Adhered, Is.True);
            Press(Key.W);
            yield return WaitTicks(20);
            var start = body.position;
            Vector3 lastTilt = Vector3.ProjectOnPlane(body.angularVelocity, Vector3.back);
            float peakChange = 0f;
            for (int tick = 0; tick < 36; tick++)
            {
                yield return new WaitForFixedUpdate();
                Assert.That(suction.Adhered, Is.True, body.position.ToString());
                var tilt = Vector3.ProjectOnPlane(body.angularVelocity, Vector3.back);
                peakChange = Mathf.Max(peakChange, (tilt - lastTilt).magnitude);
                lastTilt = tilt;
            }
            Debug.Log($"WALL pitchDelta={peakChange:F4} ascent={body.position.y - start.y:F4}");
            Assert.That(body.position.y - start.y, Is.GreaterThan(.18f));
            Assert.That(peakChange, Is.LessThan(.40f), "Подвеска не должна менять направление вращения на каждом такте.");
        }

        [UnityTest]
        public IEnumerator SuctionPreventsDownhillSlipWhileCrossingRoomWall()
        {
            yield return LoadRoomForDriving();
            Object.FindFirstObjectByType<WorkshopRoute>().GrantBattery();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            body.position = new Vector3(-2.35f, .12f, -3.1f);
            body.rotation = Quaternion.Euler(0f, -90f, 0f);
            yield return WaitTicks(25);
            yield return HookAndReel("Left Wall", 265, new Vector3(-3.06f, 1.56f, -3.1f));
            var suction = car.GetComponent<SuctionController>();
            Press(Key.C);
            yield return WaitTicks(15);
            Press();
            yield return ReleaseHook();
            Assert.That(suction.Adhered, Is.True);

            for (int i = 0; i < 150 && Vector3.Dot(body.rotation * Vector3.forward, Vector3.forward) < .995f; i++)
            {
                Press(Key.W, Key.D);
                yield return new WaitForFixedUpdate();
                Assert.That(suction.Adhered, Is.True);
            }
            Assert.That(Vector3.Dot(body.rotation * Vector3.forward, Vector3.forward), Is.GreaterThan(.98f));

            // Isolate side slip from the diagonal commanded while the keyboard steering returns to centre.
            Press();
            for (int tick = 0; tick < 200 && Mathf.Abs(car.SteeringAngle) > .03f; tick++)
                yield return new WaitForFixedUpdate();
            Assert.That(Mathf.Abs(car.SteeringAngle), Is.LessThanOrEqualTo(.03f));
            body.rotation = Quaternion.LookRotation(Vector3.forward, Vector3.right);
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            yield return WaitTicks(12);
            var start = body.position;
            Press(Key.W);
            for (int i = 0; i < 65; i++)
            {
                yield return new WaitForFixedUpdate();
                Assert.That(suction.Adhered, Is.True);
                Assert.That(body.position.y - start.y, Is.InRange(-.015f, .015f));
            }
            float crossingHeight = body.position.y - start.y;
            float travel = body.position.z - start.z;
            Debug.Log($"WALL_CROSS travel={travel:F4} heightChange={crossingHeight:F4} adhesion={suction.Adhered} wheels={car.GroundedWheels}");
            Assert.That(travel, Is.GreaterThan(.42f));
            Assert.That(body.linearVelocity.z, Is.GreaterThan(.30f));
        }

        [UnityTest]
        public IEnumerator CoastsOffALedgeAndLandsWithoutSendingAnImpactCue()
        {
            yield return LoadRoomForDriving();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            var spawn = body.position;
            var ledge = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ledge.name = "Roll-off test platform";
            ledge.transform.position = new Vector3(-1.35f, .30f, -2.15f);
            ledge.transform.localScale = new Vector3(.45f, .60f, .80f);
            body.position = new Vector3(-1.35f, .72f, -2.25f);
            yield return WaitTicks(25);
            Assert.That(car.GroundedWheels, Is.EqualTo(4));

            // Drive up to speed along the platform before crossing the lip.
            body.linearVelocity = Vector3.forward * .85f;
            Press(Key.W);
            for (int tick = 0; tick < 100 && car.GroundedWheels > 0; tick++)
                yield return new WaitForFixedUpdate();
            Assert.That(car.GroundedWheels, Is.Zero, body.position.ToString());
            Press();
            float speedAtEdge = body.linearVelocity.z;
            var departure = body.position;
            Assert.That(speedAtEdge, Is.GreaterThan(.25f));
            Assert.That(Quaternion.Angle(body.rotation, Quaternion.identity), Is.GreaterThan(2f));
            Assert.That(body.linearVelocity.y, Is.LessThan(-.6f));
            var stand = car.GetComponent<StandFeedback>();
            Assert.That(car.IsFalling, Is.True);
            var flightRotation = body.rotation;
            for (int tick = 0; tick < 50 && car.IsFalling; tick++)
            {
                AssertNeutral(stand);
                Assert.That(Quaternion.Angle(body.rotation, flightRotation), Is.LessThan(.1f));
                yield return new WaitForFixedUpdate();
            }
            Assert.That(car.IsFalling, Is.False);
            AssertNeutral(stand);
            yield return WaitTicks(50);
            Assert.That(car.IsRespawning, Is.False);
            Assert.That(body.position.y, Is.EqualTo(spawn.y).Within(.035f));
            Assert.That(body.position.z, Is.GreaterThan(departure.z + .04f));
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator AirborneCarTurnsUprightGraduallyOrHoldsItsLimitedTilt()
        {
            var drop = body.position + new Vector3(.65f, 1.3f, 0f);
            foreach (float roll in new[] { 180f, 179.7f, 180.3f, 100f })
            {
                body.position = drop;
                body.rotation = Quaternion.Euler(0f, 35f, roll);
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = new Vector3(3f, 4f, -5f);
                yield return new WaitForFixedUpdate();
                Assert.That(car.IsFalling, Is.True);
                bool inverted = roll > 170f;
                float tilt = Vector3.Angle(Vector3.up, body.rotation * Vector3.up);
                if (inverted) Assert.That(tilt, Is.GreaterThan(170f));
                else Assert.That(tilt, Is.EqualTo(70f).Within(.05f));
                Assert.That(Vector3.Angle(body.rotation * Vector3.forward, Quaternion.Euler(0f, 35f, 0f) * Vector3.forward),
                    Is.LessThan(.1f));
                bool sawMidFlip = false;
                for (int tick = 0; tick < 40 && car.IsFalling; tick++)
                {
                    Assert.That(car.IsRespawning, Is.False);
                    float currentTilt = Vector3.Angle(Vector3.up, body.rotation * Vector3.up);
                    if (inverted)
                    {
                        Assert.That(currentTilt, Is.InRange(tilt - 16f, tilt + .1f));
                        sawMidFlip |= currentTilt > 45f && currentTilt < 135f;
                    }
                    else Assert.That(currentTilt, Is.EqualTo(70f).Within(.1f));
                    tilt = currentTilt;
                    yield return new WaitForFixedUpdate();
                }
                if (inverted)
                {
                    Assert.That(sawMidFlip, Is.True);
                    Assert.That(tilt, Is.LessThan(10f));
                }
                Assert.That(car.IsFalling, Is.False);
                yield return WaitTicks(75);
                Assert.That(car.IsRespawning, Is.False);
                Assert.That(body.position.x, Is.EqualTo(drop.x).Within(.15f));
                Assert.That(car.GroundedWheels, Is.EqualTo(4), body.position.ToString());
                Assert.That(Vector3.Angle(Vector3.up, body.rotation * Vector3.up), Is.LessThan(5f));
            }
        }

        [UnityTest]
        public IEnumerator AttachedCableCanCatchTheCarAsItDrivesOffALedge()
        {
            yield return LoadRoomForDriving();
            Object.FindFirstObjectByType<WorkshopRoute>().GrantHarpoon();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            var winch = car.GetComponent<WinchController>();
            var ledge = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ledge.transform.position = new Vector3(-1.35f, .30f, -2.15f);
            ledge.transform.localScale = new Vector3(.45f, .60f, .80f);
            var anchor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            anchor.name = "Fall test anchor";
            anchor.transform.position = new Vector3(-1.35f, 1.12f, -1.49f);
            anchor.transform.localScale = Vector3.one * .12f;
            anchor.AddComponent<WinchSurface>();
            body.position = new Vector3(-1.35f, .72f, -2.25f);
            body.rotation = Quaternion.identity;
            yield return WaitTicks(25);

            float height = body.position.y;
            yield return HookAndReel(anchor.name, 0, anchor.transform.position);
            Press(Key.W);
            for (int tick = 0; tick < 100 && car.GroundedWheels != 0; tick++)
            {
                Assert.That(car.IsRespawning, Is.False);
                yield return new WaitForFixedUpdate();
            }
            Press();
            Assert.That(car.GroundedWheels, Is.Zero);
            for (int tick = 0; tick < 120; tick++)
            {
                Assert.That(car.IsRespawning, Is.False);
                yield return new WaitForFixedUpdate();
            }
            Assert.That(winch.Attached && winch.IsTaut, Is.True);
            Assert.That(body.position.y, Is.InRange(.15f, height - .20f), body.position.ToString());
            Assert.That(car.GroundedWheels, Is.Zero);
        }

        [UnityTest]
        public IEnumerator DrivingOffTheWritingDeskLandsOnTheFloor()
        {
            yield return LoadRoomForDriving();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            var stand = car.GetComponent<StandFeedback>();
            var spawn = body.position;
            var desk = GameObject.Find("Writing Desk — Plateau").GetComponent<Collider>().bounds;
            // The southern edge now carries the parcel ramp. Drive off the open edge facing the room.
            float exitZ = desk.min.z + .38f;
            body.position = new Vector3(desk.min.x + .30f, desk.max.y + .16f, exitZ);
            body.rotation = Quaternion.LookRotation(Vector3.left);
            yield return WaitTicks(18);
            Assert.That(car.GroundedWheels, Is.EqualTo(4), body.position.ToString());

            Press(Key.W);
            for (int tick = 0; tick < 140 && !car.IsFalling; tick++)
                yield return new WaitForFixedUpdate();
            Press();
            Assert.That(car.IsFalling, Is.True);
            for (int tick = 0; tick < 75 && car.IsFalling; tick++)
            {
                Assert.That(car.IsRespawning, Is.False);
                AssertNeutral(stand);
                yield return new WaitForFixedUpdate();
            }
            Assert.That(car.IsFalling, Is.False);
            yield return WaitTicks(60);
            Assert.That(body.position.y, Is.EqualTo(spawn.y).Within(.06f));
            Assert.That(body.position.x, Is.LessThan(desk.min.x));
            Assert.That(body.position.z, Is.EqualTo(exitZ).Within(.35f));
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator WinchAndSuctionDockUnderTheRoomCeiling()
        {
            yield return LoadRoomForDriving();
            Object.FindFirstObjectByType<WorkshopRoute>().GrantBattery();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            var suction = car.GetComponent<SuctionController>();
            var profile = GameObject.Find("Parquet Support").GetComponent<SurfaceSystem>().Profile;
            var bench = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bench.transform.position = new Vector3(-.25f, 1.61f, -1.85f);
            bench.transform.localScale = new Vector3(.55f, .08f, .55f);
            bench.AddComponent<SurfaceSystem>().Configure(profile);
            body.position = new Vector3(-.25f, 1.77f, -1.85f);
            body.rotation = Quaternion.identity;
            yield return WaitTicks(25);

            yield return HookAndReel("Ceiling", 0, new Vector3(-.25f, 2.601f, -1.16f));
            Press(Key.C);
            yield return WaitTicks(3);
            Assert.That(suction.IsOn && !suction.Adhered, Is.True);
            yield return ReelUntilWheelContact(suction, Vector3.down);
            yield return ReleaseHook();
            yield return WaitTicks(40);
            Assert.That(suction.Adhered, Is.True);
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
            var beforeDriving = body.position;
            Press(Key.W);
            yield return WaitTicks(35);
            Press();
            Assert.That(Vector3.Distance(beforeDriving, body.position), Is.GreaterThan(.09f));
            Assert.That(suction.Adhered, Is.True);
        }

        [UnityTest]
        public IEnumerator WinchAndSuctionDockOntoTheTopOfAShelf()
        {
            yield return LoadRoomForDriving();
            Object.FindFirstObjectByType<WorkshopRoute>().GrantBattery();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            var suction = car.GetComponent<SuctionController>();
            var profile = GameObject.Find("Parquet Support").GetComponent<SurfaceSystem>().Profile;
            var bench = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bench.transform.position = new Vector3(-.25f, 1.15f, -1.97f);
            bench.transform.localScale = new Vector3(.48f, .08f, .42f);
            bench.AddComponent<SurfaceSystem>().Configure(profile);
            var shelf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shelf.name = "Docking test shelf";
            shelf.transform.position = new Vector3(-.25f, .98f, -1.07f);
            shelf.transform.localScale = new Vector3(.60f, .08f, .86f);
            shelf.AddComponent<SurfaceSystem>().Configure(profile);
            shelf.AddComponent<WinchSurface>();
            body.position = new Vector3(-.25f, 1.31f, -1.86f);
            body.rotation = Quaternion.identity;
            yield return WaitTicks(25);

            yield return HookAndReel(shelf.name, 0, new Vector3(-.25f, 1.02f, -1.42f));
            Press(Key.C);
            yield return WaitTicks(3);
            // Replay an awkward approach with the nose dropped and one side already tipped over.
            body.position = new Vector3(-.25f, 1.46f, -1.28f);
            body.rotation = Quaternion.Euler(42f, 0f, 61f);
            yield return ReelUntilWheelContact(suction, Vector3.up);
            yield return ReleaseHook();
            yield return WaitTicks(30);
            Assert.That(shelf.GetComponent<Collider>().bounds.Contains(body.position - Vector3.up * .14f), Is.True);
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
            Assert.That(car.IsRespawning, Is.False);
        }

        [UnityTest]
        public IEnumerator WinchAndSuctionDockUnderARoomShelf()
        {
            yield return LoadRoomForDriving();
            Object.FindFirstObjectByType<WorkshopRoute>().GrantBattery();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            var suction = car.GetComponent<SuctionController>();
            var profile = GameObject.Find("Parquet Support").GetComponent<SurfaceSystem>().Profile;
            var shelf = FindRoomShelf(new Vector3(3.75f, 1.28f, 3.48f));
            var face = new Vector3(shelf.bounds.center.x - .04f, shelf.bounds.min.y, shelf.bounds.center.z);
            var bench = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bench.transform.position = new Vector3(face.x, .43f, face.z - .54f);
            bench.transform.localScale = new Vector3(.32f, .08f, .38f);
            bench.AddComponent<SurfaceSystem>().Configure(profile);
            body.position = bench.transform.position + Vector3.up * .16f;
            body.rotation = Quaternion.identity;
            yield return WaitTicks(25);

            yield return HookAndReel(shelf.name, 0, face);
            Press(Key.C);
            yield return WaitTicks(3);
            yield return ReelUntilWheelContact(suction, Vector3.down);
            yield return ReleaseHook();
            yield return WaitTicks(30);
            Assert.That(suction.Adhered, Is.True);
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
            Assert.That(face.y - body.position.y, Is.InRange(.065f, .15f));
        }

        [UnityTest]
        public IEnumerator ShortAndLongDropsSettleOnRoomShelfAndDesk()
        {
            var places = new[] { new Vector3(1.4f, 1.06f, -3.2f), new Vector3(2.35f, .79f, 1.25f) };
            foreach (var place in places)
            {
                yield return LoadRoomForDriving();
                car = Object.FindFirstObjectByType<CarController>();
                body = car.GetComponent<Rigidbody>();
                var stand = car.GetComponent<StandFeedback>();
                var surface = place.y > 1f
                    ? FindRoomShelf(place)
                    : GameObject.Find("Writing Desk — Plateau").GetComponent<Collider>();
                var rest = new Vector3(place.x, surface.bounds.max.y + .12f, place.z);

                // Keep both drops over an open part of the shelf, clear of the props above it.
                var dropOrigin = rest + Vector3.up * .66f;
                Assert.That(Physics.BoxCast(dropOrigin, new Vector3(.055f, .02f, .12f), Vector3.down,
                    out var firstObstacle, Quaternion.identity, .8f, 1, QueryTriggerInteraction.Ignore), Is.True);
                Assert.That(firstObstacle.collider, Is.EqualTo(surface), $"Drop path from {dropOrigin}");
                body.position = rest + Vector3.up * .13f;
                body.rotation = Quaternion.identity;
                for (int tick = 0; tick < 50; tick++)
                {
                    Assert.That(car.IsRespawning, Is.False, surface.name);
                    yield return new WaitForFixedUpdate();
                    if (car.IsFalling) AssertNeutral(stand);
                }
                Assert.That(car.GroundedWheels, Is.EqualTo(4), $"{surface.name}: {body.position:F3}");
                Assert.That(Vector3.Distance(rest, body.position), Is.LessThan(.06f), surface.name);

                body.position = rest + Vector3.up * .66f;
                body.rotation = Quaternion.Euler(12f, 0f, -15f);
                yield return new WaitForFixedUpdate();
                Assert.That(car.IsFalling, Is.True);
                for (int tick = 0; tick < 80; tick++)
                {
                    Assert.That(car.IsRespawning, Is.False, surface.name);
                    if (car.IsFalling || car.IsSettlingAfterFall) AssertNeutral(stand);
                    yield return new WaitForFixedUpdate();
                }
                Assert.That(car.GroundedWheels, Is.EqualTo(4), surface.name);
                Assert.That(Vector3.Distance(rest, body.position), Is.LessThan(.09f), surface.name);
            }
        }

        [UnityTest]
        public IEnumerator MovingFallDistinguishesHittingAShelfEdgeFromPassingIt()
        {
            foreach (bool willHitShelf in new[] { true, false })
            {
                yield return LoadRoomForDriving();
                car = Object.FindFirstObjectByType<CarController>();
                body = car.GetComponent<Rigidbody>();
                var stand = car.GetComponent<StandFeedback>();
                var floorRest = body.position.y;
                var shelf = GameObject.CreatePrimitive(PrimitiveType.Cube);
                shelf.transform.position = new Vector3(-1.11f, .96f, -2.15f);
                shelf.transform.localScale = new Vector3(.18f, .08f, .68f);
                body.position = new Vector3(willHitShelf ? -1.74f : -1.44f, 1.68f, -2.15f);
                body.rotation = Quaternion.identity;
                body.linearVelocity = Vector3.right * 1.6f;

                yield return new WaitForFixedUpdate();
                Assert.That(car.IsFalling, Is.True);
                for (int tick = 0; tick < 70 && car.IsFalling; tick++)
                {
                    Assert.That(car.IsRespawning, Is.False);
                    AssertNeutral(stand);
                    yield return new WaitForFixedUpdate();
                }
                Assert.That(car.IsFalling, Is.False);
                var impactHeight = willHitShelf ? Is.InRange(1.0f, 1.22f) : Is.InRange(-.02f, floorRest + .10f);
                Assert.That(body.position.y, impactHeight,
                    $"Will hit shelf: {willHitShelf}, pose {body.position:F3}");
                if (!willHitShelf)
                {
                    yield return WaitTicks(50);
                    Assert.That(body.position.y, Is.EqualTo(floorRest).Within(.035f));
                    Assert.That(car.GroundedWheels, Is.EqualTo(4));
                }
            }
        }

        private IEnumerator ReelUntilWheelContact(SuctionController suction, Vector3 normal)
        {
            bool guided = false;
            Press(Key.X);
            for (int tick = 0; tick < 370; tick++)
            {
                Assert.That(car.IsRespawning, Is.False, $"Tick {tick}, position {body.position:F3}, angle {body.rotation.eulerAngles:F1}");
                guided |= body.isKinematic;
                if (guided && !body.isKinematic && car.GroundedWheels == 4) break;
                yield return new WaitForFixedUpdate();
            }
            Press();
            Assert.That(guided && !body.isKinematic && suction.IsOn, Is.True,
                $"pose {body.position:F3}, up {(body.rotation * Vector3.up):F3}");
            Assert.That(Vector3.Dot(body.rotation * Vector3.up, normal), Is.GreaterThan(.96f));
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
        }

        private static void AssertNeutral(StandFeedback stand)
        {
            Assert.That(stand.SimulatedMotion.Acceleration, Is.EqualTo(Vector3.zero));
            Assert.That(stand.SimulatedMotion.AnglesAndYawRate, Is.EqualTo(Vector3.zero));
            Assert.That(stand.SimulatedForce, Is.Zero);
        }

        private static BoxCollider FindRoomShelf(Vector3 place) =>
            Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None)
                .Where(c => c.name == "Maple Shelf")
                .OrderBy(c => (c.bounds.center - place).sqrMagnitude).First();

        [UnityTest]
        public IEnumerator WinchLiftsCarFromTheFloorTowardAShelfEdge()
        {
            yield return LoadRoomForDriving();
            Object.FindFirstObjectByType<WorkshopRoute>().GrantHarpoon();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            body.position = new Vector3(-.25f, .12f, -2.45f);
            body.rotation = Quaternion.identity;
            var shelf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shelf.name = "Test Shelf Edge";
            shelf.transform.position = new Vector3(-.25f, .85f, -1.30f);
            shelf.transform.localScale = new Vector3(.6f, .09f, .28f);
            shelf.AddComponent<WinchSurface>();
            yield return WaitTicks(25);
            var beforeHook = body.position;
            var beforeRotation = body.rotation;
            yield return HookAndReel(shelf.name, 220, new Vector3(-.25f, .85f, -1.44f), () =>
            {
                Assert.That(Vector3.Distance(beforeHook, body.position), Is.LessThan(.005f));
                Assert.That(Quaternion.Angle(beforeRotation, body.rotation), Is.LessThan(1f));
            });
            Assert.That(body.position.y, Is.GreaterThan(.42f), body.position.ToString());
            Assert.That(car.GroundedWheels, Is.EqualTo(0));
            Assert.That(Vector3.Dot(body.rotation * Vector3.forward, Vector3.up), Is.GreaterThan(.45f));
            yield return WaitTicks(100);
            var restPosition = body.position;
            var restRotation = body.rotation;
            float drift = 0f;
            float wobble = 0f;
            for (int tick = 0; tick < 150; tick++)
            {
                yield return new WaitForFixedUpdate();
                drift = Mathf.Max(drift, Vector3.Distance(restPosition, body.position));
                wobble = Mathf.Max(wobble, Quaternion.Angle(restRotation, body.rotation));
            }
            Debug.Log($"NOOK_WINCH_HANG drift={drift:F4}m wobble={wobble:F2}deg");
            Assert.That(restPosition.y, Is.GreaterThan(.42f));
            Assert.That(drift, Is.LessThan(.02f), $"Drift: {drift:F3} m, wobble: {wobble:F1}°");
            Assert.That(wobble, Is.LessThan(4f));

        }

        [UnityTest]
        public IEnumerator AirborneWinchTurnsTheNoseTowardTheHook()
        {
            body.position = new Vector3(0f, .93f, 6.25f);
            body.linearVelocity = Vector3.zero;
            yield return WaitTicks(2);
            yield return HookAndReel("Wall Winch Anchor", 37);
            Assert.That(Vector3.Dot(body.rotation * Vector3.forward, Vector3.up), Is.GreaterThan(.25f),
                $"Position: {body.position}, orientation: {body.rotation.eulerAngles}");
        }

        [UnityTest]
        public IEnumerator LowWallHookWaitsForAReachableLanding()
        {
            yield return LoadRoomForDriving();
            Object.FindFirstObjectByType<WorkshopRoute>().GrantHarpoon();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            body.position = new Vector3(-2.78f, .12f, -3.1f);
            body.rotation = Quaternion.Euler(0f, -90f, 0f);
            yield return WaitTicks(25);
            yield return HookAndReel("Left Wall", 160, new Vector3(-3.06f, .62f, -3.1f));
            Assert.That(Vector3.Dot(body.rotation * Vector3.up, Vector3.right), Is.GreaterThan(.98f), body.position.ToString());
            Assert.That(body.position.y, Is.GreaterThan(.27f));
            Assert.That(Vector3.Dot(body.rotation * Vector3.forward, Vector3.up), Is.GreaterThan(.98f));
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator WinchPullsTheRadioOffItsShelf()
        {
            yield return LoadRoomForDriving();
            Object.FindFirstObjectByType<WorkshopRoute>().GrantHarpoon();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            var radio = GameObject.Find("Display Radio").GetComponent<Rigidbody>();
            var collider = radio.GetComponent<Collider>();
            var stand = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            stand.position = new Vector3(collider.bounds.center.x, collider.bounds.center.y - .12f, collider.bounds.center.z - .72f);
            stand.localScale = new Vector3(.65f, .06f, .55f);
            body.position = new Vector3(stand.position.x, stand.position.y + .15f, stand.position.z);
            body.rotation = Quaternion.identity;
            yield return WaitTicks(38);
            var start = radio.position;
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
            Assert.That(start.y, Is.GreaterThan(1.4f));

            var winch = car.GetComponent<WinchController>();
            yield return HookAndReel("Display Radio", 62, collider.bounds.center);
            Assert.That(winch.AttachedSurface.attachedRigidbody, Is.SameAs(radio));
            Assert.That(winch.Support, Is.Null);
            Assert.That(radio.position.z, Is.LessThan(start.z - .25f), $"Car {body.position:F3}; radio {radio.position:F3}; start {start:F3}");
            yield return ReleaseHook();
            Assert.That(winch.Attached, Is.False);
            yield return WaitTicks(60);
            Assert.That(radio.position.y, Is.LessThan(start.y - .30f), $"Car {body.position:F3}; radio {radio.position:F3}; start {start:F3}");
        }

        [UnityTest]
        public IEnumerator SurfaceHookRespectsRangeAndPermission()
        {
            yield return LoadRoomForDriving();
            Object.FindFirstObjectByType<WorkshopRoute>().GrantHarpoon();
            car = Object.FindFirstObjectByType<CarController>();
            body = car.GetComponent<Rigidbody>();
            var winch = car.GetComponent<WinchController>();
            var wall = GameObject.Find("Left Wall").GetComponent<WinchSurface>();
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                body.position = new Vector3(-.65f, .12f, -3.1f);
                body.rotation = Quaternion.Euler(0f, -90f, 0f);
                yield return WaitTicks(25);
                yield return ClickHook(mouse);
                Assert.That(winch.Attached, Is.False, "Стена дальше двух метров.");

                winch.UnlimitedLength = true;
                yield return ClickHook(mouse);
                Assert.That(winch.AttachedSurface, Is.EqualTo(wall.GetComponent<Collider>()));
                Assert.That(winch.CableLength, Is.GreaterThan(2f));
                winch.UnlimitedLength = false;
                Assert.That(winch.Attached, Is.False);

                body.position = new Vector3(-2.25f, .12f, -3.1f);
                wall.enabled = false;
                yield return WaitTicks(20);
                yield return ClickHook(mouse);
                Assert.That(winch.Attached, Is.False, "Флаг выключен.");

                wall.enabled = true;
                yield return ClickHook(mouse);
                Assert.That(winch.AttachedSurface, Is.EqualTo(wall.GetComponent<Collider>()));
                for (int tick = 0; tick < 260 && winch.CableLength < 2f; tick++)
                {
                    Press(Key.Z);
                    yield return new WaitForFixedUpdate();
                }
                Assert.That(winch.CableLength, Is.EqualTo(2f).Within(.001f));
                winch.UnlimitedLength = true;
                yield return WaitTicks(30);
                Assert.That(winch.CableLength, Is.GreaterThan(2.15f));
                winch.UnlimitedLength = false;
                Assert.That(winch.Attached, Is.True);
                Assert.That(winch.CableLength, Is.EqualTo(2f).Within(.001f));
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
            }
        }

        private static IEnumerator ClickHook(Mouse mouse)
        {
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return WaitTicks(4);
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            yield return WaitTicks(18);
        }

        private IEnumerator ReleaseHook()
        {
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                yield return WaitTicks(18);
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
            }
        }

        private IEnumerator HookAndReel(string targetName, int reelTicks, Vector3? hitPoint = null, System.Action checkAtRest = null)
        {
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                Vector3 target;
                if (hitPoint.HasValue) target = hitPoint.Value;
                else
                {
                    var anchor = GameObject.Find(targetName).transform;
                    target = (anchor.Find("Painted maple star") ?? anchor).position;
                }
                var local = Quaternion.Inverse(body.rotation) * (target - car.GetComponent<WinchController>().CableOrigin);
                float yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
                float pitch = Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg;
                var aim = car.GetComponent<WinchController>().AimRotation.eulerAngles;
                var delta = new Vector2(Mathf.DeltaAngle(aim.y, yaw), -Mathf.DeltaAngle(aim.x, -pitch));
                InputSystem.QueueStateEvent(mouse, new MouseState { delta = delta / .17f });
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                yield return WaitTicks(4);
                var winch = car.GetComponent<WinchController>();
                Assert.That(hitPoint.HasValue ? winch.AttachedSurface?.name : winch.Anchor?.name,
                    Is.EqualTo(targetName), $"position {body.position}, body yaw {body.rotation.eulerAngles.y:F1}, target yaw {yaw:F1} and pitch {pitch:F1}, view {car.GetComponentInChildren<Camera>().transform.localEulerAngles}");
                if (checkAtRest != null)
                {
                    for (int tick = 0; tick < 20; tick++)
                    {
                        checkAtRest();
                        yield return new WaitForFixedUpdate();
                    }
                }
                for (int tick = 0; tick < reelTicks; tick++)
                {
                    Press(Key.X);
                    yield return new WaitForFixedUpdate();
                }
                Press();
                yield return WaitTicks(25);
                Assert.That(winch.Attached, Is.True);
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
            }
        }

        private void Press(params Key[] keys)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
            InputSystem.Update();
        }
        private static IEnumerator WaitTicks(int count)
        {
            for (var i = 0; i < count; i++) yield return new WaitForFixedUpdate();
        }
    }
}
