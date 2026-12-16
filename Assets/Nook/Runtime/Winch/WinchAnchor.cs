using UnityEngine;

namespace Nook
{
    /// <summary>Точка зацепа. Необязательная опора задаёт целевую плоскость для перехода.</summary>
    public sealed class WinchAnchor : MonoBehaviour
    {
        [SerializeField] private Collider support;
        [SerializeField] private bool guideOntoShelf;
        [SerializeField] private bool assistFromAdjacentShelf;
        [SerializeField] private Transform movable;
        [SerializeField] private Vector3 travel;
        [SerializeField] private Vector3 rotationTravel;
        private float moved;
        private Vector3 start;
        private Quaternion startRotation;
        private Renderer marker;
        private MaterialPropertyBlock highlight;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        public Collider Support => support;
        internal Vector3 VisualPoint => guideOntoShelf && marker ? marker.transform.position : transform.position;
        internal bool GuidesOntoShelf => guideOntoShelf;
        internal bool AssistsFromAdjacentShelf => assistFromAdjacentShelf;
        public bool IsInteractable => movable != null;
        public float TravelProgress => moved;

        private void Awake()
        {
            marker = GetComponentInChildren<Renderer>();
            CaptureStart();
        }

        /// <summary>Задаёт целевую плоскость или скриптовое перемещение предмета в локальных координатах.</summary>
        public void Configure(Collider plane, Transform item = null, Vector3 offset = default)
        {
            support = plane;
            movable = item;
            travel = offset;
            rotationTravel = Vector3.zero;
            CaptureStart();
        }

        private void CaptureStart()
        {
            if (!movable) return;
            start = movable.localPosition;
            startRotation = movable.localRotation;
        }

        internal void SetHighlighted(bool value)
        {
            if (!marker) return;
            highlight ??= new MaterialPropertyBlock();
            marker.GetPropertyBlock(highlight);
            highlight.SetColor(BaseColor, value ? new Color(.55f, 1f, .71f) : marker.sharedMaterial.GetColor(BaseColor));
            marker.SetPropertyBlock(highlight);
        }

        internal void Pull(float metres)
        {
            if (!isActiveAndEnabled || !movable || travel.sqrMagnitude < .0001f) return;
            moved = Mathf.Clamp01(moved + metres / travel.magnitude);
            if (rotationTravel == Vector3.zero)
                movable.localPosition = start + travel * moved;
            else
                movable.localRotation = startRotation * Quaternion.Euler(rotationTravel * moved);
        }
    }
}
