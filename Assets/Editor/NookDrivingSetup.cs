// Ответственность: воспроизводимая сборка серой комнаты и машинки M1.
// SPEC: §3.1, §4, §5, §15 M1
using System;
using System.Collections.Generic;
using System.IO;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Nook.Editor
{
    /// <summary>Создаёт сцену проверки движения по трём поверхностям.</summary>
    public static class NookDrivingSetup
    {
        /// <summary>Путь сцены M1.</summary>
        public const string DrivingScenePath = "Assets/Scenes/NookDriving.unity";
        private const string InputPath = "Assets/Nook/Input/NookControls.inputactions";

        /// <summary>Сохраняет контрольные изображения комнаты и камеры кабины без VR.</summary>
        [MenuItem("Nook/Validation/Capture Driving Preview")]
        public static void CapturePreview()
        {
            EditorSceneManager.OpenScene(DrivingScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory("docs/reports/evidence");
            var preview = new GameObject("Temporary Preview Camera").AddComponent<Camera>();
            preview.transform.position = new Vector3(0.6f, 0.55f, -4.3f);
            preview.transform.LookAt(new Vector3(0f, 0.1f, -3.4f));
            preview.fieldOfView = 65f; preview.nearClipPlane = 0.01f;
            Capture(preview, "docs/reports/evidence/M1-overview.png");
            UnityEngine.Object.DestroyImmediate(preview.gameObject);
            Capture(UnityEngine.Object.FindFirstObjectByType<XROrigin>().Camera, "docs/reports/evidence/M1-cockpit.png");
            Debug.Log("Nook M1: контрольные изображения сохранены; они не являются VR-проверкой.");
        }

        private static void Capture(Camera camera, string path)
        {
            var target = new RenderTexture(1280, 720, 24);
            var previous = RenderTexture.active;
            var previousTarget = camera.targetTexture;
            camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
            camera.targetTexture = previousTarget; RenderTexture.active = previous;
            target.Release(); UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(image);
        }

        /// <summary>Создаёт InputActionAsset с взаимоисключающими картами Debug и Stand.</summary>
        [MenuItem("Nook/Setup/3. Create Driving Input")]
        public static void CreateInput()
        {
            if (File.Exists(InputPath)) return;
            Directory.CreateDirectory("Assets/Nook/Input");
            var asset = ScriptableObject.CreateInstance<InputActionAsset>();
            var debug = new InputActionMap("Debug");
            var stand = new InputActionMap("Stand");
            var names = new[] { "Steer", "Throttle", "Brake", "WinchAim", "WinchFireOrReturn", "WinchRetract", "WinchPayOut", "SuctionToggle" };
            foreach (var name in names)
            {
                var type = name == "WinchAim" || name == "Steer" || name == "Throttle" || name == "Brake" ? InputActionType.Value : InputActionType.Button;
                var control = name == "WinchAim" ? "Vector2" : type == InputActionType.Button ? "Button" : "Axis";
                debug.AddAction(name, type, expectedControlLayout: control);
                stand.AddAction(name, type, expectedControlLayout: control).AddBinding("");
            }
            debug.FindAction("Steer").AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/a").With("Positive", "<Keyboard>/d");
            debug.FindAction("Throttle").AddBinding("<Keyboard>/w");
            debug.FindAction("Brake").AddBinding("<Keyboard>/s");
            debug.FindAction("WinchAim").AddBinding("<Mouse>/delta");
            debug.FindAction("WinchFireOrReturn").AddBinding("<Mouse>/leftButton");
            debug.FindAction("WinchRetract").AddBinding("<Keyboard>/x");
            debug.FindAction("WinchPayOut").AddBinding("<Keyboard>/z");
            debug.FindAction("SuctionToggle").AddBinding("<Keyboard>/c");
            debug.AddAction("SupportTransition", InputActionType.Button, "<Keyboard>/g", expectedControlLayout: "Button");
            asset.AddActionMap(debug); asset.AddActionMap(stand);
            File.WriteAllText(InputPath, asset.ToJson());
            UnityEngine.Object.DestroyImmediate(asset);
            AssetDatabase.Refresh();
        }

        /// <summary>Собирает машину на raycast-колёсах, три профиля и XR-камеру из smoke-сцены.</summary>
        [MenuItem("Nook/Setup/4. Create Driving Scene")]
        public static void CreateScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Остановите Play Mode.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            CreateInput();
            var scene = EditorSceneManager.OpenScene(NookProjectSetup.SmokeScenePath, OpenSceneMode.Single);
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == "Smoke Floor" || root.name == "Orientation Marker") UnityEngine.Object.DestroyImmediate(root);

            var car = new GameObject("Nook Car");
            car.SetActive(false); car.layer = 2;
            car.transform.position = new Vector3(0f, .11346f, -3.8f);
            var body = car.AddComponent<Rigidbody>();
            body.mass = 1.2f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearDamping = 0.05f; body.angularDamping = 0.5f;
            var collider = car.AddComponent<BoxCollider>(); collider.size = new Vector3(0.16f, 0.06f, 0.26f);
            var mapper = car.AddComponent<InputMapper>();
            mapper.Configure(AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputPath));
            var wheels = car.AddComponent<WheelPhysics>();
            var controller = car.AddComponent<CarController>(); controller.Configure(mapper);
            var chassis = Block("Car Body", Vector3.zero, new Vector3(0.16f, 0.06f, 0.26f), new Color(0.5f, 0.55f, 0.6f));
            UnityEngine.Object.DestroyImmediate(chassis.GetComponent<Collider>());
            chassis.transform.SetParent(car.transform, false); chassis.layer = 2;
            var visuals = new List<Transform>();
            foreach (var position in new[] { new Vector3(-0.085f, -0.08f, 0.105f), new Vector3(0.085f, -0.08f, 0.105f), new Vector3(-0.085f, -0.08f, -0.105f), new Vector3(0.085f, -0.08f, -0.105f) })
            {
                var wheel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                wheel.name = "Visual Wheel"; wheel.layer = 2;
                UnityEngine.Object.DestroyImmediate(wheel.GetComponent<Collider>());
                wheel.transform.SetParent(car.transform, false); wheel.transform.localPosition = position;
                wheel.transform.localScale = new Vector3(0.06f, 0.012f, 0.06f);
                wheel.transform.localRotation = Quaternion.Euler(0, 0, 90);
                visuals.Add(wheel.transform);
            }
            wheels.ConfigureVisuals(visuals.ToArray());
            var origin = UnityEngine.Object.FindFirstObjectByType<XROrigin>();
            origin.transform.SetParent(car.transform, false);
            origin.CameraYOffset = 0.10f; origin.Camera.nearClipPlane = 0.01f;
            // Без XR-subsystem XROrigin не применяет CameraYOffset автоматически.
            origin.CameraFloorOffsetObject.transform.localPosition = new Vector3(0f, 0.10f, 0f);
            car.SetActive(true);

            MakeSurface("Smooth", SurfaceKind.Smooth, -2.5f, 1.1f, 0.25f, 1f, 1f, 0.01f, new Color(0.7f, 0.71f, 0.72f));
            MakeSurface("Rough", SurfaceKind.Rough, 1.5f, 0.85f, 0.8f, 0.8f, 8f, 0.04f, new Color(0.53f, 0.54f, 0.55f));
            MakeSurface("Porous", SurfaceKind.Porous, 5.5f, 0.65f, 1.8f, 0.5f, 18f, 0.06f, new Color(0.35f, 0.36f, 0.37f));
            Block("Wall Left", new Vector3(-3.1f, 1.5f, 1.5f), new Vector3(0.2f, 3f, 12.4f), Color.gray);
            Block("Wall Right", new Vector3(3.1f, 1.5f, 1.5f), new Vector3(0.2f, 3f, 12.4f), Color.gray);
            Block("Wall Back", new Vector3(0f, 1.5f, -4.6f), new Vector3(6f, 3f, 0.2f), Color.gray);
            Block("Wall Front", new Vector3(0f, 1.5f, 7.6f), new Vector3(6f, 3f, 0.2f), Color.gray);
            Block("Ceiling", new Vector3(0f, 3.1f, 1.5f), new Vector3(6.4f, 0.2f, 12.4f), Color.gray);
            EditorSceneManager.SaveScene(scene, DrivingScenePath);
            EditorBuildSettings.scenes = new[] {
                new EditorBuildSettingsScene(DrivingScenePath, true),
                new EditorBuildSettingsScene(NookProjectSetup.SmokeScenePath, true)
            };
            AssetDatabase.SaveAssets();
            Debug.Log("Nook M1: серая комната и машинка созданы. Stand ожидает подтверждённых HID-привязок.");
        }

        private static void MakeSurface(string name, SurfaceKind kind, float z, float grip, float drag, float speed, float frequency, float amplitude, Color color)
        {
            Directory.CreateDirectory("Assets/Nook/Surfaces"); AssetDatabase.Refresh();
            var path = "Assets/Nook/Surfaces/" + name + ".asset";
            var profile = AssetDatabase.LoadAssetAtPath<SurfaceProfile>(path);
            if (profile == null) { profile = ScriptableObject.CreateInstance<SurfaceProfile>(); AssetDatabase.CreateAsset(profile, path); }
            profile.Configure(kind, grip, drag, speed, frequency, amplitude); EditorUtility.SetDirty(profile);
            var go = Block(name + " Floor", new Vector3(0f, -0.1f, z), new Vector3(6f, 0.2f, 4f), color);
            go.AddComponent<SurfaceSystem>().Configure(profile);
            var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var list = tags.FindProperty("tags"); var found = false;
            for (var i = 0; i < list.arraySize; i++) if (list.GetArrayElementAtIndex(i).stringValue == name) found = true;
            if (!found) { list.InsertArrayElementAtIndex(list.arraySize); list.GetArrayElementAtIndex(list.arraySize - 1).stringValue = name; tags.ApplyModifiedProperties(); }
            go.tag = name;
        }

        private static GameObject Block(string name, Vector3 position, Vector3 scale, Color color)
        {
            Directory.CreateDirectory("Assets/Nook/Materials"); AssetDatabase.Refresh();
            var path = "Assets/Nook/Materials/" + name.Replace(" ", "") + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(material, path); }
            material.SetColor("_BaseColor", color); EditorUtility.SetDirty(material);
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name; go.transform.position = position; go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }
    }
}
