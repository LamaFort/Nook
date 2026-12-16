using System;
using UnityEngine;

namespace Nook
{
    [Serializable]
    public sealed class AxisSettings
    {
        public float steeringDeadZone = .05f, pedalDeadZone = .02f, aimDeadZone = .05f;
        public float steeringGain = 1f, steeringCurve = 1f, throttleGain = 1f, brakeGain = 1f;
        public float aimX = 1f, aimY = 1f;
        public bool invertSteering, invertThrottle, invertBrake, invertAimX, invertAimY;
        public float reelSpeed = .30f, payoutSpeed = .40f, throttleBoost = .45f;
    }

    // One scale per physical quantity, shared by the sliders, defaults and saved profiles.
    internal readonly struct StandRange
    {
        internal readonly float Min, Max, Step;
        internal readonly string Format;
        internal float Midpoint => Min + (Max - Min) * .5f;

        private StandRange(float min, float max, float step, string format)
        {
            Min = min;
            Max = max;
            Step = step;
            Format = format;
        }

        internal float Validate(float value) => float.IsFinite(value) ? Mathf.Clamp(value, Min, Max) : Midpoint;

        internal static readonly StandRange Gain = new(0f, 2f, .05f, "P0");
        internal static readonly StandRange Smoothing = new(.05f, 1f, .005f, "F3");
        internal static readonly StandRange TiltLimit = new(0f, 15f, .5f, "F1");
        internal static readonly StandRange YawLimit = new(0f, 60f, 1f, "F0");
        internal static readonly StandRange AccelerationLimit = new(0f, 3f, .1f, "F1");
        internal static readonly StandRange TiltSpeed = new(.5f, 45f, .25f, "F2");
        internal static readonly StandRange YawSpeed = new(1f, 180f, .5f, "F1");
        internal static readonly StandRange AccelerationSpeed = new(.1f, 10f, .05f, "F2");
        internal static readonly StandRange ForceLimit = new(0f, 1f, .01f, "P0");
        internal static readonly StandRange Response = new(.05f, 2f, .025f, "F3");
    }

    [Serializable]
    public sealed class MotionSettings
    {
        public float intensity = StandRange.Gain.Midpoint, smoothing = StandRange.Smoothing.Midpoint;
        public Vector3 gain = Vector3.one * StandRange.Gain.Midpoint;
        public Vector3 accelerationGain = Vector3.one * StandRange.Gain.Midpoint;
        public Vector3 invert, accelerationInvert;
        public float pitchLimit = StandRange.TiltLimit.Midpoint, rollLimit = StandRange.TiltLimit.Midpoint;
        public float yawLimit = StandRange.YawLimit.Midpoint;
        public float tiltSpeed = StandRange.TiltSpeed.Midpoint, yawSpeed = StandRange.YawSpeed.Midpoint;
        public float accelerationLimit = StandRange.AccelerationLimit.Midpoint;
        public float accelerationSpeed = StandRange.AccelerationSpeed.Midpoint;
        public float roadVibration = StandRange.Gain.Midpoint, eventVibration = StandRange.Gain.Midpoint;
    }

    [Serializable]
    public sealed class WheelFeedbackSettings
    {
        public float strength = StandRange.Gain.Midpoint;
        public float forceLimit = StandRange.ForceLimit.Midpoint, response = StandRange.Response.Midpoint;
        public float centering = StandRange.Gain.Midpoint, road = StandRange.Gain.Midpoint;
        public float winch = StandRange.Gain.Midpoint, events = StandRange.Gain.Midpoint;
        public bool invert;
    }

    [Serializable]
    public sealed class ControlSettings
    {
        internal const string Preference = "Nook.ControlSettings.v1";
        public AxisSettings axes = new();
        public MotionSettings motion = new();
        public WheelFeedbackSettings wheel = new();

