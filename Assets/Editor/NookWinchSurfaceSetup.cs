using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Nook.Editor
{
    public static class NookWinchSurfaceSetup
    {
        [MenuItem("Nook/Setup/7. Enable Room Hook Surfaces")]
        public static void Install()
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != NookRoomBuilder.ScenePath)
                throw new System.InvalidOperationException("Откройте NookRoom вне Play Mode.");

            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == "M3 Winch Targets")
                {
                    root.SetActive(false);
                    continue;
                }
                if (root.GetComponent<CarController>()) continue;
                foreach (var collider in root.GetComponentsInChildren<Collider>(true))
                {
                    if (!collider.isTrigger && collider.gameObject.layer == 0 && !collider.GetComponent<WinchSurface>())
                        collider.gameObject.AddComponent<WinchSurface>();
                }
                foreach (var mesh in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!mesh.sharedMesh || !mesh.GetComponent<MeshRenderer>() || mesh.GetComponentInParent<Rigidbody>() ||
                        mesh.GetComponentInParent<Collider>() || mesh.GetComponent<WinchSurface>()) continue;

                    mesh.gameObject.AddComponent<WinchSurface>();
                    var target = new GameObject("Hook Query") { layer = 1 };
                    target.transform.SetParent(mesh.transform, false);
                    var collider = target.AddComponent<MeshCollider>();
                    collider.sharedMesh = mesh.sharedMesh;
                    collider.excludeLayers = ~0;
                }
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
