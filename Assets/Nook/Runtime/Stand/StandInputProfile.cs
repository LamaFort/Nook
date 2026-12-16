// SPEC: §3. Выбор источников ввода и кнопок стенда.
using UnityEngine;

namespace Nook
{
    [CreateAssetMenu(menuName = "Nook/Stand Input Profile")]
    public sealed class StandInputProfile : ScriptableObject
    {
        public bool useMoza = true;
        [Tooltip("Отдельный РУД TWCS, подключённый по USB.")]
        public bool useTwcs = true;
        [Min(0)] public int suctionButton;
        [Tooltip("Запасной профиль, если используется сама рукоятка T.16000M.")]
        public bool useT16000MStick;
        [Min(1)] public int fireButton = 1;
        [Min(1)] public int retractButton = 2;
        [Min(1)] public int payOutButton = 3;
        [Tooltip("Привязки РУДа из Input Debugger. Для двух раздельных осей задайте Aim X и Aim Y.")]
        public InputMapper.StandBinding[] bindings = System.Array.Empty<InputMapper.StandBinding>();
        public string aimX;
        public string aimY;
    }
}
