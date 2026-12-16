// SPEC: §8, §12. Связывает стрелку и настенный сигнал с движением поезда.
using UnityEngine;

namespace Nook
{
    public sealed class RoomPuzzle : MonoBehaviour
    {
        [SerializeField] private CarController car;
        [SerializeField] private SuctionController suction;
        [SerializeField] private WinchController winch;
        [SerializeField] private WinchAnchor turnout;
        [SerializeField] private Transform wallContact;
        [SerializeField] private Transform train;
        [SerializeField] private Vector3 trainTravel;
        [SerializeField] private Renderer switchSignal;
        [SerializeField] private Renderer wallSignal;
        [SerializeField] private Renderer stationSignal;
        [SerializeField] private Light stationLight;

        private const float SignalHoldTime = .45f;
        private const float TrainTravelTime = 1.8f;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly Color Waiting = new(.56f, .17f, .11f);
        private static readonly Color Ready = new(.94f, .57f, .16f);
        private static readonly Color Clear = new(.35f, .78f, .58f);
        private MaterialPropertyBlock tint;
        private Rigidbody body;
        private Vector3 trainStart;
        private float holdTime, trainTime;

        public bool SwitchSet { get; private set; }
        public bool SignalSet { get; private set; }
        public bool Completed { get; private set; }
        internal Transform TrainAudioPoint => train.childCount > 0 ? train.GetChild(0) : train;
        internal Transform TurnoutAudioPoint => turnout.transform;
        internal Transform SignalAudioPoint => wallContact;
        internal Transform StationAudioPoint => stationSignal.transform;

        public void Configure(CarController vehicle, WinchAnchor railSwitch, Transform contact,
            Transform rollingStock, Vector3 travel, Renderer turnoutLamp, Renderer contactLamp,
            Renderer arrivalLamp, Light arrivalLight)
        {
            car = vehicle;
            suction = vehicle.GetComponent<SuctionController>();
            winch = vehicle.GetComponent<WinchController>();
            turnout = railSwitch;
            wallContact = contact;
            train = rollingStock;
            trainTravel = travel;
            switchSignal = turnoutLamp;
            wallSignal = contactLamp;
            stationSignal = arrivalLamp;
            stationLight = arrivalLight;
        }

        private void Awake()
        {
            body = car.GetComponent<Rigidbody>();
            tint = new MaterialPropertyBlock();
            trainStart = train.localPosition;
            SetSignal(switchSignal, Ready);
            SetSignal(wallSignal, Waiting);
            SetSignal(stationSignal, Waiting);
            stationLight.enabled = false;
        }

        private void FixedUpdate()
        {
            if (SignalSet) return;
            if (!SwitchSet)
            {
                if (turnout.TravelProgress < .999f) return;
                SwitchSet = true;
                SetSignal(switchSignal, Clear);
                SetSignal(wallSignal, Ready);
            }

            var position = wallContact.InverseTransformPoint(body.position);
            bool onContact = !car.IsRespawning && suction.Adhered && !winch.Attached && car.GroundedWheels >= 3 &&
                Vector3.Dot(body.rotation * Vector3.up, wallContact.forward) >= .92f &&
                Mathf.Abs(position.x) <= .23f && Mathf.Abs(position.y) <= .25f && position.z is >= 0f and <= .18f;
            holdTime = onContact ? holdTime + Time.fixedDeltaTime : 0f;
            if (holdTime < SignalHoldTime) return;
            SignalSet = true;
            SetSignal(wallSignal, Clear);
            SetSignal(stationSignal, Ready);
        }

        private void Update()
        {
            if (!SignalSet || Completed) return;
            trainTime += Time.deltaTime;
            float progress = Mathf.Clamp01(trainTime / TrainTravelTime);
            train.localPosition = trainStart + trainTravel * Mathf.SmoothStep(0f, 1f, progress);
            if (progress < 1f) return;

            SetSignal(stationSignal, Clear);
            stationLight.enabled = true;
            Completed = true;
        }

        private void SetSignal(Renderer target, Color color)
        {
            target.GetPropertyBlock(tint);
            tint.SetColor(BaseColor, color);
            target.SetPropertyBlock(tint);
        }
    }
}
