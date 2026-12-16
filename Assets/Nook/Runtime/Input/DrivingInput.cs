// Ответственность: контракт действий игрока, независимый от физических устройств.
// SPEC: §3, §14
using UnityEngine;

namespace Nook
{
    /// <summary>Неизменяемое состояние управляющих действий на текущем кадре.</summary>
    public readonly struct DrivingInput
    {
        /// <summary>Поворот в диапазоне −1…1.</summary>
        public readonly float Steer;
        /// <summary>Газ в диапазоне 0…1.</summary>
        public readonly float Throttle;
        /// <summary>Торможение и запрос заднего хода в диапазоне 0…1.</summary>
        public readonly float Brake;
        /// <summary>Двухкоординатное направление управления прицелом.</summary>
        public readonly Vector2 WinchAim;
        /// <summary>Фронт нажатия выстрела или возврата.</summary>
        public readonly bool WinchFireOrReturn;
        /// <summary>Удержание намотки.</summary>
        public readonly bool WinchRetract;
        /// <summary>Удержание размотки.</summary>
        public readonly bool WinchPayOut;
        /// <summary>Фронт нажатия переключателя присоски.</summary>
        public readonly bool SuctionToggle;

        /// <summary>Создаёт состояние действий с ограничением диапазонов.</summary>
        public DrivingInput(float steer, float throttle, float brake, Vector2 aim = default,
            bool fire = false, bool retract = false, bool payOut = false, bool suction = false)
        {
            Steer = Mathf.Clamp(steer, -1f, 1f);
            Throttle = Mathf.Clamp01(throttle);
            Brake = Mathf.Clamp01(brake);
            WinchAim = aim;
            WinchFireOrReturn = fire;
            WinchRetract = retract;
            WinchPayOut = payOut;
            SuctionToggle = suction;
        }
    }

    /// <summary>Предоставляет действия игрока без зависимости от осей конкретного устройства.</summary>
    public interface IDrivingInput
    {
        /// <summary>Состояние выбранного источника ввода.</summary>
        DrivingInput Current { get; }
    }
}
