using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Nook.Editor
{
    internal static class NookRoomPropsSetup
    {
        private const string MaterialPath = "Assets/Nook/Surfaces/Loose Props.physicMaterial";
        private static readonly HashSet<string> LooseObjects = new(StringComparer.Ordinal)
        {
            "Basketball", "Favourite Unicorn", "Wooden Toy Airplane", "Colour Cube", "Wooden Play Block",
            "Toy Box — Future Movable Step", "School Backpack", "Open Sketchbook", "Pencil Pot", "Coloured Pencils",
            "Window Plant", "Bedside Lamp", "Little Champion Trophy", "Cubby Robot", "Cubby Books",
            "Bear on Lower Shelf", "Display Rocket", "Display Penguin", "Bedside Display Books",
            "Bedside Display Plant", "Display Drum", "Display Radio", "Display Toy Camera", "Display Keepsake Box"
        };

        [MenuItem("Nook/Room/Make Loose Objects Movable")]
        public static void Install()
        {
            if (Application.isBatchMode) EditorSceneManager.OpenScene(NookRoomBuilder.ScenePath);
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (scene.path != NookRoomBuilder.ScenePath || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Откройте NookRoom вне Play Mode.");

            int layer = LayerMask.NameToLayer("LooseProps");
            if (layer < 0) throw new InvalidOperationException("Не найден слой LooseProps.");
            var material = LoadMaterial();
            var props = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>())
                .Where(IsLoose).ToArray();
            foreach (var prop in props)
                if (!prop.GetComponent<Rigidbody>()) Configure(prop, layer, material);

            var lamp = props.FirstOrDefault(prop => prop.name == "Bedside Lamp");
            var glow = GameObject.Find("Bedside Glow");
            if (lamp && glow && glow.transform.parent != lamp) Undo.SetTransformParent(glow.transform, lamp, "Attach bedside glow");

            EditorSceneManager.MarkSceneDirty(scene);
            NookRoomBuilder.Validate();
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Не удалось сохранить комнату.");
            Debug.Log($"NOOK_LOOSE_PROPS_READY {props.Length}");
        }

        private static bool IsLoose(Transform item) => LooseObjects.Contains(item.name) ||
            item.name.StartsWith("Tall Bookcase — Vertical Route Books ", StringComparison.Ordinal) ||
            item.name.StartsWith("Narrow Bookcase Books ", StringComparison.Ordinal);

        private static PhysicsMaterial LoadMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(MaterialPath);
            if (material) return material;
            material = new PhysicsMaterial("Loose Props")
            {
                dynamicFriction = .32f,
                staticFriction = .38f,
                frictionCombine = PhysicsMaterialCombine.Minimum
            };
            AssetDatabase.CreateAsset(material, MaterialPath);
            return material;
        }

        private static void Configure(Transform prop, int layer, PhysicsMaterial material)
        {
            var renderers = prop.GetComponentsInChildren<MeshRenderer>();
            var bounds = MeasureInLocalSpace(prop, renderers);
            var worldScale = prop.lossyScale;
            var worldSize = Vector3.Scale(bounds.size, worldScale);
            foreach (var child in prop.GetComponentsInChildren<Transform>())
            {
                if (!child) continue;
                if (child.name == "Hook Query")
                {
                    Undo.DestroyObjectImmediate(child.gameObject);
                    continue;
                }
                Undo.RecordObject(child.gameObject, "Move prop to collision layer");
                child.gameObject.layer = layer;
            }

            foreach (var collider in prop.GetComponentsInChildren<Collider>()) Undo.DestroyObjectImmediate(collider);
            Collider shape;
            if (prop.name == "Basketball")
            {
                var sphere = Undo.AddComponent<SphereCollider>(prop.gameObject);
                sphere.center = bounds.center;
                sphere.radius = Mathf.Min(bounds.size.x, bounds.size.y, bounds.size.z) * .5f;
                shape = sphere;
            }
            else
            {
                var box = Undo.AddComponent<BoxCollider>(prop.gameObject);
                box.center = bounds.center;
                // A small gap keeps neighbouring props and shelf edges from overlapping their contact surfaces.
                box.size = bounds.size * .98f;
                shape = box;
            }
            shape.sharedMaterial = material;
            shape.contactOffset = .003f;

            if (!prop.GetComponent<WinchSurface>()) Undo.AddComponent<WinchSurface>(prop.gameObject);
            var body = Undo.AddComponent<Rigidbody>(prop.gameObject);
            body.mass = Mathf.Clamp(Mathf.Abs(worldSize.x * worldSize.y * worldSize.z) * 36f, .035f, .55f);
            body.linearDamping = .24f;
            body.angularDamping = .70f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            EditorUtility.SetDirty(body);
        }

        private static Bounds MeasureInLocalSpace(Transform prop, MeshRenderer[] renderers)
        {
            if (renderers.Length == 0) throw new InvalidOperationException($"{prop.name} без видимых мешей.");
            var bounds = new Bounds(prop.InverseTransformPoint(renderers[0].bounds.center), Vector3.zero);
            foreach (var renderer in renderers)
            {
                var local = renderer.localBounds;
                var toProp = prop.worldToLocalMatrix * renderer.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = new Vector3(
                        (corner & 1) == 0 ? local.min.x : local.max.x,
                        (corner & 2) == 0 ? local.min.y : local.max.y,
                        (corner & 4) == 0 ? local.min.z : local.max.z);
                    bounds.Encapsulate(toProp.MultiplyPoint3x4(point));
                }
            }
            return bounds;
        }
    }
}
