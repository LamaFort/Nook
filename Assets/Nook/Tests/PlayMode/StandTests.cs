using NUnit.Framework;
using UnityEngine;

namespace Nook.Tests
{
    public sealed class StandTests
    {
        [Test]
        public void DriveGainIsHigherOnTheFloorAndRisesSmoothlyOntoASupportedWall()
        {
            Assert.That(GameplayMotionCues.MovementGain(1f, true), Is.EqualTo(1.25f * 1.4f).Within(.0001f));
            Assert.That(GameplayMotionCues.MovementGain(0f, true), Is.EqualTo(1.25f * 1.8f).Within(.0001f));
            Assert.That(GameplayMotionCues.MovementGain(.51f, true), Is.EqualTo(2f).Within(.0001f));
            Assert.That(GameplayMotionCues.MovementGain(0f, false), Is.EqualTo(1.75f));
        }

        [TestCase(-6f)]
        [TestCase(6f)]
        public void WallOnlyReversesRollAndKeepsUserInversion(float roll)
        {
            var input = new Vector3(3f, roll, -5f);
            var wall = GameplayMotionCues.OrientForWall(input, 0f, true);
            Assert.That(wall, Is.EqualTo(new Vector3(3f, -roll, -5f)));
            Assert.That(GameplayMotionCues.OrientForWall(input, .51f, true).y, Is.EqualTo(0f).Within(.0001f));
            Assert.That(GameplayMotionCues.OrientForWall(input, 1f, true), Is.EqualTo(input));
            Assert.That(GameplayMotionCues.OrientForWall(input, -1f, true), Is.EqualTo(input));
            Assert.That(GameplayMotionCues.OrientForWall(input, 0f, false), Is.EqualTo(input));

            var settings = new ControlSettings();
            settings.motion.invert = Vector3.up;
            var simulator = new SimulatorPlatform();
            new PlatformController(simulator, settings).Step(new MotionCommand(wall, Vector3.zero), .02f);
            Assert.That(simulator.Latest.AnglesAndYawRate.y * roll, Is.Positive);
        }

