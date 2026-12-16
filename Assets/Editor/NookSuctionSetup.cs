using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Nook.Editor
{
    public static class NookSuctionSetup
    {
        [MenuItem("Nook/Setup/6. Install Suction")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Остановите Play Mode.");

            var previous = SceneManager.GetActiveScene();
            foreach (string path in new[] { NookDrivingSetup.DrivingScenePath, NookRoomBuilder.ScenePath })
            {
                var scene = SceneManager.GetSceneByPath(path);
                bool opened = !scene.isLoaded;
                if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                SceneManager.SetActiveScene(scene);
                try
                {
                    var car = Array.Find(scene.GetRootGameObjects(), root => root.GetComponent<CarController>());
                    if (car.GetComponent<SuctionController>()) continue;
                    AddGauge(car, path == NookRoomBuilder.ScenePath);
                    if (path == NookDrivingSetup.DrivingScenePath) AddPracticeSurfaces(scene);
                    EditorSceneManager.SaveScene(scene);
                }
                finally
                {
                    if (opened) EditorSceneManager.CloseScene(scene, true);
                    if (previous.isLoaded) SceneManager.SetActiveScene(previous);
                }
            }
        }

        private static void AddGauge(GameObject car, bool room)
        {
            var camera = car.GetComponentInChildren<Camera>().transform;
            var meter = new GameObject("Vacuum Gauge");
            meter.layer = 2;
            meter.transform.SetParent(car.transform, false);
            meter.transform.SetPositionAndRotation(camera.position + camera.forward * .12f
                - camera.up * (room ? .023f : .052f) + camera.right * (room ? .066f : .037f), camera.rotation);
            AddBar(meter.transform, "Gauge Housing", Vector3.zero, new Vector3(.035f, .008f, .005f), "Cable");
            var fill = AddBar(meter.transform, "Vacuum Reserve", Vector3.back * .003f, new Vector3(.031f, .005f, .002f), "Hook metal");
            var audio = meter.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.volume = .3f;
            car.AddComponent<SuctionController>().Configure(fill, audio);
        }

        private static Renderer AddBar(Transform parent, string name, Vector3 position, Vector3 scale, string material)
        {
            var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.name = name;
            bar.layer = 2;
            bar.transform.SetParent(parent, false);
            bar.transform.localPosition = position;
            bar.transform.localScale = scale;
            UnityEngine.Object.DestroyImmediate(bar.GetComponent<Collider>());
            var renderer = bar.GetComponent<Renderer>();
            renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Nook/Art/Winch/{material}.mat");
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return renderer;
        }

        private static void AddPracticeSurfaces(Scene scene)
        {
            var smooth = AssetDatabase.LoadAssetAtPath<SurfaceProfile>("Assets/Nook/Surfaces/Smooth.asset");
            foreach (var root in scene.GetRootGameObjects())
            foreach (var node in root.GetComponentsInChildren<Transform>(true))
            {
                if (node.name != "Wall Front" && node.name != "Ceiling") continue;
                var surface = node.GetComponent<SurfaceSystem>();
                if (!surface) surface = node.gameObject.AddComponent<SurfaceSystem>();
                surface.Configure(smooth);
            }

            var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            panel.name = "Porous Suction Test Panel";
            panel.transform.position = new Vector3(1.8f, 1.35f, 7.46f);
            panel.transform.localScale = new Vector3(.95f, 1.4f, .08f);
            panel.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Nook/Materials/PorousFloor.mat");
            panel.AddComponent<SurfaceSystem>().Configure(AssetDatabase.LoadAssetAtPath<SurfaceProfile>("Assets/Nook/Surfaces/Porous.asset"));
        }
    }
}
