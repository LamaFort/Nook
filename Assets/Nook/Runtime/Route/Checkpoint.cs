using UnityEngine;

namespace Nook
{
    /// <summary>Запоминает точку возврата при въезде машинки в триггер.</summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class Checkpoint : MonoBehaviour
    {
        [SerializeField, Tooltip("Положение и ориентация шасси над опорой при возврате.")]
        private Transform returnPoint;

        private void Reset() => GetComponent<BoxCollider>().isTrigger = true;

        private void OnTriggerEnter(Collider other)
        {
            if (!isActiveAndEnabled || !other.attachedRigidbody ||
                !other.attachedRigidbody.TryGetComponent<CarController>(out var car)) return;
            var point = returnPoint ? returnPoint : transform;
            car.SetCheckpoint(new Pose(point.position, point.rotation));
        }
    }
}
