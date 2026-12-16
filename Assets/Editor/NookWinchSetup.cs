using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Nook.Editor
{
    /// <summary>Подключает лебёдку и проверочные якоря без пересборки комнаты.</summary>
    public static class NookWinchSetup
    {
        private const string Folder = "Assets/Nook/Art/Winch";
        private const string FixtureName = "M3 Winch Targets";

        [MenuItem("Nook/Setup/5. Install Winch")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Остановите Play Mode.");
            if (Array.IndexOf(InternalEditorUtility.tags,"WinchAnchor") < 0) InternalEditorUtility.AddTag("WinchAnchor");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Nook/Art","Winch");
            var previous = SceneManager.GetActiveScene();
            foreach (var path in new[]{NookDrivingSetup.DrivingScenePath,NookRoomBuilder.ScenePath})
            {
                var scene=SceneManager.GetSceneByPath(path);
                bool opened=!scene.isLoaded;
                if(opened) scene=EditorSceneManager.OpenScene(path,OpenSceneMode.Additive);
                SceneManager.SetActiveScene(scene);
                try
                {
                    InstallInto(scene, path==NookRoomBuilder.ScenePath);
                    if(!EditorSceneManager.SaveScene(scene))throw new InvalidOperationException("Сцена не сохранена: "+path);
                }
                finally
                {
                    if(opened) EditorSceneManager.CloseScene(scene,true);
                    if(previous.isLoaded)SceneManager.SetActiveScene(previous);
                }
            }
            AssetDatabase.SaveAssets();
        }

        private static void InstallInto(Scene scene, bool room)
        {
            GameObject Find(string name) => Array.Find(scene.GetRootGameObjects(),r=>r.name==name);
            GameObject Child(string name)
            {
                foreach (var root in scene.GetRootGameObjects())
                    foreach(var t in root.GetComponentsInChildren<Transform>(true))
                        if(t.name==name) return t.gameObject;
                throw new InvalidOperationException("Не найден "+name);
            }

            var car=Child("Nook Car");
            if(car.TryGetComponent<WinchController>(out _) && Find(FixtureName))return;
            if(car.GetComponent<WinchController>() || Find(FixtureName))
                throw new InvalidOperationException("Лебёдка уже частично установлена: "+scene.name);

            var turquoise=GetMaterial("Anchor enamel",new Color(.12f,.76f,.57f));
            var silver=GetMaterial("Hook metal",new Color(.78f,.86f,.9f));
            var rope=GetMaterial("Cable",new Color(.10f,.15f,.17f));
            var ring=GetRing("Anchor ring",360f);
            var hookMesh=GetRing("Open hook",260f);
            var wall=Child(room?"Left Wall":"Wall Front").GetComponent<Collider>();
            var ceiling=Child("Ceiling").GetComponent<Collider>();
            var rootObject=new GameObject(FixtureName);
            var rootTransform=rootObject.transform;
            AddTarget(rootTransform,"Wall Winch Anchor",room?new Vector3(-3.95f,1.56f,-3.35f):new Vector3(0f,1.56f,7.45f),
                room?Vector3.right:Vector3.back,wall,ring,turquoise);
            AddTarget(rootTransform,"Ceiling Winch Anchor",room?new Vector3(-2.53f,3.35f,-3.35f):new Vector3(0f,2.95f,6.04f),
                Vector3.down,ceiling,ring,turquoise);
            if(!room)
            {
                var crate=GameObject.CreatePrimitive(PrimitiveType.Cube);
                crate.name="Winch Practice Crate";
                crate.transform.SetParent(rootTransform,false);
                crate.transform.localPosition=new Vector3(1.7f,.14f,-1.65f);
                crate.transform.localScale=new Vector3(.28f,.28f,.28f);
                crate.GetComponent<Renderer>().sharedMaterial=GetMaterial("Practice crate",new Color(.66f,.43f,.25f));
                var target=AddTarget(crate.transform,"Crate Handle",new Vector3(1.7f,.16f,-1.82f),Vector3.back,null,ring,turquoise);
                target.Configure(null,crate.transform,new Vector3(0f,0f,-.6f));

                var ramp=GameObject.CreatePrimitive(PrimitiveType.Cube);
                ramp.name="Winch Practice Incline";
                ramp.transform.SetParent(rootTransform,false);
                ramp.transform.localPosition=new Vector3(-1.65f,.107f,2.2f);
                ramp.transform.localRotation=Quaternion.Euler(-10f,0f,0f);
                ramp.transform.localScale=new Vector3(.80f,.03f,1.40f);
                ramp.GetComponent<Renderer>().sharedMaterial=GetMaterial("Practice incline",new Color(.48f,.64f,.67f));
                AddTarget(rootTransform,"Incline Winch Anchor",new Vector3(-1.65f,.31f,2.88f),Vector3.back,null,ring,turquoise);
            }

            var holder=new GameObject("Winch Visuals");
            holder.transform.SetParent(car.transform,false);
            holder.layer=2;
            var cable=holder.AddComponent<LineRenderer>();
            cable.useWorldSpace=true;
            cable.sharedMaterial=rope;
            cable.startWidth=.006f;
            cable.endWidth=.004f;
            cable.numCapVertices=3;
            cable.enabled=false;
            var hook=Visual("Winch Hook",holder.transform,hookMesh,silver,2);
            hook.transform.localScale=Vector3.one*.055f;
            hook.enabled=false;
            var reticleMaterial = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Winch reticle.mat");
            var reticle = Visual("Winch Reticle", holder.transform,
                Resources.GetBuiltinResource<Mesh>("Quad.fbx"), reticleMaterial, 2);
            reticle.allowOcclusionWhenDynamic = false;
            reticle.enabled=false;
            car.AddComponent<WinchController>().Configure(cable,hook,reticle);
            EditorSceneManager.MarkSceneDirty(scene);
        }

        private static WinchAnchor AddTarget(Transform parent,string name,Vector3 position,Vector3 normal,
            Collider plane, Mesh mesh,Material material)
        {
            var go=new GameObject(name);
            go.transform.SetParent(parent,true);
            go.transform.SetPositionAndRotation(position,Quaternion.LookRotation(normal));
            go.tag="WinchAnchor";
            go.layer=1;
            var trigger=go.AddComponent<SphereCollider>();
            trigger.radius=.091f / Mathf.Abs(go.transform.lossyScale.x);
            trigger.isTrigger=true;
            var anchor=go.AddComponent<WinchAnchor>();
            anchor.Configure(plane);
            var visual=Visual("Visible Ring",go.transform,mesh,material,0);
            visual.transform.localScale=Vector3.one*(.14f/Mathf.Abs(go.transform.lossyScale.x));
            return anchor;
        }

        private static Renderer Visual(string name,Transform parent,Mesh mesh,Material material,int layer)
        {
            var go=new GameObject(name);
            go.layer=layer;
            go.transform.SetParent(parent,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            return renderer;
        }

        private static Material GetMaterial(string name,Color color)
        {
            string path=Folder+"/"+name+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(m)return m;
            m=new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name=name };
            m.SetColor("_BaseColor",color);
            AssetDatabase.CreateAsset(m,path);
            return m;
        }

        private static Mesh GetRing(string name,float arc)
        {
            string path=Folder+"/"+name+".asset";
            var asset=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(asset)return asset;
            const int segments=24, sides=6;
            var vertices=new Vector3[(segments+1)*sides];
            var indices=new int[segments*sides*6];
            int n=0;
            for(int i=0;i<=segments;i++)
            {
                float u=arc*i/segments*Mathf.Deg2Rad;
                for(int j=0;j<sides;j++)
                {
                    float v=j*2f*Mathf.PI/sides;
                    float r=.40f+.085f*Mathf.Cos(v);
                    vertices[i*sides+j]=new Vector3(r*Mathf.Cos(u),r*Mathf.Sin(u),.085f*Mathf.Sin(v));
                    if(i==segments)continue;
                    int a=i*sides+j,b=i*sides+(j+1)%sides;
                    indices[n++]=a;indices[n++]=a+sides;indices[n++]=b;
                    indices[n++]=b;indices[n++]=a+sides;indices[n++]=b+sides;
                }
            }
            asset=new Mesh { name=name, vertices=vertices, triangles=indices };
            asset.RecalculateNormals();
            asset.RecalculateBounds();
            AssetDatabase.CreateAsset(asset,path);
            return asset;
        }
    }
}
