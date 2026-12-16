using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Nook.Editor
{
    /// <summary>Creates URP furniture prefabs while retaining the downloaded FBX sources.</summary>
    public static class NookFurnitureImport
    {
        [MenuItem("Nook/Art/Capture Furniture Preview")]
        public static void Preview()
        {
            var previous = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Additive);
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.3f,.3f,.3f);
            var camera = new GameObject("Furniture Preview Camera").AddComponent<Camera>();
            camera.transform.position = new Vector3(12, 16, -17);
            camera.transform.LookAt(new Vector3(0, 0, 2));
            camera.orthographic = true; camera.orthographicSize = 10;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.16f,.19f,.24f);
            camera.cullingMask = 1 << 31;
            var light = new GameObject("Main Light").AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = .8f; light.transform.rotation = Quaternion.Euler(40,-35,0);
            string[][] selections = {
                new[] { "PolyKitChildRoom", "Beds", "Table", "Chair", "Shelf_Large", "Robot", "Unicorn" },
                new[] { "QuaterniusHouseInterior", "Bed_Single", "Bookshelf", "Chair_1", "Drawer_1", "Light_Desk", "Houseplant_1" },
                new[] { "KenneyFurniture", "bedSingle", "desk", "chairDesk", "bookcaseOpen", "bear", "lampRoundFloor" }
            };
            for (int row=0; row<selections.Length; row++)
            {
                var group = new GameObject(selections[row][0]);
                for(int i=1;i<selections[row].Length;i++)
                {
                    var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Nook/Art/Furniture/"+selections[row][0]+"/Prefabs/"+selections[row][i]+".prefab");
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
                    go.transform.SetParent(group.transform);
                    foreach (var child in go.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 31;
                    var rs=go.GetComponentsInChildren<Renderer>(); var b=rs[0].bounds;
                    foreach(var r in rs)b.Encapsulate(r.bounds);
                    go.transform.localScale *= 2f / Mathf.Max(b.size.x,b.size.y,b.size.z);
                    b=rs[0].bounds; foreach(var r in rs)b.Encapsulate(r.bounds);
                    go.transform.position += new Vector3((i-3.5f)*3f-b.center.x,-b.min.y,row*4f-b.center.z);
                }
            }
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,"Assets/Scenes/NookFurniturePreview.unity");
            var rt=new RenderTexture(1600,1000,24); var old=RenderTexture.active;
            camera.targetTexture=rt; camera.Render(); RenderTexture.active=rt;
            var image=new Texture2D(1600,1000,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,1600,1000),0,0);image.Apply();
            File.WriteAllBytes("docs/reports/evidence/Furniture-preview.png",image.EncodeToPNG());
            camera.targetTexture=null; RenderTexture.active=old;
            rt.Release();UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(image);
            UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene,true);
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(previous);
            Debug.Log("NOOK_FURNITURE_PREVIEW_OK");
        }

        [MenuItem("Nook/Art/Prepare Furniture Prefabs")]
        public static void Prepare()
        {
            AssetDatabase.Refresh();
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) throw new Exception("URP Lit shader missing");
            var report = new List<string> { "pack\tmodel\tmeshes\tmaterials\tsize_m\tsource_materials" };
            int total = 0;
            foreach (string pack in new[] { "PolyKitChildRoom", "QuaterniusHouseInterior", "KenneyFurniture" })
            {
                string folder = "Assets/Nook/Art/Furniture/" + pack;
                Directory.CreateDirectory(folder + "/Materials");
                Directory.CreateDirectory(folder + "/Prefabs");
                AssetDatabase.Refresh();
                var materials = new Dictionary<string, Material>();
                foreach (string path in Directory.GetFiles("Assets/ThirdParty/" + pack, "*.fbx", SearchOption.AllDirectories).OrderBy(p => p))
                {
                    var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (!source) throw new Exception("Failed to import " + path);
                    var instance = UnityEngine.Object.Instantiate(source);
                    instance.name = source.name;
                    var renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
                    var meshes = instance.GetComponentsInChildren<MeshFilter>(true);
                    if (meshes.Length == 0 || meshes.Any(m => m.sharedMesh == null)) throw new Exception("Missing mesh: " + path);
                    var names = new List<string>();
                    foreach (var renderer in renderers)
                    {
                        var converted = new List<Material>();
                        foreach (var old in renderer.sharedMaterials)
                        {
                            if (!old) throw new Exception("Missing material: " + path);
                            names.Add(old.name);
                            Color color = old.HasProperty("_Color") ? old.GetColor("_Color") : Color.white;
                            Texture texture = old.mainTexture;
                            if (pack == "PolyKitChildRoom")
                            {
                                string atlas = old.name.ToLowerInvariant().Contains("bitmap") ? "Bitmap_Texture" : "Color_Texture";
                                texture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/ThirdParty/PolyKitChildRoom/Textures/" + atlas + ".png");
                                color = Color.white;
                            }
                            string key = old.name + "_" + ColorUtility.ToHtmlStringRGBA(color) + "_" + (texture ? texture.name : "solid");
                            string safe = string.Concat(key.Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_'));
                            if (!materials.TryGetValue(key, out var material))
                            {
                                string matPath = folder + "/Materials/" + safe + ".mat";
                                material = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                                if (!material) { material = new Material(shader); AssetDatabase.CreateAsset(material, matPath); }
                                material.shader = shader;
                                material.SetColor("_BaseColor", color);
                                material.SetTexture("_BaseMap", texture);
                                material.SetFloat("_Smoothness", 0.15f);
                                material.enableInstancing = true;
                                EditorUtility.SetDirty(material);
                                materials.Add(key, material);
                            }
                            converted.Add(material);
                        }
                        renderer.sharedMaterials = converted.ToArray();
                    }
                    var bounds = renderers[0].bounds;
                    foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                    string prefabPath = folder + "/Prefabs/" + source.name + ".prefab";
                    PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
                    UnityEngine.Object.DestroyImmediate(instance);
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                    if (!prefab || prefab.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r => r.sharedMaterials).Any(m => !m || m.shader != shader))
                        throw new Exception("Invalid URP prefab " + prefabPath);
                    report.Add(pack + "\t" + source.name + "\t" + meshes.Length + "\t" + names.Count + "\t" + bounds.size.ToString("F3") + "\t" + string.Join(",", names.Distinct()));
                    total++;
                }
            }
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("docs/reports");
            File.WriteAllLines("docs/reports/FURNITURE_IMPORT.tsv", report);
            Debug.Log("NOOK_FURNITURE_IMPORT_OK models=" + total);
        }
    }
}
