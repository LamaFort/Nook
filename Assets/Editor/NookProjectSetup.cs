// Ответственность: воспроизводимая подготовка XR-окружения и smoke-сцены.
// SPEC: §1.1, §15 M0
using System;
using System.IO;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.PackageManager.UI;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace Nook.Editor
{
    /// <summary>Подготавливает зависимости и минимальную сцену для проверки XR без геймплея.</summary>
    public static class NookProjectSetup
    {
        private const string ToolkitVersion = "3.7.0";
        private const string StarterRoot = "Assets/Samples/XR Interaction Toolkit/" + ToolkitVersion + "/Starter Assets";
        /// <summary>Путь к минимальной сцене проверки окружения.</summary>
        public const string SmokeScenePath = "Assets/Scenes/NookXRSmoke.unity";

        /// <summary>Импортирует официальные Starter Assets; запускается отдельно до сборки сцены.</summary>
        [MenuItem("Nook/Setup/1. Import XR Starter Assets")]
        public static void ImportStarterAssets()
        {
            var sample = Sample.FindByPackage("com.unity.xr.interaction.toolkit", ToolkitVersion)
                .Single(x => x.displayName == "Starter Assets");
            if (!sample.isImported && !sample.Import(Sample.ImportOptions.HideImportWindow))
                throw new InvalidOperationException("Не удалось импортировать Starter Assets.");
            Debug.Log("Nook M0: Starter Assets импортированы.");
        }

        /// <summary>Настраивает OpenXR для PC VR и создаёт отдельную минимальную сцену.</summary>
        [MenuItem("Nook/Setup/2. Create XR Smoke Scene")]
        public static void CreateSmokeScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Остановите Play Mode перед настройкой сцены.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            ConfigureXR();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StarterRoot + "/Prefabs/XR Origin (XR Rig).prefab");
            if (prefab == null) throw new InvalidOperationException("Сначала импортируйте Starter Assets.");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            rig.name = "XR Origin (VR)";
            rig.transform.position = Vector3.zero;
            // В Nook игрок сидит в кабине. Свободное перемещение из samples отключено.
            var locomotion = rig.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "Locomotion");
            if (locomotion != null) locomotion.gameObject.SetActive(false);
            foreach (var child in rig.GetComponentsInChildren<Transform>(true))
                if (child.name == "Left Controller" || child.name == "Right Controller") child.gameObject.SetActive(false);
            var origin = rig.GetComponent<XROrigin>();
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;
            origin.CameraYOffset = 1.1f;
            origin.Camera.nearClipPlane = 0.02f;
            origin.Camera.farClipPlane = 100f;
            origin.Camera.clearFlags = CameraClearFlags.SolidColor;
            origin.Camera.backgroundColor = new Color(0.19f, 0.23f, 0.28f);

            var manager = new GameObject("XR Interaction Manager");
            manager.AddComponent<XRInteractionManager>();
            var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(StarterRoot + "/XRI Default Input Actions.inputactions");
            if (actions == null) throw new InvalidOperationException("Не найден XR InputActionAsset.");
            var input = rig.GetComponent<InputActionManager>() ?? rig.AddComponent<InputActionManager>();
            input.actionAssets = new System.Collections.Generic.List<InputActionAsset> { actions };

            CreateBlock("Smoke Floor", new Vector3(0, -0.1f, 0), new Vector3(8, 0.2f, 8), new Color(0.65f, 0.61f, 0.54f));
            CreateBlock("Orientation Marker", new Vector3(0, 0.5f, 2), new Vector3(0.5f, 1f, 0.5f), new Color(0.55f, 0.7f, 0.65f));
            var light = new GameObject("Smoke Key Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.5f;
            light.color = new Color(1f, 0.91f, 0.8f);
            light.transform.rotation = Quaternion.Euler(40f, -25f, 0f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.4f, 0.4f, 0.4f);
            if (!EditorSceneManager.SaveScene(scene, SmokeScenePath))
                throw new InvalidOperationException("Не удалось сохранить smoke-сцену.");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(SmokeScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("Nook M0: XR smoke-сцена создана; PC VR и системный runtime требуют Windows-проверки.");
        }

        private static void ConfigureXR()
        {
            Directory.CreateDirectory("Assets/XR/Settings");
            AssetDatabase.Refresh();
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.settingsKey, out XRGeneralSettingsPerBuildTarget settings))
            {
                settings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(settings, "Assets/XR/Settings/XRGeneralSettingsPerBuildTarget.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.settingsKey, settings, true);
            }
            if (!settings.HasManagerSettingsForBuildTarget(BuildTargetGroup.Standalone))
                settings.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Standalone);
            var general = settings.SettingsForBuildTarget(BuildTargetGroup.Standalone);
            if (!XRPackageMetadataStore.AssignLoader(general.Manager, "UnityEngine.XR.OpenXR.OpenXRLoader", BuildTargetGroup.Standalone))
                throw new InvalidOperationException("Не удалось назначить OpenXR loader.");
            general.InitManagerOnStart = true;
            var openXR = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Standalone);
            if (openXR == null) throw new InvalidOperationException("Отсутствуют OpenXR settings.");
            var touch = openXR.GetFeature<OculusTouchControllerProfile>();
            if (touch != null) { touch.enabled = true; EditorUtility.SetDirty(touch); }
            EditorUtility.SetDirty(general);
            EditorUtility.SetDirty(settings);
            EditorUtility.SetDirty(openXR);
            PlayerSettings.colorSpace = ColorSpace.Linear;
            AssetDatabase.SaveAssets();
        }

        private static void CreateBlock(string name, Vector3 position, Vector3 scale, Color color)
        {
            Directory.CreateDirectory("Assets/Nook/Materials");
            AssetDatabase.Refresh();
            var path = "Assets/Nook/Materials/" + name.Replace(" ", "") + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = name;
            block.transform.SetPositionAndRotation(position, Quaternion.identity);
            block.transform.localScale = scale;
            block.GetComponent<Renderer>().sharedMaterial = material;
        }
    }
}
