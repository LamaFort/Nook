using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Nook.Editor
{
    public static partial class NookRoomBuilder
    {
        /// <summary>Добавляет свободные опоры к текущей расстановке комнаты.</summary>
        [MenuItem("Nook/Room/Add Route Supports")]
        public static void AddRouteSupports()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Откройте NookRoom в режиме редактирования.");
            const string name = "06 Route Supports";
            if (GameObject.Find(name)) throw new InvalidOperationException("Опоры уже добавлены.");
            rough = AssetDatabase.LoadAssetAtPath<SurfaceProfile>("Assets/Nook/Surfaces/Rough.asset");
            if (!rough) throw new InvalidOperationException("Нет профиля Rough.");
            var root = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(root, "Add route supports");
            try
            {
                Shelf(new(-3.75f,1.28f,-.49f),1.14f,.49f,90,root.transform);
                Shelf(new(-3.76f,2.66f,.81f),1.53f,.47f,90,root.transform);
                Shelf(new(-1.05f,1.44f,4.27f),.84f,.45f,0,root.transform);
                Shelf(new(3.02f,2.63f,4.27f),1.25f,.45f,0,root.transform);
                Shelf(new(3.74f,2.24f,-3.05f),1.55f,.51f,90,root.transform);
                Shelf(new(3.75f,1.28f,3.48f),1.05f,.49f,90,root.transform);
                Shelf(new(2.67f,1.18f,-4.25f),1.37f,.49f,0,root.transform);
                Shelf(new(-.62f,2.74f,-4.26f),1.12f,.47f,0,root.transform);

                var hanging = Group("Suspended Wooden Platform",root.transform);
                Box("Platform Deck",new(1.83f,2.61f,1.62f),new(1.22f,.09f,.61f),
                    "Display Maple",Hex("C2A17B"),rough,hanging);
                foreach (float x in new[]{1.29f,2.37f})
                foreach (float z in new[]{1.36f,1.88f})
                {
                    Box("Suspension Rod",new(x,3.025f,z),new(.024f,.75f,.024f),
                        "Support Metal",Hex("758484"),rough,hanging);
                    Box("Ceiling Mount",new(x,3.375f,z),new(.10f,.05f,.10f),
                        "Ivory Trim",Cream,rough,hanging);
                }
                var workshop = AssetDatabase.LoadAssetAtPath<GameObject>(Art + "/WorkshopRoute.prefab");
                PrefabUtility.InstantiatePrefab(workshop, root.transform);
                Validate();
                EditorSceneManager.MarkSceneDirty(scene);
            }
            catch
            {
                Undo.DestroyObjectImmediate(root);
                throw;
            }
        }
    }
}
