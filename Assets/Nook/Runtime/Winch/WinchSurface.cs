using UnityEngine;

namespace Nook
{
    /// <summary>Разрешает крюку закрепиться в точке попадания на объекте.</summary>
    public sealed class WinchSurface : MonoBehaviour
    {
        [SerializeField] private bool allowHook = true;
        // A composite prop can be hooked on its sides and support the wheels on its lid.
        [SerializeField] private Collider landingSurface;
        internal Collider LandingSurface => landingSurface;
        public bool AllowsHook => isActiveAndEnabled && allowHook;
    }
}
