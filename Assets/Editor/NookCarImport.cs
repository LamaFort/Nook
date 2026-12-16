// Ответственность: подготовка выбранной синей машинки Vuena и остальных моделей набора.
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Nook.Editor
{
    /// <summary>Создаёт визуальные префабы Vuena с отдельными колёсами и материалами URP.</summary>
    public static class NookCarImport
    {
        private const string Source = "Assets/ThirdParty/VuenaToyCars";
        private const string Art = "Assets/Nook/Art/Vehicles/Vuena";
        /// <summary>Выбранная синяя модель длиной 0.26 м, без компонентов физики.</summary>
        public const string BluePath = Art + "/Prefabs/NookBlueCarVisual.prefab";

        /// <summary>Импортирует пять автомобилей, сохраняет лицензию в исходном каталоге.</summary>
        [MenuItem("Nook/Art/Prepare Vuena Cars")]
        public static void Prepare()
        {
            Directory.CreateDirectory(Art + "/Materials");
            Directory.CreateDirectory(Art + "/Prefabs");
            AssetDatabase.Refresh();
            var report = new System.Collections.Generic.List<string> {"model\tmeshes\ttriangles\tsize_m\twheels"};
            foreach(var path in Directory.GetFiles(Source + "/FBX","*.fbx",SearchOption.AllDirectories).OrderBy(p=>p))
            {
                string name=Path.GetFileNameWithoutExtension(path);
                var texturePath=Directory.GetFiles(Source + "/GLB",name+"_palette.png",SearchOption.AllDirectories).Single();
                var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
                if(!texture)throw new Exception("Нет текстуры: "+name);
                var textureImporter=(TextureImporter)AssetImporter.GetAtPath(texturePath);
                textureImporter.filterMode=FilterMode.Point;
                textureImporter.wrapMode=TextureWrapMode.Clamp;
                textureImporter.mipmapEnabled=false;
                textureImporter.textureCompression=TextureImporterCompression.Uncompressed;
                textureImporter.SaveAndReimport();
                var material=AssetDatabase.LoadAssetAtPath<Material>(Art+"/Materials/"+name+".mat");
                if(!material){material=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(material,Art+"/Materials/"+name+".mat");}
                material.SetColor("_BaseColor",Color.white);material.SetTexture("_BaseMap",texture);
                material.SetFloat("_Smoothness",.25f);material.SetFloat("_Metallic",0);material.enableInstancing=true;
                EditorUtility.SetDirty(material);
                var source=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if(!source)throw new Exception("Не импортирован FBX "+path);
                var root=new GameObject(name);
                var visual=Object.Instantiate(source,root.transform,false);visual.name="Model";
                foreach(var renderer in visual.GetComponentsInChildren<MeshRenderer>())
                    renderer.sharedMaterials=Enumerable.Repeat(material,renderer.sharedMaterials.Length).ToArray();
                var bounds=BoundsOf(root);
                var wheels=root.GetComponentsInChildren<Transform>().Where(t=>t.name.StartsWith("wheel_",StringComparison.Ordinal)).ToArray();
                if(wheels.Length!=4)throw new Exception("Ожидались четыре колеса: "+name);
                var meshes=root.GetComponentsInChildren<MeshFilter>();
                long triangles=meshes.Sum(m=>Enumerable.Range(0,m.sharedMesh.subMeshCount).Sum(i=>(long)m.sharedMesh.GetIndexCount(i)/3));
                if(triangles==0)throw new Exception("Пустая геометрия "+name);
                PrefabUtility.SaveAsPrefabAsset(root,Art+"/Prefabs/"+name+".prefab");
                report.Add(name+"\t"+meshes.Length+"\t"+triangles+"\t"+bounds.size.ToString("F3")+"\t"+string.Join(",",wheels.Select(w=>w.name)));
                if(name=="muscle_blue")
                {
                    // Сохраняем исходный префаб в авторском масштабе и создаём отдельный вариант для Nook.
                    root.name="NookBlueCarVisual";
                    visual.transform.localScale*=.26f/bounds.size.z;
                    bounds=BoundsOf(root);
                    visual.transform.position-=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
                    PrefabUtility.SaveAsPrefabAsset(root,BluePath);
                    if(Mathf.Abs(BoundsOf(root).size.z-.26f)>.0001f)throw new Exception("Неверный масштаб Nook");
                }
                Object.DestroyImmediate(root);
            }
            AssetDatabase.SaveAssets();
            File.WriteAllLines("docs/reports/VUENA_IMPORT.tsv",report);
            Selection.activeObject=AssetDatabase.LoadAssetAtPath<GameObject>(BluePath);
            EditorGUIUtility.PingObject(Selection.activeObject);
            Debug.Log("NOOK_VUENA_IMPORT_OK: 5 исходных префабов и NookBlueCarVisual 0.26 м, четыре отдельных колеса.");
        }

        private static Bounds BoundsOf(GameObject go)
        {
            var rs=go.GetComponentsInChildren<MeshRenderer>();
            var bounds=rs[0].bounds;foreach(var r in rs)bounds.Encapsulate(r.bounds);return bounds;
        }

        /// <summary>Сохраняет контрольный рендер выбранной модели, не изменяя игровую сцену.</summary>
        [MenuItem("Nook/Art/Capture Vuena Car")]
        public static void Capture()
        {
            var previous=SceneManager.GetActiveScene();
            var lights=Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            var masks=lights.Select(l=>l.cullingMask).ToArray();
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight=new Color(.55f,.58f,.62f);
            try
            {
                foreach(var light in lights)light.cullingMask&=~(1<<30);
                var model=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Art+"/Prefabs/muscle_blue.prefab"));
                foreach(var t in model.GetComponentsInChildren<Transform>())t.gameObject.layer=30;
                var b=BoundsOf(model);
                model.transform.position-=new Vector3(b.center.x,b.min.y,b.center.z);
                var camera=new GameObject("Car Preview Camera").AddComponent<Camera>();camera.cullingMask=1<<30;
                camera.transform.position=new Vector3(4.7f,2.8f,5.3f);camera.transform.LookAt(new Vector3(0,.55f,0));
                camera.fieldOfView=38;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.86f,.86f,.83f);
                var key=new GameObject("Car Preview Light").AddComponent<Light>();key.type=LightType.Directional;
                key.transform.rotation=Quaternion.Euler(45,-35,0);key.intensity=1.3f;key.cullingMask=1<<30;
                var target=new RenderTexture(1400,1000,24){antiAliasing=4};var old=RenderTexture.active;
                try
                {
                    camera.targetTexture=target;camera.Render();RenderTexture.active=target;
                    var image=new Texture2D(1400,1000,TextureFormat.RGB24,false);
                    image.ReadPixels(new Rect(0,0,1400,1000),0,0);image.Apply();
                    File.WriteAllBytes("docs/reports/evidence/Vuena-blue-car.png",image.EncodeToPNG());Object.DestroyImmediate(image);
                }
                finally{RenderTexture.active=old;camera.targetTexture=null;target.Release();Object.DestroyImmediate(target);}
            }
            finally
            {
                for(int i=0;i<lights.Length;i++)if(lights[i])lights[i].cullingMask=masks[i];
                EditorSceneManager.CloseScene(scene,true);SceneManager.SetActiveScene(previous);
            }
            Debug.Log("NOOK_VUENA_PREVIEW_OK");
        }
    }
}
