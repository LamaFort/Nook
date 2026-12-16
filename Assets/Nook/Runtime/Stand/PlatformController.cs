// SPEC: §10. Подготавливает ограниченную телеметрию движения для стенда.
using UnityEngine;

namespace Nook
{
    public readonly struct MotionCommand
    {
        public readonly Vector3 AnglesAndYawRate;
        public readonly Vector3 Acceleration;

        public MotionCommand(Vector3 anglesAndYawRate, Vector3 acceleration)
        {
            AnglesAndYawRate = anglesAndYawRate;
            Acceleration = acceleration;
        }
    }

    public interface IMotionPlatform
    {
        bool Ready { get; }
        bool Send(MotionCommand command);
        void Stop();
        void Calibrate();
    }

    public sealed class SimulatorPlatform : IMotionPlatform
    {
        public bool Ready => true;
        public MotionCommand Latest { get; private set; }
        public bool Send(MotionCommand command) { Latest = command; return true; }
        public void Stop() => Latest = default;
        public void Calibrate() => Stop();
    }

    // Shapes gameplay cues before the platform's filtering and safety limits.
    internal struct GameplayMotionCues
    {
        private const float DrivingGain = 1.75f;
        private const float WallGain = 2.25f;
        private const float LandingQuietTime = .18f;
        private const float LandingDuration = .32f;
        internal const float EventAmplitude = .16f * 1.25f;
        private const float LandingAmplitude = EventAmplitude * 1.15f;
        private float quietRemaining, landingRemaining;

        private static float WallWeight(float upY, bool supported) =>
            supported ? 1f - Mathf.InverseLerp(.25f, .77f, Mathf.Abs(upY)) : 0f;

        internal static float MovementGain(float upY, bool supported) =>
            Mathf.Lerp(DrivingGain, WallGain, WallWeight(upY, supported));

        internal static Vector3 OrientForWall(Vector3 angles, float upY, bool supported)
        {
            // Blend only the roll channel through the floor/wall and wall/ceiling transitions.
            angles.y *= 1f - 2f * WallWeight(upY, supported);
            return angles;
        }

        internal bool ShouldMute(bool falling, bool respawning, bool landed, float dt, out float landingHeave)
        {
            landingHeave = 0f;
            if (falling || respawning)
            {
                quietRemaining = LandingQuietTime;
                CancelLanding();
                return true;
            }

            if (landed)
            {
                quietRemaining = LandingQuietTime;
                landingRemaining = LandingDuration;
            }
            if (quietRemaining > 0f)
            {
                quietRemaining = Mathf.Max(0f, quietRemaining - dt);
                return true;
            }

            if (landingRemaining > 0f)
            {
                float phase = 1f - landingRemaining / LandingDuration;
                landingHeave = Mathf.Sin(phase * Mathf.PI) * LandingAmplitude;
                landingRemaining = Mathf.Max(0f, landingRemaining - dt);
            }
            return false;
        }

        internal void CancelLanding() => landingRemaining = 0f;
    }

    public sealed class PlatformController
    {
        private readonly IMotionPlatform platform;
        private readonly ControlSettings settings;
        private Vector3 angles, acceleration;

        public PlatformController(IMotionPlatform platform, ControlSettings settings = null)
        {
            this.platform = platform;
            this.settings = settings ?? new ControlSettings();
        }

        public bool Step(MotionCommand target, float dt)
        {
            var tuning = settings.motion;
            if (tuning.intensity == 0f) { Stop(); return true; }
            float alpha = 1f - Mathf.Exp(-dt / tuning.smoothing);
            var limits = new Vector3(tuning.pitchLimit, tuning.rollLimit, tuning.yawLimit);
            var rates = new Vector3(tuning.tiltSpeed, tuning.tiltSpeed, tuning.yawSpeed);
            for (int axis = 0; axis < 3; axis++)
            {
                float angle = Finite(target.AnglesAndYawRate[axis]) * tuning.intensity * tuning.gain[axis] *
                    (tuning.invert[axis] > .5f ? -1f : 1f);
                float limited = Mathf.Clamp(angle, -limits[axis], limits[axis]);
                angles[axis] = Mathf.Clamp(Mathf.MoveTowards(angles[axis], Mathf.Lerp(angles[axis], limited, alpha),
                    rates[axis] * dt), -limits[axis], limits[axis]);
                float accel = Finite(target.Acceleration[axis]) * tuning.intensity * tuning.accelerationGain[axis] *
                    (tuning.accelerationInvert[axis] > .5f ? -1f : 1f);
                limited = Mathf.Clamp(accel, -tuning.accelerationLimit, tuning.accelerationLimit);
                acceleration[axis] = Mathf.Clamp(Mathf.MoveTowards(acceleration[axis], Mathf.Lerp(acceleration[axis], limited, alpha),
                    tuning.accelerationSpeed * dt), -tuning.accelerationLimit, tuning.accelerationLimit);
            }
            return platform.Send(new MotionCommand(angles, acceleration));
        }

        internal const float AxisTestStep = 6f;
        internal const float AxisTestDuration = 6 * AxisTestStep;
        internal static readonly string[] AxisTestNames =
        {
            "Pitch · тангаж", "Roll · крен", "Yaw · рыскание",
            "Surge · продольное ускорение", "Sway · боковое ускорение", "Heave · вертикальное ускорение"
        };

        internal static MotionCommand AxisTestCommand(float elapsed, MotionSettings tuning)
        {
            int axis = Mathf.FloorToInt(elapsed / AxisTestStep);
            if (axis < 0 || axis >= AxisTestNames.Length) return default;

            const float frequency = 2f * Mathf.PI / 3f;
            float t = elapsed - axis * AxisTestStep;
            float fade = Mathf.Clamp01(Mathf.Min(t, AxisTestStep - t));
            float limit = axis switch { 0 => tuning.pitchLimit, 1 => tuning.rollLimit, 2 => tuning.yawLimit, _ => tuning.accelerationLimit };
            float rate = axis switch { 0 or 1 => tuning.tiltSpeed, 2 => tuning.yawSpeed, _ => tuning.accelerationSpeed };
            float referenceAmplitude = axis switch { 0 or 1 => 5f, 2 => 10f, _ => 2f };
            // The one-second fade also contributes to the rate of change.
            float amplitude = Mathf.Min(referenceAmplitude, Mathf.Min(limit, rate / (frequency + 1f)));
            float value = Mathf.Sin(t * frequency) * fade * amplitude;
            Vector3 angles = Vector3.zero;
            Vector3 acceleration = Vector3.zero;
            if (axis < 3)
                angles[axis] = value;
            else
                acceleration[axis == 3 ? 2 : axis == 4 ? 0 : 1] = value;
            return new MotionCommand(angles, acceleration);
        }

        public void Stop()
        {
            platform.Stop();
            angles = acceleration = Vector3.zero;
        }

        private static float Finite(float value) => float.IsFinite(value) ? value : 0f;
    }
}
