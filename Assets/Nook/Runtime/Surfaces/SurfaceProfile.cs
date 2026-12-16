// Ответственность: параметры сцепления, сопротивления и допуска присоски.
// SPEC: §5
using UnityEngine;

namespace Nook
{
    /// <summary>Категория поверхности.</summary>
    public enum SurfaceKind
    {
        /// <summary>Гладкая поверхность.</summary>
        Smooth,
        /// <summary>Шершавая поверхность.</summary>
        Rough,
        /// <summary>Пористая поверхность, не допускающая присоску.</summary>
        Porous
    }

    /// <summary>Редактируемый набор физических и сенсорных параметров поверхности.</summary>
    [CreateAssetMenu(menuName = "Nook/Surface Profile")]
    public sealed class SurfaceProfile : ScriptableObject
    {
        [SerializeField] private SurfaceKind kind;
        [SerializeField, Min(0f)] private float grip = 1f;
        [SerializeField, Min(0f)] private float drag = 0.5f;
        [SerializeField, Range(0.05f, 1f)] private float speedFactor = 1f;
        [SerializeField, Min(0f)] private float vibrationFreq;
        [SerializeField, Range(0f, 1f)] private float vibrationAmp;
        [SerializeField] private AudioClip soundProfile;
        [SerializeField] private bool suctionAllowed = true;

        /// <summary>Категория материала.</summary>
        public SurfaceKind Kind => kind;
        /// <summary>Множитель бокового сцепления.</summary>
        public float Grip => grip;
        /// <summary>Сопротивление качению, с⁻¹.</summary>
        public float Drag => drag;
        /// <summary>Множитель максимальной скорости.</summary>
        public float SpeedFactor => speedFactor;
        /// <summary>Частота сигнала вибрации, Гц.</summary>
        public float VibrationFrequency => vibrationFreq;
        /// <summary>Нормированная амплитуда сигнала вибрации.</summary>
        public float VibrationAmplitude => vibrationAmp;
        /// <summary>Звук качения, если назначен.</summary>
        public AudioClip SoundProfile => soundProfile;
        /// <summary>Присоска всегда запрещена на пористых поверхностях.</summary>
        public bool SuctionAllowed => kind != SurfaceKind.Porous && suctionAllowed;

        /// <summary>Задаёт профиль при воспроизводимом создании тестовой сцены.</summary>
        public void Configure(SurfaceKind category, float lateralGrip, float rollingDrag, float speed, float frequency, float amplitude)
        {
            kind = category; grip = Mathf.Max(0f, lateralGrip); drag = Mathf.Max(0f, rollingDrag);
            speedFactor = Mathf.Clamp(speed, 0.05f, 1f); vibrationFreq = Mathf.Max(0f, frequency);
            vibrationAmp = Mathf.Clamp01(amplitude); suctionAllowed = category != SurfaceKind.Porous;
        }
    }
}
