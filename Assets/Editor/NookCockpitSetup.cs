// SPEC: M6–M7. Создаёт модель, приборы и посадку, сохраняя физику машины.
using System;
using System.IO;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Nook.Editor
{
    public static class NookCockpitSetup
    {
        private const string Folder = "Assets/Nook/Art/Vehicles/Cockpit";
        private const string ProfilePath = "Assets/Nook/Input/Lab Stand.asset";

        [MenuItem("Nook/Setup/8. Install Cockpit and Stand")]
        public static void Install()
        {
            if (Application.isBatchMode)
                EditorSceneManager.OpenScene(NookRoomBuilder.ScenePath);
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (scene.path != NookRoomBuilder.ScenePath || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Откройте NookRoom вне Play Mode.");

            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            var profile = AssetDatabase.LoadAssetAtPath<StandInputProfile>(ProfilePath);
            if (!profile)
            {
                profile = ScriptableObject.CreateInstance<StandInputProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }

            var car = Object.FindFirstObjectByType<CarController>();
            var input = car.GetComponent<InputMapper>();
            input.SetStandProfile(profile);
            EditorUtility.SetDirty(input);
            if (!car.GetComponent<StandFeedback>()) car.gameObject.AddComponent<StandFeedback>();
            if (car.GetComponent<SeatedView>())
            {
                EditorSceneManager.SaveScene(scene);
                return;
            }

            var original = car.transform.Find("Vuena Blue Car");
            var wheelNames = new[] { "wheel_FL", "wheel_FR", "wheel_RL", "wheel_RR" };
            var sourceWheels = wheelNames.Select(name => original.GetComponentsInChildren<Transform>().Single(wheel => wheel.name == name)).ToArray();
            var wheelCenters = sourceWheels.Select(wheel => car.transform.InverseTransformPoint(wheel.position)).ToArray();
            var radii = sourceWheels.Select(wheel => wheel.GetComponent<MeshRenderer>().bounds.size.y * .5f).ToArray();
            var model = Empty("Nook Rally Car", car.transform, Vector3.zero);
            var paint = Material("Petrol Blue", "#355F71", .47f);
            var dark = Material("Warm Charcoal", "#252C30", .24f);
            var cream = Material("Ivory Plastic", "#E3C7A0", .42f);
            var seat = Material("Rust Vinyl", "#A95B43", .35f);
            var metal = Material("Brushed Alloy", "#88969A", .58f, .40f);
            var rubber = Material("Tyre Rubber", "#191D20", .20f);
            var lamp = Material("Warm Headlights", "#FFDE9C", .32f);
            var tail = Material("Tail Lights", "#D9694E", .36f);
            var gauge = Material("Gauge Ink", "#354447", .27f);

            // Нижний кузов подогнан к существующим осям и коллайдеру.
            Loft("Bevelled body", model, paint, new[]
            {
                new Vector4(-.130f,.044f,-.061f,-.024f), new Vector4(-.112f,.055f,-.073f,-.012f),
                new Vector4(-.068f,.050f,-.073f,-.014f), new Vector4(.055f,.047f,-.073f,-.020f),
                new Vector4(.101f,.052f,-.072f,-.025f), new Vector4(.130f,.041f,-.059f,-.034f)
            });
            Shape("Hood stripe", PrimitiveType.Cube, model, new(0f,-.021f,.080f), new(.023f,.002f,.066f), cream,
                Quaternion.Euler(9f,0f,0f));
            Shape("Undertray", PrimitiveType.Cube, model, new(0f,-.077f,0f), new(.078f,.010f,.215f), dark);
            Shape("Front bumper", PrimitiveType.Cube, model, new(0f,-.058f,.129f), new(.099f,.014f,.011f), dark);
            Shape("Rear bumper", PrimitiveType.Cube, model, new(0f,-.059f,-.128f), new(.106f,.014f,.012f), dark);
            Shape("Front grille", PrimitiveType.Cube, model, new(0f,-.046f,.130f), new(.048f,.013f,.003f), dark);
            Shape("Winch fairlead", PrimitiveType.Cube, model, new(0f,-.038f,.134f), new(.022f,.008f,.006f), metal);

            var wheels = new Transform[4];
            for (int i = 0; i < wheels.Length; i++)
            {
                float side = Mathf.Sign(wheelCenters[i].x);
                float radius = radii[i];
                var wheel = Empty(wheelNames[i], model, wheelCenters[i]);
                wheels[i] = wheel;
                Cylinder("Tyre", wheel, radius, .016f, Vector3.zero, rubber);
                Cylinder("Rim", wheel, radius * .70f, .017f, Vector3.zero, metal);
                Cylinder("Hub", wheel, radius * .25f, .020f, Vector3.zero, cream);
                for (int spoke = 0; spoke < 5; spoke++)
                {
                    float angle = spoke * 72f;
                    var turn = Quaternion.Euler(angle,0f,0f);
                    Shape("Rim slot", PrimitiveType.Cube, wheel, new Vector3(side*.009f,0f,0f) + turn*Vector3.up*radius*.44f,
                        new(.002f,.009f,.004f), dark, turn);
                }
                for (int tread = 0; tread < 12; tread++)
                {
                    var turn = Quaternion.Euler(tread * 30f, 0f, 0f);
                    Shape("Tread", PrimitiveType.Cube, wheel, turn * Vector3.up * (radius - .001f),
                        new(.0162f,.002f,.004f), dark, turn);
                }

                var fender = Empty("Wheel arch", model, wheelCenters[i]);
                for (int segment = 0; segment < 8; segment++)
                {
                    float a = Mathf.Lerp(-88f, 88f, segment / 8f);
                    float b = Mathf.Lerp(-88f, 88f, (segment + 1) / 8f);
                    Vector3 Point(float angle) => Quaternion.AngleAxis(angle, Vector3.right) * Vector3.up * (radius + .007f);
                    Beam("Arch panel", fender, Point(a), Point(b), .007f, .017f, paint);
                }
            }
            for (int side = -1; side <= 1; side += 2)
            {
                Shape("Headlight", PrimitiveType.Sphere, model, new(side*.036f,-.037f,.126f), new(.022f,.017f,.010f), lamp);
                Shape("Tail light", PrimitiveType.Cube, model, new(side*.035f,-.038f,-.130f), new(.024f,.009f,.004f), tail);
                Shape("Side sill", PrimitiveType.Cube, model, new(side*.049f,-.044f,.002f), new(.014f,.027f,.070f), paint);
                Beam("Windscreen post", model, new(side*.047f,-.019f,.057f), new(side*.039f,.062f,.027f), .006f,.006f, cream);
                Beam("Roll bar post", model, new(side*.045f,-.029f,-.057f), new(side*.034f,.064f,-.056f), .008f,.008f, dark);
            }
            Beam("Windscreen header", model, new(-.039f,.062f,.027f), new(.039f,.062f,.027f), .006f,.006f, cream);
            Beam("Roll bar", model, new(-.034f,.064f,-.056f), new(.034f,.064f,-.056f), .008f,.008f, dark);
            Shape("Seat cushion", PrimitiveType.Cube, model, new(0f,-.042f,-.036f), new(.052f,.013f,.047f), seat);
            Shape("Seat back", PrimitiveType.Cube, model, new(0f,-.008f,-.058f), new(.051f,.061f,.012f), seat,
                Quaternion.Euler(-13f,0f,0f));
            Shape("Headrest", PrimitiveType.Cube, model, new(0f,.028f,-.068f), new(.026f,.017f,.013f), seat);
            Shape("Dashboard", PrimitiveType.Cube, model, new(0f,-.003f,.048f), new(.090f,.016f,.022f), dark,
                Quaternion.Euler(12f,0f,0f));
            Shape("Instrument bezel", PrimitiveType.Cube, model, new(.005f,.002f,.037f), new(.084f,.016f,.006f), gauge);
            var steering = Empty("Steering wheel", model, new(0f,-.017f,.026f));
            for (int i = 0; i < 12; i++)
            {
                Vector3 Point(int index) => Quaternion.AngleAxis(index * 30f, Vector3.forward) * Vector3.up * .017f;
                Beam("Steering rim", steering, Point(i), Point(i+1), .0038f,.0038f, cream);
            }
            Shape("Steering spoke", PrimitiveType.Cube, steering, Vector3.zero, new(.031f,.003f,.004f), metal);
            Shape("Steering hub", PrimitiveType.Sphere, steering, Vector3.zero, Vector3.one*.009f, dark);

            // Визуальные колёса наследуют позиции и радиусы Vuena, на которых проверен маршрут.
            var mounts = wheelCenters.Select(p => new Vector3(p.x,0f,p.z)).ToArray();
            car.GetComponent<WheelPhysics>().ConfigureImportedVisuals(wheels, mounts, radii);
            EditorUtility.SetDirty(car.GetComponent<WheelPhysics>());
            Object.DestroyImmediate(original.gameObject);
            var prefabPath = Folder + "/Nook Rally Car.prefab";
            PrefabUtility.SaveAsPrefabAssetAndConnect(model.gameObject, prefabPath, InteractionMode.AutomatedAction);

            var origin = car.GetComponentInChildren<XROrigin>();
            foreach (var controller in origin.GetComponentsInChildren<CharacterController>(true))
                Object.DestroyImmediate(controller);
            origin.transform.localScale = Vector3.one * .05f;
            origin.transform.localPosition = new Vector3(0f, -.031f, -.024f);
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;
            origin.CameraYOffset = 1.10f;
            origin.CameraFloorOffsetObject.transform.localPosition = Vector3.up * 1.10f;
            origin.Camera.nearClipPlane = .003f;
            origin.Camera.farClipPlane = 35f;
            var overlay = Shape("Stereo respawn fade", PrimitiveType.Quad, origin.Camera.transform,
                new(0f,0f,.5f), new(8f,8f,1f), FadeMaterial()).GetComponent<MeshRenderer>();
            overlay.enabled = false;
            car.gameObject.AddComponent<SeatedView>().Configure(origin.transform, origin.Camera.transform, overlay, car);
            car.SetCockpitSteering(steering);
            EditorUtility.SetDirty(car);

            var vacuum = car.transform.Find("Vacuum Gauge");
            vacuum.localPosition = new Vector3(.022f,.002f,.032f);
            vacuum.localScale = new Vector3(.90f,1.05f,.65f);
            EditorUtility.SetDirty(origin);
            PrefabUtility.RecordPrefabInstancePropertyModifications(origin);
            PrefabUtility.RecordPrefabInstancePropertyModifications(origin.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(origin.Camera);
            PrefabUtility.RecordPrefabInstancePropertyModifications(origin.CameraFloorOffsetObject.transform);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Не удалось сохранить NookRoom.");
        }

        private static Transform Empty(string name, Transform parent, Vector3 position)
        {
            var obj = new GameObject(name) { layer = 2 };
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            return obj.transform;
        }

        private static GameObject Shape(string name, PrimitiveType primitive, Transform parent,
            Vector3 position, Vector3 size, Material material, Quaternion rotation = default)
        {
            var obj = GameObject.CreatePrimitive(primitive);
            obj.name = name;
            obj.layer = 2;
            var collider = obj.GetComponent<Collider>();
            if (collider) Object.DestroyImmediate(collider);
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            obj.transform.localRotation = rotation == default ? Quaternion.identity : rotation;
            obj.transform.localScale = size;
            obj.GetComponent<Renderer>().sharedMaterial = material;
            return obj;
        }

        private static void Cylinder(string name, Transform parent, float radius, float width, Vector3 position, Material material) =>
            Shape(name, PrimitiveType.Cylinder, parent, position, new(radius*2f,width*.5f,radius*2f), material,
                Quaternion.Euler(0f,0f,90f));

        private static void Beam(string name, Transform parent, Vector3 from, Vector3 to, float depth, float width, Material material)
        {
            var direction = to - from;
            var rotation = Quaternion.LookRotation(direction, Mathf.Abs(direction.normalized.y) > .96f ? Vector3.forward : Vector3.up);
            Shape(name, PrimitiveType.Cube, parent, (from+to)*.5f, new(width,depth,direction.magnitude+.001f), material, rotation);
        }

        private static void Loft(string name, Transform parent, Material material, Vector4[] sections)
        {
            var mesh = new Mesh { name = name };
            var vertices = new System.Collections.Generic.List<Vector3>();
            var triangles = new System.Collections.Generic.List<int>();
            foreach (var section in sections)
            {
                float z = section.x, x = section.y, low = section.z, high = section.w;
                const float bevel = .007f;
                vertices.AddRange(new Vector3[] { new(-x+bevel,low,z), new(x-bevel,low,z),
                    new(x,low+bevel,z), new(x,high-bevel,z), new(x-bevel,high,z),
                    new(-x+bevel,high,z), new(-x,high-bevel,z), new(-x,low+bevel,z) });
            }
            for (int row = 0; row < sections.Length-1; row++)
            for (int side = 0; side < 8; side++)
            {
                int a = row*8+side, b = row*8+(side+1)%8;
                triangles.AddRange(new[] { a,b,b+8,a,b+8,a+8 });
            }
            int end = (sections.Length-1)*8;
            for (int side = 1; side < 7; side++)
                triangles.AddRange(new[] { 0,side+1,side,end,end+side,end+side+1 });
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles,0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            string path = Folder + "/Body.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing) { EditorUtility.CopySerialized(mesh, existing); Object.DestroyImmediate(mesh); mesh = existing; }
            else AssetDatabase.CreateAsset(mesh, path);
            var obj = Empty(name,parent,Vector3.zero).gameObject;
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            obj.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        private static Material Material(string name, string hex, float smoothness, float metallic = 0f)
        {
            string path = Folder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            ColorUtility.TryParseHtmlString(hex,out var color);
            material.SetColor("_BaseColor",color);
            material.SetFloat("_Smoothness",smoothness);
            material.SetFloat("_Metallic",metallic);
            AssetDatabase.CreateAsset(material,path);
            return material;
        }

        private static Material FadeMaterial()
        {
            string path = Folder + "/Stereo Fade.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material) return material;
            material = new Material(Shader.Find("Nook/Cockpit Fade")) { enableInstancing = true };
            AssetDatabase.CreateAsset(material,path);
            return material;
        }
    }
}
