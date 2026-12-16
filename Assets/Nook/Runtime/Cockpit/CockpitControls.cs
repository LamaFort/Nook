using UnityEngine;

namespace Nook
{
    /// <summary>Анимирует органы управления салона вокруг осей импортированной модели.</summary>
    public sealed class CockpitControls : MonoBehaviour
    {
        internal const float SteeringLockDegrees = 90f;

        [SerializeField] private Transform steeringWheel;
        [SerializeField] private Transform brakePedal;
        [SerializeField] private Transform acceleratorPedal;
        private Quaternion steeringRest;
        private Quaternion brakeRest;
        private Quaternion acceleratorRest;

        private void Awake()
        {
            if (steeringWheel) steeringRest = steeringWheel.localRotation;
            if (brakePedal) brakeRest = brakePedal.localRotation;
            if (acceleratorPedal) acceleratorRest = acceleratorPedal.localRotation;
        }

        internal void Animate(float steer, DrivingInput controls)
        {
            if (steeringWheel) steeringWheel.localRotation = steeringRest * Quaternion.AngleAxis(SteeringLockDegrees * steer, Vector3.up);
            if (brakePedal) brakePedal.localRotation = brakeRest * Quaternion.AngleAxis(10f * controls.Brake, Vector3.right);
            if (acceleratorPedal) acceleratorPedal.localRotation = acceleratorRest * Quaternion.AngleAxis(10f * controls.Throttle, Vector3.right);
        }
    }
}