        [Test]
        public void LandingCueWaitsForNeutralWindowAndPeaksAtFifteenPercentAboveTheStandardEvent()
        {
            var cues = new GameplayMotionCues();
            const float dt = .02f;
            Assert.That(cues.ShouldMute(true, false, false, dt, out float heave), Is.True);
            Assert.That(heave, Is.Zero);

            for (int tick = 0; tick < 9; tick++)
            {
                Assert.That(cues.ShouldMute(false, false, tick == 0, dt, out heave), Is.True);
                Assert.That(heave, Is.Zero);
            }

            float peak = 0f;
            for (int tick = 0; tick < 24; tick++)
            {
                cues.ShouldMute(false, false, false, dt, out heave);
                peak = Mathf.Max(peak, heave);
            }
            Assert.That(peak, Is.EqualTo(GameplayMotionCues.EventAmplitude * 1.15f).Within(.0001f));
            Assert.That(heave, Is.Zero);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RespawnOrNewFallCancelsPendingLandingCue(bool respawn)
        {
            var cues = new GameplayMotionCues();
            const float dt = .02f;
            cues.ShouldMute(false, false, true, dt, out _);
            Assert.That(cues.ShouldMute(!respawn, respawn, false, dt, out float heave), Is.True);
            Assert.That(heave, Is.Zero);
            for (int tick = 0; tick < 30; tick++)
            {
                cues.ShouldMute(false, false, false, dt, out heave);
                Assert.That(heave, Is.Zero);
            }
        }

        [Test]
        public void AxisTestSweepsAllSixChannelsIndividuallyAndReturnsToNeutral()
        {
            var tuning = new MotionSettings { pitchLimit = 3f, rollLimit = .4f, invert = Vector3.up };
            int[] vectorOrder = { 0, 1, 2, 5, 3, 4 };
            float[] rates = { tuning.tiltSpeed, tuning.tiltSpeed, tuning.yawSpeed,
                tuning.accelerationSpeed, tuning.accelerationSpeed, tuning.accelerationSpeed };
            float[] largestPositive = new float[6];
            float[] largestNegative = new float[6];
            float[] previous = new float[6];
            for (int tick = 0; tick <= 3600; tick++)
            {
                var command = PlatformController.AxisTestCommand(tick / 100f, tuning);
                int active = tick / 600;
                for (int channel = 0; channel < 6; channel++)
                {
                    int component = vectorOrder[channel];
                    float value = component < 3 ? command.AnglesAndYawRate[component] : command.Acceleration[component - 3];
                    if (channel != active) Assert.That(value, Is.Zero);
                    Assert.That(Mathf.Abs(value - previous[channel]), Is.LessThanOrEqualTo(rates[channel] * .01f + .0001f));
                    largestPositive[channel] = Mathf.Max(largestPositive[channel], value);
                    largestNegative[channel] = Mathf.Min(largestNegative[channel], value);
                    previous[channel] = value;
                }
            }

            Assert.That(largestPositive, Is.EqualTo(new[] { 3f, .4f, 10f, 1.5f, 1.5f, 1.5f }).Within(.001f));
            Assert.That(largestNegative, Is.EqualTo(new[] { -3f, -.4f, -10f, -1.5f, -1.5f, -1.5f }).Within(.001f));

            var test = PlatformController.AxisTestCommand(2f, tuning);
            tuning.intensity = 0f;
            tuning.gain = Vector3.zero;
            Assert.That(PlatformController.AxisTestCommand(2f, tuning).AnglesAndYawRate, Is.EqualTo(test.AnglesAndYawRate));
            tuning.accelerationLimit = 0f;
            Assert.That(PlatformController.AxisTestCommand(20f, tuning).Acceleration, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void MotionTuningControlsRatesDirectionsLimitsAndZeroOutput()
        {
            var settings = new ControlSettings();
            settings.motion.smoothing = .05f;
            settings.motion.tiltSpeed = 1f;
            settings.motion.yawSpeed = 2f;
            settings.motion.accelerationSpeed = .5f;
            settings.motion.invert = new Vector3(1f, 0f, 0f);
            settings.motion.accelerationInvert = new Vector3(0f, 0f, 1f);
            var simulator = new SimulatorPlatform();
            var controller = new PlatformController(simulator, settings);
            var target = new MotionCommand(Vector3.one * 20f, Vector3.one * 20f);
            controller.Step(target, .02f);
            Assert.That(simulator.Latest.AnglesAndYawRate.x, Is.EqualTo(-.02f).Within(.0001f));
            Assert.That(simulator.Latest.AnglesAndYawRate.z, Is.EqualTo(.04f).Within(.0001f));
            Assert.That(simulator.Latest.Acceleration.z, Is.EqualTo(-.01f).Within(.0001f));
            for (int i = 0; i < 100; i++) controller.Step(target, .02f);
            settings.motion.pitchLimit = .1f;
            settings.motion.accelerationLimit = .05f;
            controller.Step(target, .02f);
            Assert.That(Mathf.Abs(simulator.Latest.AnglesAndYawRate.x), Is.LessThanOrEqualTo(.1f));
            Assert.That(Mathf.Abs(simulator.Latest.Acceleration.z), Is.LessThanOrEqualTo(.05f));
            settings.motion.intensity = 0f;
            controller.Step(target, .02f);
            Assert.That(simulator.Latest.AnglesAndYawRate, Is.EqualTo(Vector3.zero));
            Assert.That(simulator.Latest.Acceleration, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void WheelTuningChangesDirectionAndImmediatelyHonoursLoweredLimit()
        {
            var settings = new ControlSettings();
            settings.wheel.invert = true;
            var simulator = new SimulatorFFB();
            var controller = new ForceFeedbackController(simulator, settings);
            controller.Step(1f, 1f, null, 0f, 0f, .02f);
            Assert.That(simulator.Latest, Is.GreaterThan(0f));
            settings.wheel.forceLimit = .001f;
            controller.Step(1f, 1f, null, 0f, 0f, .02f);
            Assert.That(simulator.Latest, Is.EqualTo(.001f).Within(.00001f));
            settings.wheel.strength = 0f;
            controller.Step(1f, 1f, null, 0f, 0f, .02f);
            Assert.That(simulator.Latest, Is.Zero);
        }

        [Test]
        public void StandDefaultsUseTheCenterTickOfEveryScale()
        {
            var profile = new ControlSettings();
            var m = profile.motion;
            var w = profile.wheel;
            Assert.That(new[] { m.intensity, m.gain.x, m.gain.y, m.gain.z,
                m.accelerationGain.x, m.accelerationGain.y, m.accelerationGain.z,
                m.roadVibration, m.eventVibration, w.strength, w.centering, w.road, w.winch, w.events },
                Is.All.EqualTo(1f));
            Assert.That(new[] { m.smoothing, m.tiltSpeed, m.yawSpeed, m.accelerationSpeed, m.pitchLimit,
                m.rollLimit, m.yawLimit, m.accelerationLimit, w.forceLimit, w.response },
                Is.EqualTo(new[] { .525f, 22.75f, 90.5f, 5.05f, 7.5f, 7.5f, 30f, 1.5f, .5f, 1.025f }).Within(.00001f));
            foreach (var scale in new[] { StandRange.Gain, StandRange.Smoothing, StandRange.TiltLimit,
                StandRange.YawLimit, StandRange.AccelerationLimit, StandRange.TiltSpeed, StandRange.YawSpeed,
                StandRange.AccelerationSpeed, StandRange.ForceLimit, StandRange.Response })
            {
                float ticks = (scale.Max - scale.Min) / scale.Step;
                Assert.That(ticks / 2f, Is.EqualTo(Mathf.Round(ticks / 2f)).Within(.0001f));
                Assert.That(scale.Validate(float.NaN), Is.EqualTo(scale.Midpoint));
                Assert.That(scale.Validate(float.PositiveInfinity), Is.EqualTo(scale.Midpoint));
            }
        }

        [Test]
        public void SavedControlSettingsRecoverFromInvalidAndPartialData()
        {
            string prior = PlayerPrefs.GetString(ControlSettings.Preference);
            try
            {
                PlayerPrefs.SetString(ControlSettings.Preference, "{\"axes\":{\"steeringGain\":2},\"motion\":{\"tiltSpeed\":999}}");
                var settings = ControlSettings.Load();
                Assert.That(settings.axes.steeringGain, Is.EqualTo(2f));
                Assert.That(settings.axes.reelSpeed, Is.EqualTo(.30f));
                Assert.That(settings.motion.tiltSpeed, Is.EqualTo(45f));
                Assert.That(settings.motion.smoothing, Is.EqualTo(.525f).Within(.00001f));
                settings.motion.smoothing = .18f;
                settings.wheel.forceLimit = .05f;
                settings.wheel.response = .25f;
                settings.Save();
                var restored = ControlSettings.Load();
                Assert.That(restored.motion.smoothing, Is.EqualTo(.18f));
                Assert.That(restored.wheel.forceLimit, Is.EqualTo(.05f));
                Assert.That(restored.wheel.response, Is.EqualTo(.25f));
                PlayerPrefs.SetString(ControlSettings.Preference, "invalid");
                var defaults = ControlSettings.Load();
                Assert.That(defaults.axes.steeringGain, Is.EqualTo(1f));
                Assert.That(defaults.wheel.forceLimit, Is.EqualTo(.5f));
            }
            finally
            {
                if (string.IsNullOrEmpty(prior)) PlayerPrefs.DeleteKey(ControlSettings.Preference);
                else PlayerPrefs.SetString(ControlSettings.Preference, prior);
                PlayerPrefs.Save();
            }
        }

        [Test]
        public void MotionOutputLimitsImpulseAndReturnsToNeutral()
        {
            var simulator = new SimulatorPlatform();
            var controller = new PlatformController(simulator);
            var impact = new MotionCommand(new Vector3(45f, -30f, 120f), new Vector3(20f, -12f, 6f));
            const float dt = .02f;
            Assert.That(controller.Step(impact, dt), Is.True);
            var maxAngles = new Vector3(7.5f, -7.5f, 30f);
            var maxAcceleration = new Vector3(1.5f, -1.5f, 1.5f);
            float firstStep = 1f - Mathf.Exp(-dt / .525f);
            Assert.That(Vector3.Distance(simulator.Latest.AnglesAndYawRate, maxAngles * firstStep), Is.LessThan(.0001f));
            Assert.That(Vector3.Distance(simulator.Latest.Acceleration, maxAcceleration * firstStep), Is.LessThan(.0001f));
            for (int tick = 0; tick < 320; tick++)
            {
                var previous = simulator.Latest;
                controller.Step(impact, dt);
                for (int axis = 0; axis < 3; axis++)
                {
                    float angle = simulator.Latest.AnglesAndYawRate[axis];
                    float acceleration = simulator.Latest.Acceleration[axis];
                    Assert.That(Mathf.Abs(angle), Is.LessThanOrEqualTo(Mathf.Abs(maxAngles[axis])));
                    Assert.That(Mathf.Abs(acceleration), Is.LessThanOrEqualTo(1.5f));
                    Assert.That(Mathf.Abs(angle - previous.AnglesAndYawRate[axis]),
                        Is.LessThanOrEqualTo((axis == 2 ? 90.5f : 22.75f) * dt + .00001f));
                    Assert.That(Mathf.Abs(acceleration - previous.Acceleration[axis]), Is.LessThanOrEqualTo(5.05f * dt + .00001f));
                }
            }
            Assert.That(Vector3.Distance(simulator.Latest.AnglesAndYawRate, maxAngles), Is.LessThan(.001f));
            Assert.That(Vector3.Distance(simulator.Latest.Acceleration, maxAcceleration), Is.LessThan(.001f));
            controller.Stop();
            Assert.That(simulator.Latest.AnglesAndYawRate, Is.EqualTo(Vector3.zero));
            Assert.That(simulator.Latest.Acceleration, Is.EqualTo(Vector3.zero));
        }

        [TestCase(.05f, .7f)]
        [TestCase(.5f, 1.025f)]
        public void SteeringForceUsesASoftLimitAndStops(float limit, float response)
        {
            var simulator = new SimulatorFFB();
            var settings = new ControlSettings();
            settings.wheel.forceLimit = limit;
            settings.wheel.response = response;
            var controller = new ForceFeedbackController(simulator, settings);
            const float dt = .02f;
            Assert.That(controller.Step(1f, 1f, null, 0f, 0f, dt), Is.True);
            Assert.That(simulator.Latest, Is.EqualTo(-response * dt).Within(.00001f));
            for (int tick = 0; tick < 50; tick++)
            {
                float previous = simulator.Latest;
                controller.Step(1f, 1f, null, 1f, 1f, dt);
                Assert.That(simulator.Latest, Is.InRange(-limit, limit));
                Assert.That(Mathf.Abs(simulator.Latest - previous), Is.LessThanOrEqualTo(response * dt + .00001f));
            }
            controller.Stop();
            Assert.That(simulator.Latest, Is.Zero);
        }
    }
}
