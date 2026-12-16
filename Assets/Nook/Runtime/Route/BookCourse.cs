using UnityEngine;

namespace Nook
{
    public sealed class BookCourse : MonoBehaviour
    {
        [SerializeField] private Transform start;
        [SerializeField] private Transform bridge;
        [SerializeField] private Transform exit;
        [SerializeField] private GameObject harpoon;

        internal Pose StartPose => new(start.position, start.rotation);
        internal bool OnBridge(Vector3 position) => Contains(bridge, position);
        internal bool AtExit(Vector3 position) => Contains(exit, position);
        internal void HideHarpoon() => harpoon.SetActive(false);

        private static bool Contains(Transform volume, Vector3 position)
        {
            var p = volume.InverseTransformPoint(position);
            return Mathf.Abs(p.x) < .5f && Mathf.Abs(p.y) < .5f && Mathf.Abs(p.z) < .5f;
        }
    }
}
