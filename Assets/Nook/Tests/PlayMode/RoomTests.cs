// SPEC: §4, §5, §12. Проверка фактических коллизий художественной комнаты.
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Nook.Tests
{
    /// <summary>Проверяет старт и переход на ковёр в полной сцене с мебелью.</summary>
    public sealed class RoomTests
    {
        private Keyboard keyboard;
        private InputSettings.BackgroundBehavior previousBackground;
        private InputSettings.EditorInputBehaviorInPlayMode previousEditor;

        /// <summary>Ввод теста изолирован от физических устройств.</summary>
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            previousBackground=InputSystem.settings.backgroundBehavior;
            previousEditor=InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            keyboard=InputSystem.AddDevice<Keyboard>();
            yield return SceneManager.LoadSceneAsync("NookRoom");
            Object.FindFirstObjectByType<GameMenu>()?.SetScreen(GameMenu.Screen.Playing);
            yield return Ticks(30);
        }

        /// <summary>Возвращает настройки ввода после теста.</summary>
        [TearDown]
        public void TearDown()
        {
            if(keyboard!=null && keyboard.added)InputSystem.RemoveDevice(keyboard);
            InputSystem.settings.backgroundBehavior=previousBackground;
            InputSystem.settings.editorInputBehaviorInPlayMode=previousEditor;
        }

        [UnityTest]
        public IEnumerator PackagedBatteryStaysOnShelfBeyondTheFloorHookRange()
        {
            var route = Object.FindFirstObjectByType<WorkshopRoute>();
            var car = Object.FindFirstObjectByType<CarController>();
            route.Begin(car);
            var parcel = route.parcel;
            var start = parcel.transform.position;
            yield return Ticks(90);
            Assert.That(Vector3.Distance(start, parcel.transform.position), Is.LessThan(.015f));
            foreach (var surface in parcel.GetComponentsInChildren<Collider>())
                Assert.That(surface.bounds.min.y - car.GetComponent<WinchController>().CableOrigin.y,
                    Is.GreaterThan(2f), surface.name);
            route.GrantHarpoon();
            var winch = car.GetComponent<WinchController>();
            foreach (var target in parcel.GetComponentsInChildren<Collider>())
            {
                Vector3 aimPoint = target.bounds.center;
                foreach (var offset in new[] { Vector3.back, Vector3.left, Vector3.right })
                {
                    var origin = aimPoint + offset * .65f;
                    origin.y = winch.CableOrigin.y;
                    winch.ResetForCheckpoint();
                    winch.Step(default, true, origin, Quaternion.LookRotation(aimPoint - origin), Time.fixedDeltaTime);
                    Assert.That(winch.AttachedSurface && winch.AttachedSurface.attachedRigidbody == parcel.GetComponent<Rigidbody>(),
                        Is.False, $"Floor shot from {origin} toward {target.name}");
                }
            }
            Assert.That(route.Stage, Is.EqualTo(WorkshopRoute.Phase.Parcel));
            Assert.That(car.GetComponent<SuctionController>().PowerAvailable, Is.False);
            Assert.That(parcel.Released, Is.False);
            Assert.That(parcel.TryCollect(car), Is.False);
        }

        [UnityTest]
        public IEnumerator UnpoweredCockpitGaugeShowsFivePercentAndBlinksForThreeSeconds()
        {
            var car = Object.FindFirstObjectByType<CarController>();
            var route = Object.FindFirstObjectByType<WorkshopRoute>();
            var suction = car.GetComponent<SuctionController>();
            var gauge = car.transform.Find("Vuena Convertible/NookCarVisual/SuctionGauge_Fill").GetComponent<Renderer>();
            var block = new MaterialPropertyBlock();
            var baseColor = Shader.PropertyToID("_BaseColor");
            route.Begin(car);
            yield return null;
            yield return null;
            gauge.GetPropertyBlock(block);
            var steady = block.GetColor(baseColor);
            Assert.That(gauge.transform.localScale.x, Is.EqualTo(.05f).Within(.001f));
            Assert.That(steady.r, Is.GreaterThan(.5f));
            Assert.That(steady.g, Is.LessThan(.1f));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.C));
            InputSystem.Update();
            yield return Ticks(2);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.Update();
            float start = Time.time;
            int changes = 0;
            bool wasBright = true;
            float lastTransition = 0f;
            while (Time.time - start < 3.35f)
            {
                yield return null;
                gauge.GetPropertyBlock(block);
                var tint = block.GetColor(baseColor);
                bool bright = tint.r > .5f;
                if (bright != wasBright) { changes++; lastTransition = Time.time - start; }
                wasBright = bright;
                Assert.That(gauge.transform.localScale.x, Is.EqualTo(.05f).Within(.001f));
                Assert.That(tint.g, Is.LessThan(.1f));
                Assert.That(suction.IsOn || suction.Adhered, Is.False);
            }
            Assert.That(changes, Is.GreaterThanOrEqualTo(10));
            Assert.That(lastTransition, Is.InRange(2.8f, 3.1f));
            Assert.That(block.GetColor(baseColor), Is.EqualTo(steady));
            Assert.That(suction.Reserve, Is.EqualTo(1f));
        }

        /// <summary>Машина стоит на паркете, не проваливается и не едет без нажатия газа.</summary>
        [UnityTest]
        public IEnumerator FurnishedRoomHasStableSpawn()
        {
            yield return SceneManager.LoadSceneAsync("NookRoom");
            Object.FindFirstObjectByType<GameMenu>().SetScreen(GameMenu.Screen.Playing);
            var car = Object.FindFirstObjectByType<CarController>();
            var body = car.GetComponent<Rigidbody>();
            var start = body.position;
            for (int tick = 0; tick < 20; tick++)
            {
                yield return new WaitForFixedUpdate();
                Assert.That(body.position.y, Is.EqualTo(start.y).Within(.001f), "The spawn must start at ride height.");
            }
            Assert.That(car.GroundedWheels,Is.EqualTo(4));
            Assert.That(body.position.y,Is.InRange(.09f,.14f));
            Assert.That(Vector3.Distance(start,body.position),Is.LessThan(.01f));
            Assert.That(car.CurrentSurface.Kind,Is.EqualTo(SurfaceKind.Smooth));
            car.ReturnToCheckpoint();
            while (car.IsRespawning) yield return new WaitForFixedUpdate();
            for (int tick = 0; tick < 20; tick++)
            {
                yield return new WaitForFixedUpdate();
                Assert.That(body.position.y, Is.EqualTo(start.y).Within(.001f), "The checkpoint must restore ride height.");
            }
        }

        /// <summary>С текущим вводом машина проезжает порог ковра и получает его пористый профиль.</summary>
        [UnityTest]
        public IEnumerator DrivesFromParquetOntoRugWithoutSnagging()
        {
            var car=Object.FindFirstObjectByType<CarController>();var body=car.GetComponent<Rigidbody>();
            var start=body.position;
            bool rugContact=false;
            var tyres = GameObject.Find("Tyres").GetComponent<AudioSource>();
            float woodVolume = 0f;
            for(int i=0;i<300;i++)
            {
                // Эмулируем удержание даже при потере фокуса окна редактора.
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.W));InputSystem.Update();
                yield return new WaitForFixedUpdate();
                rugContact|=car.CurrentSurface!=null && car.CurrentSurface.Kind==SurfaceKind.Porous;
                if (!rugContact) woodVolume = Mathf.Max(woodVolume, tyres.volume);
                Assert.That(body.position.y,Is.InRange(.07f,.2f),"Машина должна оставаться на полу/ковре.");
            }
            Assert.That(body.position.z-start.z,Is.GreaterThan(2.6f),"Мебель и край ковра не должны блокировать стартовый путь.");
            Assert.That(rugContact,Is.True,"Нужен реальный контакт raycast-колёс с ковром.");
            Assert.That(car.CurrentSurface.SuctionAllowed,Is.False);
            Assert.That(woodVolume, Is.InRange(.05f, .098f));
            Assert.That(tyres.isPlaying, Is.False);
            Debug.Log($"NOOK_ROOM_DRIVE_OK distance={body.position.z-start.z:F3}m, rug={rugContact}, height={body.position.y:F3}m");
        }

        /// <summary>Импортированные колёса остаются в арках, катятся вокруг своих осей и поворачиваются передней парой.</summary>
        [UnityTest]
        public IEnumerator BlueCarWheelsRollAndFrontAxleSteers()
        {
            var car=Object.FindFirstObjectByType<CarController>();
            var visual=car.transform.Find("Vuena Convertible/NookCarVisual");
            Assert.That(visual,Is.Not.Null);
            Assert.That(car.transform.Find("Car Body"),Is.Null,"Старый кузов должен быть удалён.");
            var wheels=new Transform[4];var names=new[]{"wheel_FL","wheel_FR","wheel_RL","wheel_RR"};
            foreach(var t in visual.GetComponentsInChildren<Transform>())
                for(int i=0;i<4;i++)if(t.name==names[i])wheels[i]=t;
            var before=wheels[2].localRotation;
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.W));InputSystem.Update();
            yield return Ticks(17);yield return null;
            Assert.That(Quaternion.Angle(before,wheels[2].localRotation),Is.GreaterThan(5),"Заднее колесо должно катиться.");
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.W,Key.D));InputSystem.Update();
            yield return Ticks(35);yield return null;
            Assert.That(Vector3.Angle(wheels[0].right,wheels[2].right),Is.GreaterThan(15),"Передняя ось должна рулиться относительно задней.");
            Assert.That(Vector3.Angle(wheels[2].right,car.transform.right),Is.LessThan(1),"Задняя ось не должна рулиться или переворачиваться.");
            for(int i=0;i<4;i++)
            {
                var p=car.transform.InverseTransformPoint(wheels[i].position);
                Assert.That(Mathf.Abs(p.x),Is.InRange(.045f,.057f),"Колесо должно оставаться у своей арки.");
                Assert.That(p.z,Is.EqualTo(i<2?.07714f:-.07143f).Within(.006f));
            }
        }

        [UnityTest]
        public IEnumerator ConvertibleCockpitRespondsToDrivingAndSuction()
        {
            var car = Object.FindFirstObjectByType<CarController>();
            var route = Object.FindFirstObjectByType<WorkshopRoute>();
            route.Begin(car);
            route.GrantBattery();
            yield return null;
            var model = car.transform.Find("Vuena Convertible/NookCarVisual");
            var wheel = model.Find("SteeringWheel");
            var accelerator = model.Find("Pedal_Accelerator");
            var brake = model.Find("Pedal_Brake");
            var gauge = model.Find("SuctionGauge_Fill");
            var view = car.GetComponentInChildren<Camera>();
            view.aspect = 16f / 9f;
            AssertInView(wheel.GetComponent<Renderer>());
            AssertInView(gauge.GetComponent<Renderer>());
            AssertInView(GameObject.Find("Winch Reticle").GetComponent<Renderer>());
            var initialWheel = wheel.localRotation;
            var initialAccelerator = accelerator.localRotation;
            var initialBrake = brake.localRotation;
            float fullGauge = gauge.localScale.x;
            float initialEyeHeight = car.transform.InverseTransformPoint(view.transform.position).y;
            float initialBodyHeight = model.parent.localPosition.y;

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.D, Key.C));
            InputSystem.Update();
            yield return Ticks(36);
            yield return null;
            AssertWheelAngle(90f);
            Assert.That(Quaternion.Angle(initialAccelerator, accelerator.localRotation), Is.EqualTo(10f).Within(.1f));
            Assert.That(Quaternion.Angle(initialBrake, brake.localRotation), Is.LessThan(.1f));
            Assert.That(car.GetComponent<SuctionController>().IsOn, Is.True);
            Assert.That(gauge.localScale.x, Is.LessThan(fullGauge * .99f));
            float bodyDrop = initialBodyHeight - model.parent.localPosition.y;
            float eyeDrop = initialEyeHeight - car.transform.InverseTransformPoint(view.transform.position).y;
            Assert.That(bodyDrop, Is.EqualTo(.0015f).Within(.0002f));
            Assert.That(eyeDrop, Is.EqualTo(bodyDrop).Within(.0002f));

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.S));
            InputSystem.Update();
            yield return Ticks(2);
            yield return null;
            Assert.That(Quaternion.Angle(initialBrake, brake.localRotation), Is.EqualTo(10f).Within(.1f));
            Assert.That(Quaternion.Angle(initialAccelerator, accelerator.localRotation), Is.LessThan(.1f));

            var winch = car.GetComponent<WinchController>();
            winch.Aim(new Vector2(0f, -400f), true);
            yield return Ticks(15);
            yield return null;
            Assert.That(winch.TryGetAimHit(out var floor) && floor.distance < .30f, Is.True);
            AssertInView(GameObject.Find("Winch Reticle").GetComponent<Renderer>());

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.A));
            InputSystem.Update();
            yield return Ticks(65);
            yield return null;
            AssertWheelAngle(-90f);

            void AssertWheelAngle(float degrees)
            {
                var expected = initialWheel * Quaternion.AngleAxis(degrees, Vector3.up);
                Assert.That(Quaternion.Angle(expected, wheel.localRotation), Is.LessThan(.1f));
            }

            void AssertInView(Renderer part)
            {
                var point = view.WorldToViewportPoint(part.bounds.center);
                Assert.That(part.enabled, Is.True, part.name);
                Assert.That(point.z, Is.GreaterThan(view.nearClipPlane), part.name);
                Assert.That(point.x, Is.InRange(.04f, .96f), part.name);
                Assert.That(point.y, Is.InRange(.04f, .96f), part.name);
            }
        }

        [UnityTest]
        public IEnumerator SuctionLowersBodyTowardEachSupportAndKeepsWheelsInPlace()
        {
            var car = Object.FindFirstObjectByType<CarController>();
            var route = Object.FindFirstObjectByType<WorkshopRoute>();
            route.Begin(car);
            route.GrantBattery();
            yield return null;
            var body = car.GetComponent<Rigidbody>();
            var wheels = car.GetComponent<WheelPhysics>();
            var suction = car.GetComponent<SuctionController>();
            var shell = car.transform.Find("Vuena Convertible");
            var wheel = shell.Find("NookCarVisual/wheel_FL");
            Assert.That(wheel, Is.Not.Null);
            var support = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var surface = support.AddComponent<SurfaceSystem>();
            var profile = ScriptableObject.CreateInstance<SurfaceProfile>();
            surface.Configure(profile);
            var rest = shell.localPosition;
            car.enabled = false;
            body.isKinematic = true;
            var orientations = new[] { 0f, 25f, 90f, 180f };

            try
            {
                foreach (var kind in new[] { SurfaceKind.Smooth, SurfaceKind.Rough, SurfaceKind.Porous })
                foreach (var pitch in orientations)
                {
                    string scenario = $"{kind}, {pitch}°";
                    profile.Configure(kind, 1, .5f, 1, 0, 0);
                    var rotation = Quaternion.Euler(pitch, 0, 0);
                    var up = rotation * Vector3.up;
                    var center = new Vector3(10f, 10f, 10f);
                    support.transform.SetPositionAndRotation(center - up * .1f, rotation);
                    support.transform.localScale = new Vector3(2f, .2f, 2f);
                    body.position = center + up * wheels.RideHeight(body.mass, Physics.gravity.magnitude);
                    body.rotation = rotation;
                    Physics.SyncTransforms();
                    wheels.Sample(body, up);
                    Assert.That(wheels.ContactCount, Is.EqualTo(4), scenario);
                    yield return Ticks(2);
                    var wheelPosition = wheel.position;
                    suction.Step(true, wheels, up, pitch >= 90, Time.fixedDeltaTime);
                    yield return Ticks(12);

                    var displacement = shell.position - car.transform.TransformPoint(rest);
                    float compression = kind == SurfaceKind.Porous ? 0 : .0015f;
                    Assert.That(Vector3.Distance(displacement, -up * compression), Is.LessThan(.0002f), scenario);
                    Assert.That(Vector3.Distance(wheel.position, wheelPosition), Is.LessThan(.0002f), scenario);

                    if (suction.IsOn) suction.Step(true, wheels, up, pitch >= 90, Time.fixedDeltaTime);
                    yield return Ticks(12);
                    Assert.That(Vector3.Distance(shell.localPosition, rest), Is.LessThan(.0002f), scenario);
                }
            }
            finally
            {
                Object.Destroy(support);
                Object.Destroy(profile);
            }
        }

        [UnityTest]
        public IEnumerator BlueCarWheelsStayInArchesOnASlope()
        {
            var car = Object.FindFirstObjectByType<CarController>();
            var body = car.GetComponent<Rigidbody>();
            var model = car.transform.Find("Vuena Convertible/NookCarVisual");
            var wheels = System.Array.FindAll(model.GetComponentsInChildren<Transform>(), t => t.name.StartsWith("wheel_"));
            Assert.That(wheels.Length, Is.EqualTo(4));
            var flat = System.Array.ConvertAll(wheels, wheel => car.transform.InverseTransformPoint(wheel.position));
            CreateTestSlope();
            body.position = new Vector3(-.65f, .17f, -1.81f);
            body.rotation = Quaternion.identity;
            yield return Ticks(15);

            for (int tick = 0; tick < 240 && body.position.z < -1.24f; tick++)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                InputSystem.Update();
                yield return new WaitForFixedUpdate();
                yield return null;
                for (int i = 0; i < wheels.Length; i++)
                {
                    var position = car.transform.InverseTransformPoint(wheels[i].position);
                    Assert.That(position.y - flat[i].y, Is.InRange(-.003f, .0015f), $"{wheels[i].name} at {body.position}");
                    Assert.That(position.x, Is.EqualTo(flat[i].x).Within(.001f));
                    Assert.That(position.z, Is.EqualTo(flat[i].z).Within(.001f));
                }
            }
            Assert.That(body.position.y, Is.GreaterThan(.20f));
        }

        [UnityTest]
        public IEnumerator BlueCarTiltsWithTheSlope()
        {
            var car = Object.FindFirstObjectByType<CarController>();
            var body = car.GetComponent<Rigidbody>();
            var ramp = CreateTestSlope();
            body.position = new Vector3(-.65f, .17f, -1.81f);
            body.rotation = Quaternion.identity;
            yield return Ticks(15);
            for (int tick = 0; tick < 300 && body.position.z < -1.28f; tick++)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                InputSystem.Update();
                yield return new WaitForFixedUpdate();
            }

            Assert.That(body.position.y, Is.GreaterThan(.20f), body.position.ToString());
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.Update();
            yield return Ticks(25);
            Assert.That(car.GroundedWheels, Is.EqualTo(4));
            float pitch = Vector3.Angle(Vector3.up, body.rotation * Vector3.up);
            Debug.Log($"NOOK_RAMP_PITCH body={pitch:F2} ramp={Vector3.Angle(Vector3.up, ramp.up):F2}");
            Assert.That(pitch, Is.GreaterThan(6f));
            Assert.That(Vector3.Angle(body.rotation * Vector3.up, ramp.up), Is.LessThan(2f));
        }

        [UnityTest]
        public IEnumerator CarPushesABallAndMakesItRoll()
        {
            var car = Object.FindFirstObjectByType<CarController>();
            var body = car.GetComponent<Rigidbody>();
            var ball = GameObject.Find("Basketball").GetComponent<Rigidbody>();
            var sphere = ball.GetComponent<SphereCollider>();
            var ahead = body.position + body.rotation * Vector3.forward * .50f;
            ball.position += Vector3.ProjectOnPlane(ahead - sphere.bounds.center, Vector3.up);
            ball.linearVelocity = ball.angularVelocity = Vector3.zero;
            yield return Ticks(35);
            var start = sphere.bounds.center;
            float spin = 0f;
            for (int i = 0; i < 130 && sphere.bounds.center.z < start.z + .35f; i++)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                InputSystem.Update();
                yield return new WaitForFixedUpdate();
                spin = Mathf.Max(spin, ball.angularVelocity.magnitude);
            }
            Assert.That(sphere.bounds.center.z, Is.GreaterThan(start.z + .28f), $"Car {body.position}, ball {sphere.bounds.center}");
            Assert.That(spin, Is.GreaterThan(.75f));
        }

        [UnityTest]
        public IEnumerator PauseMenuReturnsToTheLastCrossedCheckpoint()
        {
            var car = Object.FindFirstObjectByType<CarController>();
            var menu = car.GetComponent<GameMenu>() ?? car.gameObject.AddComponent<GameMenu>();
            var body = car.GetComponent<Rigidbody>();
            var checkpoint = new GameObject("Checkpoint for test", typeof(BoxCollider), typeof(Checkpoint));
            try
            {
                menu.SetScreen(GameMenu.Screen.Playing);
                var pose = new Pose(body.position + Vector3.right * .65f, Quaternion.Euler(0f, 60f, 0f));
                checkpoint.transform.SetPositionAndRotation(pose.position, pose.rotation);
                checkpoint.GetComponent<BoxCollider>().isTrigger = true;
                body.position = pose.position;
                yield return Ticks(3);
                body.position += Vector3.forward * .65f;
                yield return Ticks(12);
                Assert.That(Vector3.Distance(body.position, pose.position), Is.GreaterThan(.5f));

                menu.SetScreen(GameMenu.Screen.Paused);
                Click("Вернуться к чекпоинту");
                Assert.That(menu.CurrentScreen, Is.EqualTo(GameMenu.Screen.Playing));
                Assert.That(car.IsRespawning, Is.True);
                yield return Ticks(40);
                Assert.That(car.IsRespawning, Is.False);
                Assert.That(Vector3.Distance(body.position, pose.position), Is.LessThan(.05f));
                Assert.That(Quaternion.Angle(body.rotation, pose.rotation), Is.LessThan(3f));
            }
            finally
            {
                Object.Destroy(checkpoint);
                if (menu) menu.SetScreen(GameMenu.Screen.Playing);
            }
        }

        [UnityTest]
        public IEnumerator DebugMenuRequiresTheFullShortcutAndCanRestoreTheSpawn()
        {
            var car = Object.FindFirstObjectByType<CarController>();
            var menu = car.GetComponent<GameMenu>() ?? car.gameObject.AddComponent<GameMenu>();
            var body = car.GetComponent<Rigidbody>();
            var camera = car.GetComponentInChildren<Camera>();
            var cockpit = camera.transform.localPosition;
            var spawn = body.position;
            var winch = car.GetComponent<WinchController>();
            var suction = car.GetComponent<SuctionController>();

            try
            {
                menu.SetScreen(GameMenu.Screen.Title);
                Click("Играть");
                var input = car.GetComponent<InputMapper>();
                float deadline = Time.realtimeSinceStartup + 5f;
                while (input.Suspended && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(input.Suspended, Is.False, "Wait until the title transition releases gameplay input.");
                spawn = body.position;
                Assert.That(car.UseChaseCamera || winch.UnlimitedLength || suction.UnlimitedReserve, Is.False);
                Press(Key.V);
                yield return null;
                Assert.That(Vector3.Distance(camera.transform.localPosition, cockpit), Is.LessThan(.001f));
                Press(Key.LeftCtrl, Key.LeftAlt, Key.D);
                yield return null;
                Assert.That(menu.CurrentScreen, Is.EqualTo(GameMenu.Screen.Playing));

                yield return OpenDebugMenu();
                Assert.That(Time.timeScale, Is.Zero);
                Click("Безлимитная присоска binding");
                Click("Трос без ограничения длины binding");
                Click("Камера снаружи (монитор) binding");
                Click("Закрыть");
                Assert.That(menu.CurrentScreen, Is.EqualTo(GameMenu.Screen.Playing));
                Assert.That(winch.UnlimitedLength && suction.UnlimitedReserve, Is.True);

                body.position = spawn + Vector3.up * .45f;
                yield return Ticks(45);
                Assert.That(body.position.x, Is.EqualTo(spawn.x).Within(.04f));
                var chase = car.transform.InverseTransformPoint(camera.transform.position);
                Assert.That(chase.z, Is.LessThan(-.45f));
                Assert.That(chase.y, Is.GreaterThan(.20f));

                yield return OpenDebugMenu();
                Click("Камера снаружи (монитор) binding");
                Click("К чекпоинту");
                yield return Ticks(40);
                Assert.That(Vector3.Distance(camera.transform.localPosition, cockpit), Is.LessThan(.001f));
                Assert.That(Vector3.Distance(body.position, spawn), Is.LessThan(.04f));
            }
            finally
            {
                if (menu) menu.SetScreen(GameMenu.Screen.Playing);
            }

            IEnumerator OpenDebugMenu()
            {
                Press();
                yield return null;
                Press(Key.LeftCtrl, Key.LeftAlt, Key.LeftShift, Key.D);
                yield return null;
                yield return null;
                Assert.That(menu.CurrentScreen, Is.EqualTo(GameMenu.Screen.DebugTools));
            }

            void Press(params Key[] keys)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
                InputSystem.Update();
            }
        }

        private static void Click(string name)
        {
            var button = GameObject.Find(name)?.GetComponent<Button>();
            Assert.That(button, Is.Not.Null, name);
            button.onClick.Invoke();
        }

        private static Transform CreateTestSlope()
        {
            var ramp = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            ramp.position = new Vector3(-.65f, .116f, -1.30f);
            ramp.rotation = Quaternion.Euler(-10f, 0f, 0f);
            ramp.localScale = new Vector3(.38f, .02f, 1.4f);
            return ramp;
        }

        private static IEnumerator Ticks(int count){for(int i=0;i<count;i++)yield return new WaitForFixedUpdate();}
    }
}
