using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Nook.Editor
{
    public static class NookRailwaySetup
    {
        private const string RouteName = "07 Evening Train";

        [MenuItem("Nook/Room/7. Install Evening Train")]
        public static void Install()
        {
            if (Application.isBatchMode) EditorSceneManager.OpenScene(NookRoomBuilder.ScenePath);
            var scene = SceneManager.GetActiveScene();
            if (scene.path != NookRoomBuilder.ScenePath || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Откройте NookRoom вне Play Mode.");
            if (GameObject.Find(RouteName)) return;

            var car = Object.FindFirstObjectByType<CarController>();
            var display = GameObject.Find("Miniature Train Display").transform;
            var maple = RoomMaterial("DisplayMaple");
            var cream = RoomMaterial("IvoryTrim");
            var teal = RoomMaterial("PrintTeal");
            var ink = RoomMaterial("Cord");
            var brass = RoomMaterial("PrintSun");

            var oldRoute = GameObject.Find("07 Pencil and Lamp Route");
            if (oldRoute) Object.DestroyImmediate(oldRoute);
            foreach (var decoration in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!decoration) continue;
                if (decoration.name.StartsWith("Book Step ", StringComparison.Ordinal) || decoration.name == "Yellow Pencil — Future Bridge")
                    Object.DestroyImmediate(decoration.gameObject);
                else if (decoration.name == "Desk Lamp Cord — Interaction Pending")
                {
                    decoration.name = "Desk Lamp Cord";
                    decoration.gameObject.SetActive(true);
                }
                else if (decoration.name == "Goal Desk Lamp — Interaction Pending") decoration.name = "Desk Lamp";
                else if (decoration.name == "Desk Chair — Future Checkpoint") decoration.name = "Desk Chair";
            }

            var root = new GameObject(RouteName).transform;
            var turnout = Group(root, "Wooden railway turnout", new(2.68f, 0f, -1.67f));
            var casing = Box(turnout, "Maple switch box", new(0f,.043f,0f), new(.44f,.086f,.33f), maple, true);
            casing.AddComponent<SurfaceSystem>().Configure(AssetDatabase.LoadAssetAtPath<SurfaceProfile>("Assets/Nook/Surfaces/Smooth.asset"));
            casing.AddComponent<WinchSurface>();
            Box(turnout, "Switch mechanism plate", new(0f,.088f,0f), new(.40f,.012f,.278f), teal);
            Box(turnout, "Switch guide", new(0f,.096f,0f), new(.32f,.006f,.047f), ink);
            foreach (float sign in new[] { -1f, 1f })
            {
                Box(turnout, "Track line", new(-.03f,.097f,sign * .089f), new(.27f,.005f,.009f), cream).transform.localRotation =
                    Quaternion.Euler(0f, sign * 14f, 0f);
                Box(turnout, "Track line", new(.135f,.097f,sign * .042f), new(.075f,.005f,.009f), cream);
            }

            var slider = Group(turnout, "Sliding switch handle", new(.125f, .105f, 0f));
            Box(slider, "Wooden handle", new(0f,.012f,0f), new(.062f,.034f,.07f), maple);
            Box(slider, "Pull ring mount", new(-.020f,.033f,0f), new(.022f,.025f,.074f), brass);
            var loop = Group(slider, "Railway switch pull loop", new(-.02f,.064f,0f));
            loop.forward = Vector3.left;
            loop.gameObject.layer = 1;
            loop.gameObject.tag = "WinchAnchor";
            var hit = loop.gameObject.AddComponent<SphereCollider>();
            hit.radius = .051f;
            hit.isTrigger = true;
            var ring = Group(loop, "Painted pull ring", Vector3.zero);
            ring.localScale = Vector3.one * .12f;
            ring.gameObject.AddComponent<MeshFilter>().sharedMesh =
                AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Nook/Art/Winch/Anchor ring.asset");
            ring.gameObject.AddComponent<MeshRenderer>().sharedMaterial = brass;
            var anchor = loop.gameObject.AddComponent<WinchAnchor>();
            anchor.Configure(null, slider, Vector3.left * .26f);
            var switchLamp = Part(turnout, "Turnout signal", PrimitiveType.Cylinder, new(-.156f,.099f,.102f),
                new(.045f,.006f,.045f), cream).GetComponent<Renderer>();

            var wall = Group(root, "Railway wall contact", new(4f,.94f,-2.13f));
            wall.forward = Vector3.left;
            Box(wall, "Maple signal board", new(0f,0f,.002f), new(.322f,.28f,.004f), maple);
            Box(wall, "Signal enamel", new(0f,0f,.005f), new(.29f,.248f,.003f), teal);
            var circle = Part(wall, "Contact bezel", PrimitiveType.Cylinder, new(0f,.018f,.007f), new(.117f,.002f,.117f), ink);
            circle.transform.localRotation = Quaternion.Euler(90f,0f,0f);
            var contactLamp = Part(wall, "Wall signal", PrimitiveType.Cylinder, new(0f,.018f,.009f), new(.088f,.001f,.088f), cream);
            contactLamp.transform.localRotation = circle.transform.localRotation;
            foreach (float side in new[] { -1f, 1f })
            {
                Box(wall, "Contact chevron", new(side * .095f,.018f,.007f), new(.052f,.011f,.002f), cream).transform.localRotation =
                    Quaternion.Euler(0f, 0f, -28f * side);
                Box(wall, "Contact chevron", new(side * .095f,.043f,.007f), new(.052f,.011f,.002f), cream).transform.localRotation =
                    Quaternion.Euler(0f, 0f, 28f * side);
            }
            Box(wall, "Signal wire on wall", new(0f,.25f,.003f), new(.008f,.238f,.007f), ink);
            Box(wall, "Signal wire to track", new(.25f,.365f,.003f), new(.508f,.008f,.007f), ink);

            var shelf = display.Find("Wall Display Shelf");
            var plank = shelf.Find("Maple Shelf");
            plank.localScale += Vector3.right * .19f;
            plank.position += Vector3.back * .095f;
            var leftBracket = shelf.Find("Shelf Bracket");
            leftBracket.position += Vector3.back * .15f;
            var track = display.Find("track-single");
            var extraTrack = Object.Instantiate(track, display);
            extraTrack.name = track.name;
            extraTrack.position += Vector3.back * .24f;
            var stock = Group(display, "Evening train rolling stock", Vector3.zero);
            var locomotive = display.Find("train-locomotive-a");
            var carriage = display.Find("train-carriage-wood");
            locomotive.SetParent(stock, true);
            carriage.SetParent(stock, true);
            locomotive.position = new Vector3(3.75f, 1.436f, -.954f);
            carriage.position = new Vector3(3.75f, 1.436f, -1.61f);
            Box(stock, "Train coupling", new(3.75f,1.52f,-1.276f), new(.030f,.024f,.065f), ink);
            foreach (var collider in stock.GetComponentsInChildren<Collider>()) collider.enabled = false;

            var station = Group(display, "Evening train station", new(3.89f, 1.4f, -.212f));
            Box(station, "Station post", new(0f,.071f,0f), new(.031f,.142f,.03f), maple);
            Box(station, "Station signal case", new(0f,.166f,0f), new(.043f,.084f,.061f), teal);
            var arrivalLamp = Part(station, "Arrival signal", PrimitiveType.Cylinder, new(-.027f,.170f,0f),
                new(.048f,.005f,.048f), cream);
            arrivalLamp.transform.localRotation = Quaternion.Euler(0f,0f,90f);
            var lamp = Group(station, "Train arrival glow", new(-.10f,.128f,0f)).gameObject.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = new Color(.57f, .85f, .67f);
            lamp.range = .5f;
            lamp.intensity = .65f;
            lamp.enabled = false;

            root.gameObject.AddComponent<RoomPuzzle>().Configure(car, anchor, wall, stock, Vector3.forward * .37f,
                switchLamp, contactLamp.GetComponent<Renderer>(), arrivalLamp.GetComponent<Renderer>(), lamp);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Не удалось сохранить комнату.");
        }

        private static Material RoomMaterial(string name) =>
            AssetDatabase.LoadAssetAtPath<Material>($"Assets/Nook/Art/Room/Materials/{name}.mat");

        private static Transform Group(Transform parent, string name, Vector3 position)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            child.localPosition = position;
            return child;
        }

        private static GameObject Box(Transform parent, string name, Vector3 position, Vector3 size,
            Material material, bool physical = false) =>
            Part(parent, name, PrimitiveType.Cube, position, size, material, physical);

        private static GameObject Part(Transform parent, string name, PrimitiveType shape, Vector3 position,
            Vector3 size, Material material, bool physical = false)
        {
            var child = GameObject.CreatePrimitive(shape);
            child.name = name;
            child.transform.SetParent(parent, false);
            child.transform.localPosition = position;
            child.transform.localScale = size;
            child.GetComponent<Renderer>().sharedMaterial = material;
            if (!physical) Object.DestroyImmediate(child.GetComponent<Collider>());
            return child;
        }
    }
}
