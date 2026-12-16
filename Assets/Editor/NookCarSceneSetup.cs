// Ответственность: замена технического макета на выбранную синюю модель без второго контроллера физики.
using System;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Nook.Editor
{
    /// <summary>Подключает внешний вид Vuena к существующей машине Nook.</summary>
    public static class NookCarSceneSetup
    {
        /// <summary>Заменяет макет только в открытой сцене комнаты и сохраняет результат.</summary>
        [MenuItem("Nook/Room/Install Blue Car")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Остановите Play Mode.");
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (scene.path != NookRoomBuilder.ScenePath) throw new InvalidOperationException("Откройте NookRoom перед заменой машины.");
            var car = Object.FindFirstObjectByType<CarController>();
            Apply(car);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("NOOK_BLUE_CAR_INSTALLED: заменены кузов и четыре колеса, сохранены управление и Rigidbody.");
        }

        /// <summary>Подключает модель при сборке комнаты; сохранением сцены управляет вызывающая сторона.</summary>
        public static void Apply(CarController car)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(NookCarImport.BluePath);
            if (!source || !car) throw new InvalidOperationException("Нет подготовленной синей машинки или контроллера.");
            foreach (var t in car.transform.Cast<Transform>().ToArray())
                if (t.name == "Car Body" || t.name == "Visual Wheel" || t.name == "Vuena Blue Car") Object.DestroyImmediate(t.gameObject);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(source);
            model.name = "Vuena Blue Car"; model.transform.SetParent(car.transform, false);
            // Высота покоя существующей подвески: restLength + radius - mg/(4k) ≈ 0.1135 м.
            model.transform.localPosition = new Vector3(0f, -.1135f, 0f);
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;
            var names = new[] { "wheel_FL", "wheel_FR", "wheel_RL", "wheel_RR" };
            var wheels = names.Select(name => model.GetComponentsInChildren<Transform>().Single(t => t.name == name)).ToArray();
            var mounts = wheels.Select(w => { var p = car.transform.InverseTransformPoint(w.position); return new Vector3(p.x, 0f, p.z); }).ToArray();
            var radii = wheels.Select(w => w.GetComponent<MeshRenderer>().bounds.size.y * .5f).ToArray();
            car.GetComponent<WheelPhysics>().ConfigureImportedVisuals(wheels, mounts, radii);
            var collider = car.GetComponent<BoxCollider>();
            collider.center = new Vector3(0f, -.05f, 0f); collider.size = new Vector3(.12f, .055f, .23f);
            var origin = car.GetComponentInChildren<XROrigin>();
            // У модели нет салона: точка обзора перед непрозрачным стеклом, немного выше капота.
            origin.transform.localPosition = new Vector3(0f, -.13f, .035f);
            EditorUtility.SetDirty(car.GetComponent<WheelPhysics>());
        }
    }
}
