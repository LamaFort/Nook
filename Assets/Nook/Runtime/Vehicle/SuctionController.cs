// SPEC §7, M4. Хранит состояние присоски и резерва; физические силы применяет CarController.
using UnityEngine;

namespace Nook
{
    public sealed class SuctionController : MonoBehaviour
    {
        [SerializeField, Min(.01f)] private float drainPerSecond = .055f;
        [SerializeField, Min(.01f)] private float rechargePerSecond = .08f;
        [SerializeField] private Renderer gauge;
        [SerializeField] private AudioSource feedback;

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly Color EmptyRed = new(.82f, .045f, .025f);
        private const float EmptyFill = .05f;
        private const float EmptyBlinkSeconds = 3f;
        private const float BlinkPeriod = .5f;
        private MaterialPropertyBlock color;
        private AudioClip deniedClip;
        private Vector3 gaugeSize;
        private float deniedUntil;
        private float emptyBlinkUntil;

        public float Reserve { get; private set; } = 1f;
        internal bool PowerAvailable { get; set; } = true;
        public bool IsOn { get; private set; }
        public bool Adhered { get; private set; }
        internal bool UnlimitedReserve { get; set; }
        internal bool HasExternalRejectAudio { get; set; }

        /// <summary>Сигнал отказа для адаптера вибрации стенда.</summary>
        public event System.Action Rejected;

        public void Configure(Renderer indicator, AudioSource speaker)
        {
            gauge = indicator;
            feedback = speaker;
        }

        private void Awake()
        {
            if (gauge) gaugeSize = gauge.transform.localScale;
        }

        internal void Step(bool toggle, IWheelPhysics wheels, Vector3 up, bool onVerticalSurface, float dt)
        {
            if (!PowerAvailable)
            {
                IsOn = Adhered = false;
                if (toggle) emptyBlinkUntil = Time.time + EmptyBlinkSeconds;
                return;
            }
            if (UnlimitedReserve) Reserve = 1f;
            bool upright = Vector3.Dot(up, Vector3.up) >= .98f;
            int usableContacts = 0;
            int flatContacts = 0;
            bool blocked = false;
            for (int i = 0; i < wheels.ContactCount; i++)
            {
                var contact = wheels.Contacts[i];
                if (Vector3.Dot(contact.Normal, up) < .9f) continue;
                if (contact.Normal.y >= .98f) flatContacts++;
                if (contact.Surface?.Profile?.SuctionAllowed == true) usableContacts++;
                else blocked = true;
            }

            if (toggle)
            {
                if (IsOn) IsOn = false;
                else if (blocked || Reserve <= 0f) Reject();
                else IsOn = true;
            }

            Adhered = IsOn && onVerticalSurface && !upright && !blocked && usableContacts >= 2;
            if (UnlimitedReserve) return;
            if (IsOn)
            {
                Reserve = Mathf.Max(0f, Reserve - drainPerSecond * dt);
                if (Reserve <= 0f) IsOn = Adhered = false;
            }
            else
                Reserve = Mathf.Min(1f, Reserve + rechargePerSecond * (upright && flatContacts >= 2 ? 3f : 1f) * dt);
        }

        internal void ResetForCheckpoint()
        {
            IsOn = Adhered = false;
        }

        private void Reject()
        {
            deniedUntil = Time.time + .18f;
            Rejected?.Invoke();
            if (!feedback || HasExternalRejectAudio) return;
            if (!deniedClip)
            {
                const int rate = 16000;
                var samples = new float[1920];
                for (int i = 0; i < samples.Length; i++)
                    samples[i] = Mathf.Sin(i * 210f * 2f * Mathf.PI / rate) * Mathf.Sin(Mathf.PI * i / samples.Length) * .28f;
                deniedClip = AudioClip.Create("Suction rejected", samples.Length, 1, rate, false);
                deniedClip.SetData(samples, 0);
            }
            feedback.PlayOneShot(deniedClip, .75f * PlayerOptions.Current.suction);
        }

        private void LateUpdate()
        {
            if (!gauge) return;
            var scale = gaugeSize;
            scale.y *= PlayerOptions.Current.gaugeSize;
            scale.x *= PowerAvailable ? Mathf.Max(.03f, Reserve) : EmptyFill;
            gauge.transform.localScale = scale;
            color ??= new MaterialPropertyBlock();
            color.Clear();
            if (PowerAvailable)
            {
                var charge = Color.Lerp(new Color(1f, .24f, .09f), new Color(.18f, .9f, .49f), Reserve);
                color.SetColor(BaseColor, Time.time < deniedUntil ? Color.red : IsOn ? charge : charge * .55f);
            }
            else
            {
                Color tint = EmptyRed;
                if (Time.time < emptyBlinkUntil)
                {
                    float elapsed = EmptyBlinkSeconds - (emptyBlinkUntil - Time.time);
                    tint = Mathf.Repeat(elapsed, BlinkPeriod) < BlinkPeriod * .5f ? Color.red : EmptyRed * .12f;
                }
                color.SetColor(BaseColor, tint);
                color.SetColor(EmissionColor, tint * .45f);
            }
            gauge.SetPropertyBlock(color);
        }

        private void OnDestroy()
        {
            if (deniedClip) Destroy(deniedClip);
        }
    }
}