        internal static ControlSettings Load()
        {
            var settings = new ControlSettings();
            string saved = PlayerPrefs.GetString(Preference);
            if (!string.IsNullOrEmpty(saved))
            {
                try { JsonUtility.FromJsonOverwrite(saved, settings); }
                catch (ArgumentException) { return new ControlSettings(); }
            }
            settings.Validate();
            return settings;
        }

        internal void Save()
        {
            Validate();
            PlayerPrefs.SetString(Preference, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }

        private void Validate()
        {
            axes ??= new AxisSettings();
            motion ??= new MotionSettings();
            wheel ??= new WheelFeedbackSettings();
            axes.steeringDeadZone = Limit(axes.steeringDeadZone, 0f, .5f, .05f);
            axes.pedalDeadZone = Limit(axes.pedalDeadZone, 0f, .5f, .02f);
            axes.aimDeadZone = Limit(axes.aimDeadZone, 0f, .5f, .05f);
            axes.steeringGain = Limit(axes.steeringGain, .25f, 3f, 1f);
            axes.steeringCurve = Limit(axes.steeringCurve, .5f, 3f, 1f);
            axes.throttleGain = Limit(axes.throttleGain, .25f, 2f, 1f);
            axes.brakeGain = Limit(axes.brakeGain, .25f, 2f, 1f);
            axes.aimX = Limit(axes.aimX, .1f, 3f, 1f);
            axes.aimY = Limit(axes.aimY, .1f, 3f, 1f);
            axes.reelSpeed = Limit(axes.reelSpeed, .05f, 1f, .30f);
            axes.payoutSpeed = Limit(axes.payoutSpeed, .05f, 1f, .40f);
            axes.throttleBoost = Limit(axes.throttleBoost, 0f, 1f, .45f);
            motion.intensity = StandRange.Gain.Validate(motion.intensity);
            motion.smoothing = StandRange.Smoothing.Validate(motion.smoothing);
            motion.gain = Gains(motion.gain);
            motion.accelerationGain = Gains(motion.accelerationGain);
            motion.invert = Inversions(motion.invert);
            motion.accelerationInvert = Inversions(motion.accelerationInvert);
            motion.pitchLimit = StandRange.TiltLimit.Validate(motion.pitchLimit);
            motion.rollLimit = StandRange.TiltLimit.Validate(motion.rollLimit);
            motion.yawLimit = StandRange.YawLimit.Validate(motion.yawLimit);
            motion.tiltSpeed = StandRange.TiltSpeed.Validate(motion.tiltSpeed);
            motion.yawSpeed = StandRange.YawSpeed.Validate(motion.yawSpeed);
            motion.accelerationLimit = StandRange.AccelerationLimit.Validate(motion.accelerationLimit);
            motion.accelerationSpeed = StandRange.AccelerationSpeed.Validate(motion.accelerationSpeed);
            motion.roadVibration = StandRange.Gain.Validate(motion.roadVibration);
            motion.eventVibration = StandRange.Gain.Validate(motion.eventVibration);
            wheel.strength = StandRange.Gain.Validate(wheel.strength);
            wheel.forceLimit = StandRange.ForceLimit.Validate(wheel.forceLimit);
            wheel.response = StandRange.Response.Validate(wheel.response);
            wheel.centering = StandRange.Gain.Validate(wheel.centering);
            wheel.road = StandRange.Gain.Validate(wheel.road);
            wheel.winch = StandRange.Gain.Validate(wheel.winch);
            wheel.events = StandRange.Gain.Validate(wheel.events);
        }

        private static Vector3 Gains(Vector3 value) => new(StandRange.Gain.Validate(value.x),
            StandRange.Gain.Validate(value.y), StandRange.Gain.Validate(value.z));

        private static Vector3 Inversions(Vector3 value) => new(Limit(value.x, 0f, 1f, 0f),
            Limit(value.y, 0f, 1f, 0f), Limit(value.z, 0f, 1f, 0f));

        private static float Limit(float value, float min, float max, float fallback) =>
            float.IsFinite(value) ? Mathf.Clamp(value, min, max) : fallback;
    }
}
