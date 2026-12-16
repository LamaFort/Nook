using UnityEngine;

namespace Nook
{
    public sealed class CeilingFanRotor : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float degreesPerSecond = 36f;

        private void Update() =>
            transform.Rotate(Vector3.up, degreesPerSecond * Time.unscaledDeltaTime, Space.Self);
    }
}
