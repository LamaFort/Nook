using UnityEngine;

namespace Nook
{
    [DefaultExecutionOrder(30)]
    internal sealed class VestFeedback : MonoBehaviour
    {
        private StandFeedback stand;
        private CarController car;
        private Rigidbody body;
        private InputMapper input;
        private WinchController winch;
        private SuctionController suction;
        private VestPlayer player;
        private bool focused, paused, preview, tracking, attached, powered, sealedOn, accelerating, braking;
        private int landing;
        private float reserve, fallSpeed;
        private readonly float[] next = new float[VestPatterns.All.Length];
        private VestCue cue;
        private int beat;
        private Vector3 direction;
        private float began, until, scale;
        private static PlayerOptions Options => PlayerOptions.Current;
        private bool Playing => stand && stand.GameplayActive && !input.Suspended && !car.IsRespawning;
        private bool Ready => isActiveAndEnabled && !paused && focused && Options.vestEnabled &&
            Options.vestIntensity > 0f && player?.Status == VestPlayer.State.Ready;

        internal string Status
        {
            get
            {
                if (!Options.vestEnabled) return "Жилет выключен";
                if (Options.vestIntensity <= 0f) return "Интенсивность на нуле";
                return player?.Status switch
                {
                    VestPlayer.State.Ready => preview ? "Идёт проверка" : "Жилет подключён",
                    VestPlayer.State.Waiting => "Ожидание данных bHaptics Player",
                    VestPlayer.State.NoVest => "Player найден · подключи жилет по Bluetooth",
                    VestPlayer.State.Unsupported => "Player не поддерживает локальный протокол",
                    _ => "Нет связи · запусти bHaptics Player на ПК"
                };
            }
        }

        private void Awake()
        {
            stand = GetComponent<StandFeedback>();
            car = GetComponent<CarController>();
            body = GetComponent<Rigidbody>();
            input = GetComponent<InputMapper>();
            winch = GetComponent<WinchController>();
            suction = GetComponent<SuctionController>();
        }

        private void OnEnable()
        {
            focused = Application.isFocused;
            if (winch) winch.ShotResolved += OnShot;
            Configure();
        }

        internal void Configure()
        {
            if (!isActiveAndEnabled) return;
            if (Options.vestEnabled && Options.vestIntensity > 0f)
            {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                player ??= new VestPlayer();
#elif UNITY_EDITOR
                if (System.Environment.GetEnvironmentVariable("NOOK_VEST_EDITOR") == "1")
                    player ??= new VestPlayer();
#endif
            }
            else Disconnect();
        }

        private void OnDisable()
        {
            if (winch) winch.ShotResolved -= OnShot;
            Disconnect();
        }

        private void Disconnect()
        {
            Silence();
            player?.Dispose();
            player = null;
        }

        private void OnApplicationFocus(bool value) { focused = value; if (!value) Silence(); }
        private void OnApplicationPause(bool value) { paused = value; if (paused) Silence(); }

        internal void Silence()
        {
            if (until > 0f) player?.Send(VestPatterns.Stop);
            until = fallSpeed = 0f;
            preview = tracking = false;
        }

        internal void Preview(int index)
        {
            if (Ready && !Playing)
                StartPattern((VestCue)index, 1f, index == (int)VestCue.Collision ? Vector3.right : default, true);
        }

        private void OnShot(Vector3 point, bool hit) => Trigger(hit ? VestCue.Catch : VestCue.Shot);

        private void OnCollisionEnter(Collision collision)
        {
            if (!Playing || !Ready || collision.contactCount == 0 || body.isKinematic) return;
            var contact = collision.GetContact(0);
            Vector3 local = transform.InverseTransformDirection(-contact.normal);
            float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
            if (Mathf.Abs(local.y) < .68f && speed > .22f)
                Trigger(VestCue.Collision, Mathf.Clamp(speed / 1.15f, .35f, 1f), .3f, local);
        }

        private void FixedUpdate()
        {
            if (!Ready || !Playing) { tracking = false; fallSpeed = 0f; return; }
            var controls = input.Current;
            float speed = Vector3.Dot(body.linearVelocity, transform.forward);
            bool ground = car.GroundedWheels >= 2 && !body.isKinematic;
            bool drive = ground && controls.Throttle > .25f && speed > .06f;
            bool slow = ground && controls.Brake > .2f && speed > .12f;
            if (tracking)
            {
                if (car.IsFalling || car.IsSettlingAfterFall)
                    fallSpeed = Mathf.Max(fallSpeed, -body.linearVelocity.y);
                if (landing != car.LandingSequence)
                    Trigger(VestCue.Landing, Mathf.Clamp(fallSpeed / 4f, .3f, 1f));
                if (!car.IsFalling && !car.IsSettlingAfterFall) fallSpeed = 0f;

                if (drive && !accelerating) Trigger(VestCue.Accelerate, controls.Throttle, .8f);
                if (slow && !braking) Trigger(VestCue.Brake, controls.Brake, .6f);
                if (winch && attached && !winch.Attached && winch.State == WinchState.Returning)
                    Trigger(VestCue.Release);
                if (suction)
                {
                    if (!powered && suction.IsOn) Trigger(VestCue.Suction);
                    if (!sealedOn && suction.Adhered) Trigger(VestCue.Seal);
                    if (reserve > .15f && suction.Reserve <= .15f) Trigger(VestCue.LowBattery, 1f, 5f);
                }
            }

            if (winch && winch.State == WinchState.Retracting && winch.IsTaut && !winch.IsRestingOnShelf)
                Trigger(VestCue.Reel, 1f, .65f);
            if (ground && Mathf.Abs(speed) > .18f && car.CurrentSurface && car.CurrentSurface.Kind != SurfaceKind.Smooth)
                Trigger(VestCue.Rough, Mathf.Clamp(Mathf.Abs(speed), .5f, 1f), .48f);

            tracking = true;
            landing = car.LandingSequence;
            accelerating = drive;
            braking = slow;
            attached = winch && winch.Attached;
            powered = suction && suction.IsOn;
            sealedOn = suction && suction.Adhered;
            reserve = suction ? suction.Reserve : 1f;
        }

        private void Trigger(VestCue value, float gain = 1f, float cooldown = .2f, Vector3 hit = default)
        {
            if (!Ready || !Playing) return;
            float now = Time.unscaledTime;
            if (now < next[(int)value] || (now < until &&
                VestPatterns.All[(int)value].Priority < VestPatterns.All[(int)cue].Priority)) return;
            next[(int)value] = now + cooldown;
            StartPattern(value, gain, hit, false);
        }

        private void StartPattern(VestCue value, float gain, Vector3 hit, bool test)
        {
            preview = test;
            cue = value;
            scale = gain;
            direction = hit;
            beat = 0;
            began = Time.unscaledTime;
            var beats = VestPatterns.All[(int)cue].Beats;
            var last = beats[beats.Length - 1];
            until = began + .001f * (last.Delay + last.Duration);
        }

        private void Update()
        {
            if (until <= 0f) return;
            if (!Ready || (!preview && !Playing)) { Silence(); return; }
            if (Time.unscaledTime >= until) { preview = false; until = 0f; return; }
            var beats = VestPatterns.All[(int)cue].Beats;
            float elapsed = (Time.unscaledTime - began) * 1000f;
            while (beat < beats.Length && elapsed >= beats[beat].Delay)
            {
                var pulse = beats[beat++];
                if (elapsed < pulse.Delay + pulse.Duration)
                    player.Send(VestPatterns.Frame(pulse, scale * Options.vestIntensity, direction));
            }
        }
    }
}
