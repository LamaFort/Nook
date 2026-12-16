// SPEC: §11. Сводит дорожные эффекты, усилие троса и центрирование руля.
using UnityEngine;

namespace Nook
{
    public interface IForceFeedback
    {
        bool Send(float force);
        void Stop();
    }

    public sealed class SimulatorFFB : IForceFeedback
    {
        public float Latest { get; private set; }
        public bool Send(float force) { Latest = force; return true; }
        public void Stop() => Latest = 0f;
    }

    public sealed class ForceFeedbackController
    {
        private readonly IForceFeedback wheel;
        private readonly ControlSettings settings;
        private float force, phase;

        public ForceFeedbackController(IForceFeedback wheel, ControlSettings settings = null)
        {
            this.wheel = wheel;
            this.settings = settings ?? new ControlSettings();
        }

        public bool Step(float steering, float speed, SurfaceProfile surface, float tension, float pulse, float dt)
        {
            steering = float.IsFinite(steering) ? steering : 0f;
            speed = float.IsFinite(speed) ? speed : 0f;
            var tuning = settings.wheel;
            if (tuning.strength == 0f || tuning.forceLimit == 0f) { Stop(); return true; }
            phase = Mathf.Repeat(phase + 13f * dt, 1f);
            float roughness = 0f;
            if (surface)
            {
                roughness = Mathf.Sin(Time.fixedTime * surface.VibrationFrequency * 2f * Mathf.PI) * surface.VibrationAmplitude * Mathf.Clamp01(speed);
            }
            float target = (-.033f * steering * Mathf.Clamp01(speed + tension) * tuning.centering +
                roughness * .12f * tuning.road + Mathf.Sin(phase * 2f * Mathf.PI) *
                (pulse * .036f * tuning.events + tension * .01f * tuning.winch)) * tuning.strength;
            if (tuning.invert) target = -target;
            force = Mathf.Clamp(Mathf.MoveTowards(force, Mathf.Clamp(target, -tuning.forceLimit, tuning.forceLimit),
                tuning.response * dt), -tuning.forceLimit, tuning.forceLimit);
            return wheel.Send(force);
        }

        public void Stop()
        {
            wheel.Stop();
            force = phase = 0f;
        }
    }
}
