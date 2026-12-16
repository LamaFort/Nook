using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Nook.Editor
{
    public static partial class NookRoomBuilder
    {
        private const string DecorRoot = "05 Wall and Ceiling Decor";
        private const string TrainSource = "Assets/ThirdParty/KenneyTrainKit/";

        /// <summary>Добавляет декор к открытой комнате, сохраняя ручную расстановку.</summary>
        [MenuItem("Nook/Room/Add Wall and Ceiling Decor")]
        public static void AddWallAndCeilingDecor()
        {
            var scene=SceneManager.GetActiveScene();
            if(EditorApplication.isPlayingOrWillChangePlaymode || scene.path!=ScenePath)
                throw new InvalidOperationException("Откройте NookRoom в режиме редактирования.");
            if(GameObject.Find(DecorRoot))throw new InvalidOperationException("Группа декора уже добавлена.");
            rough=AssetDatabase.LoadAssetAtPath<SurfaceProfile>("Assets/Nook/Surfaces/Rough.asset");
            smooth=AssetDatabase.LoadAssetAtPath<SurfaceProfile>("Assets/Nook/Surfaces/Smooth.asset");
            porous=AssetDatabase.LoadAssetAtPath<SurfaceProfile>("Assets/Nook/Surfaces/Porous.asset");
            var palette=AssetDatabase.LoadAssetAtPath<Texture2D>(TrainSource+"Textures/colormap.png");
            if(!palette || !rough || !smooth || !porous)throw new InvalidOperationException("Нет палитры или профиля поверхности.");

            var root=new GameObject(DecorRoot);
            Undo.RegisterCreatedObjectUndo(root,"Add wall and ceiling decor");
            try
            {
                var wall=Group("Display Shelves",root.transform);
                var ceiling=Group("Ceiling Fixtures",root.transform);
                var train=Group("Miniature Train Display",wall);
                Shelf(new(3.78f,1.40f,-.98f),1.62f,.43f,90,train);
                var material=Mat("Kenney Train Palette",Color.white);
                material.SetTexture("_BaseMap",palette);
                material.SetFloat("_Smoothness",.16f);
                EditorUtility.SetDirty(material);
                for(int i=0;i<6;i++)
                    TrainPiece("track-single",new(3.75f,1.40f,-1.58f+i*.24f),.24f,material,train);
                TrainPiece("train-locomotive-a",new(3.75f,1.436f,-.66f),.24f,material,train);
                TrainPiece("train-carriage-wood",new(3.75f,1.436f,-1.35f),.24f,material,train);

                Shelf(new(-3.79f,1.71f,-2.02f),1.24f,.41f,90,wall);
                Place("PolyKitChildRoom","SpaceShip","Display Rocket",new(-3.78f,1.71f,-2.30f),.38f,Vector3.up,90,wall,true,rough);
                Place("PolyKitChildRoom","Penguin","Display Penguin",new(-3.78f,1.71f,-1.75f),.24f,Vector3.up,90,wall,true,rough);

                Shelf(new(-3.77f,2.36f,2.22f),1.14f,.45f,90,wall);
                Place("PolyKitChildRoom","Book_Set_2","Bedside Display Books",new(-3.78f,2.36f,2.0f),.20f,Vector3.up,90,wall,false,null);
                Place("KenneyFurniture","plantSmall2","Bedside Display Plant",new(-3.78f,2.36f,2.48f),.22f,Vector3.up,0,wall,false,null);

                Shelf(new(3.08f,1.66f,4.29f),1.22f,.41f,0,wall);
                Place("PolyKitChildRoom","Drum","Display Drum",new(2.86f,1.66f,4.29f),.28f,Vector3.up,0,wall,true,rough);
                Place("PolyKitChildRoom","Walkie_Talkie","Display Radio",new(3.33f,1.66f,4.29f),.23f,Vector3.up,0,wall,true,smooth);
                Shelf(new(.94f,2.08f,-4.28f),1.18f,.43f,0,wall);
                Place("PolyKitChildRoom","Camera","Display Toy Camera",new(.69f,2.08f,-4.27f),.20f,Vector3.up,180,wall,true,smooth);
                Place("KenneyFurniture","cardboardBoxClosed","Display Keepsake Box",new(1.16f,2.08f,-4.27f),.24f,Vector3.up,0,wall,true,rough);

                var fan=Place("KenneyFurniture","ceilingFan","Ceiling Fan",new(.35f,0,.60f),1.18f,Vector3.right,0,ceiling,true,smooth);
                fan.transform.position+=Vector3.up*(3.4f-BoundsOf(fan).max.y);
                Box("Painted Ceiling Batten",new(0,3.34f,-2.32f),new(7.96f,.12f,.28f),"Ivory Trim",Cream,rough,ceiling);
                Box("Painted Ceiling Batten",new(0,3.34f,2.86f),new(7.96f,.12f,.28f),"Ivory Trim",Cream,rough,ceiling);
                Box("Vent Frame",new(2.57f,3.37f,-1.23f),new(.90f,.06f,.51f),"Warm Ceiling Vent",Hex("DDD7C9"),smooth,ceiling);
                Box("Vent Inset",new(2.57f,3.332f,-1.23f),new(.79f,.022f,.40f),"Vent Shadow",Hex("697B7C"),porous,ceiling);
                for(int i=0;i<8;i++)
                    Box("Vent Slat",new(2.57f,3.314f,-1.40f+i*.049f),new(.78f,.015f,.025f),"Warm Ceiling Vent",Hex("DDD7C9"),null,ceiling);

                var cloud=Place("PolyKitChildRoom","Cushion_Cloud","Hanging Felt Cloud",new(-2.21f,2.58f,.85f),.62f,Vector3.forward,90,ceiling,false,null);
                var cb=BoundsOf(cloud);
                float cord=3.4f-cb.max.y;
                Box("Cloud Suspension",new(cb.center.x,cb.max.y+cord*.5f,cb.center.z),new(.007f,cord,.007f),"Ivory Trim",Cream,null,ceiling);

                Validate();
                EditorSceneManager.MarkSceneDirty(scene);
                Selection.activeGameObject=root;
            }
            catch
            {
                Undo.DestroyObjectImmediate(root);
                throw;
            }
        }

        private static Transform Group(string name,Transform parent)
        {
            var go=new GameObject(name);
            go.transform.SetParent(parent,false);
            return go.transform;
        }

        private static void Shelf(Vector3 top,float width,float depth,float yaw,Transform parent)
        {
            var shelf=Group("Wall Display Shelf",parent);
            shelf.SetPositionAndRotation(top,Quaternion.Euler(0,yaw,0));
            var board=Box("Maple Shelf",top,new(width,.065f,depth),"Display Maple",Hex("C2A17B"),rough,shelf);
            board.transform.localPosition=new Vector3(0,-.0325f,0);
            board.transform.localRotation=Quaternion.identity;
            // Выбираем заднюю кромку по ближайшей стене.
            var towardsWall=Mathf.Abs(top.x)>3 ? new Vector3(Mathf.Sign(top.x),0,0) : new Vector3(0,0,Mathf.Sign(top.z));
            float back=Mathf.Sign(Vector3.Dot(shelf.forward,towardsWall));
            foreach(float x in new[]{-.32f,.32f})
            {
                var bracket=Box("Shelf Bracket",top,new(.055f,.17f,.14f),"Ivory Trim",Cream,rough,shelf);
                bracket.transform.localPosition=new Vector3(width*x,-.148f,back*(depth*.5f-.07f));
                bracket.transform.localRotation=Quaternion.identity;
            }
        }

        private static void TrainPiece(string name,Vector3 bottom,float scale,Material material,Transform parent)
        {
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(TrainSource+name+".fbx");
            if(!source)throw new InvalidOperationException("Нет модели: "+name);
            var go=(GameObject)PrefabUtility.InstantiatePrefab(source);
            go.transform.SetParent(parent,false);
            go.transform.localScale*=scale;
            var b=BoundsOf(go);
            go.transform.position+=bottom-new Vector3(b.center.x,b.min.y,b.center.z);
            foreach(var r in go.GetComponentsInChildren<MeshRenderer>())
                r.sharedMaterials=Enumerable.Repeat(material,r.sharedMaterials.Length).ToArray();
            AddColliders(go,smooth);
        }
    }
}
