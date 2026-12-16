using UnityEngine;

namespace Nook
{
    [DefaultExecutionOrder(100)]
    public sealed class WorkshopRoute : MonoBehaviour
    {
        public BatteryParcel parcel;
        public RoomRally rally;

        public enum Phase { Drive, Seesaw, Parcel, Battery, Traverse, Descent, Finish, FreeDrive }
        public Phase Stage { get; private set; }
        public bool IsFreeMode { get; private set; }
        internal bool HasHarpoon => winch && winch.Available;
        internal bool HasBattery => suction && suction.PowerAvailable;
        internal const string CompletionPreference = "Nook.RoomRally.Completed";
        internal static bool FreeModeUnlocked => PlayerPrefs.GetInt(CompletionPreference) != 0;

        private CarController car;
        private SuctionController suction;
        private WinchController winch;
        private BookCourse books;
        private bool crossedBridge;
        private Bounds trainBounds;
        private float trainLandingUntil = -1f;
        private bool missedTrainLanding;
        private bool trainHintTimedOut;
        private bool nearLaunchShelf;
        private bool missedLaunchShelf;
        private bool launchHintTimedOut;
        private Light harpoonHighlight, parcelHighlight;

        internal bool ControlHintReady =>
            Stage == Phase.Parcel && (missedTrainLanding || trainHintTimedOut) && rally.toyControls && !rally.toyControls.TrainMoving ||
            Stage is Phase.Traverse or Phase.Descent or Phase.Finish && (missedLaunchShelf || launchHintTimedOut) &&
            rally.toyControls && !rally.toyControls.GateBroken;

        public string Objective => Stage switch
        {
            Phase.Drive => "Проедь по стопке книг и спустись по двум деревянным линейкам на пол.",
            Phase.Seesaw when rally.harpoonPickup => "Поднимись по книгам на кровать и проедь по подвесному мостику к гарпуну у робота.",
            Phase.Seesaw => "Проедь по качелям к мастерской. Сбрось газ за осью, дождись наклона и съезжай вперёд за гарпуном.",
            Phase.Parcel when missedTrainLanding && rally.toyControls && !rally.toyControls.TrainMoving
                => "Поезд занял место для приземления. Найди на полу пульт с рычагом и освободи полку перед следующим прыжком.",
            Phase.Parcel when trainHintTimedOut && rally.toyControls && !rally.toyControls.TrainMoving
                => "Перед прыжком освободи полку с рельсами. Пульт поезда с рычагом лежит на полу.",
            Phase.Parcel when rally.toyControls && rally.toyControls.TrainMoving && car && car.transform.position.y >= trainBounds.min.y
                => "Полка свободна. Приземлись на неё, затем стащи коробку с батарейкой гарпуном с подвесной полки.",
            Phase.Parcel => "Подтянись гарпуном к книге на мольберте. В углу зацепись за золотую звезду и наматывай трос до посадки. Затем зацепись за красную звезду.",
            Phase.Battery => "Батарейка выкатилась из коробки. Спустись на пол и подъедь к ней.",
            Phase.Traverse or Phase.Descent or Phase.Finish when rally.toyControls && rally.toyControls.GateBroken
                => "Ворота гаража открыты. Отцепи крюк и заезжай внутрь.",
            Phase.Traverse or Phase.Descent or Phase.Finish when rally.toyControls && (missedLaunchShelf || launchHintTimedOut)
                => "На верхней полке над барабаном найди жёлтую кнопку. Подъедь к ней, чтобы запустить самолёт.",
            Phase.Traverse or Phase.Descent or Phase.Finish when rally.toyControls
                => "С присоской попробуй подняться к верхним полкам.",
            Phase.Traverse => "С присоской проедь под полкой от бирюзового флажка к коралловому.",
            Phase.Descent => "Поднимись на потолок, зацепись над кубком и страви трос до площадки.",
            Phase.Finish => "Отцепи крюк и заезжай в открытый финишный бокс.",
            _ => "Теперь можно свободно ездить по комнате."
        };

        public void Begin(CarController driver)
        {
            if (car || !driver) return;
            car = driver;
            suction = car.GetComponent<SuctionController>();
            winch = car.GetComponent<WinchController>();
            books = GetComponentInChildren<BookCourse>();
            suction.PowerAvailable = false;
            winch.Available = false;
            rally.Bind(car);
            if (rally.toyControls)
            {
                var train = rally.toyControls.train;
                var shapes = train.GetComponentsInChildren<Collider>();
                foreach (var shape in shapes)
                {
                    if (!shape.enabled || shape.isTrigger) continue;
                    if (trainBounds.size == Vector3.zero) trainBounds = shape.bounds;
                    else trainBounds.Encapsulate(shape.bounds);
                }
            }
            if (rally.harpoonPickup) harpoonHighlight = AddHighlight(rally.harpoonPickup);
            if (parcel) parcelHighlight = AddHighlight(parcel.transform);
        }

        private static Light AddHighlight(Transform target)
        {
            var glow = new GameObject("Route highlight").AddComponent<Light>();
            glow.transform.SetParent(target, false);
            glow.transform.position = target.position + Vector3.up * .12f;
            glow.type = LightType.Point;
            glow.shadows = LightShadows.None;
            glow.color = new Color(1f, .87f, .63f);
            glow.range = .28f;
            glow.intensity = .55f;
            glow.enabled = false;
            return glow;
        }

        internal void ShowHighlights(bool playing)
        {
            if (harpoonHighlight)
                harpoonHighlight.enabled = playing && !HasHarpoon && !IsFreeMode;
            if (parcelHighlight)
                parcelHighlight.enabled = playing && Stage == Phase.Parcel && !parcel.Opened;
            if (rally.toyControls)
                rally.toyControls.ShowLaunchSignal(playing && HasBattery && !IsFreeMode);
        }

        internal void CheckControlHintTimeout(float secondsSinceHint)
        {
            if (secondsSinceHint < 60f || !rally.toyControls) return;
            if (Stage == Phase.Parcel && !rally.toyControls.TrainMoving)
                trainHintTimedOut = true;
            if (HasBattery && !rally.toyControls.GateBroken)
                launchHintTimedOut = true;
        }

        private void UpdateHintProgress()
        {
            var toys = rally.toyControls;
            if (!toys) return;
            Vector3 position = car.transform.position;
            if (Stage == Phase.Parcel && !toys.TrainMoving && !missedTrainLanding && !trainHintTimedOut)
            {
                bool nearRail = Mathf.Abs(position.x - trainBounds.center.x) <= trainBounds.extents.x + .26f &&
                    Mathf.Abs(position.z - trainBounds.center.z) <= trainBounds.extents.z + .26f;
                if (nearRail && position.y >= trainBounds.min.y && position.y <= trainBounds.max.y + .40f)
                    trainLandingUntil = Time.fixedTime + 1.5f;
                if (Time.fixedTime <= trainLandingUntil && (position.y < trainBounds.min.y - .24f || car.IsRespawning))
                    missedTrainLanding = true;
            }
            if (HasBattery && !toys.GateBroken && !missedLaunchShelf)
            {
                Vector3 button = toys.launchButton.position;
                if (position.y >= button.y && Vector3.Distance(position, button) < .55f)
                    nearLaunchShelf = true;
                if (nearLaunchShelf && (position.y < button.y - .24f || car.IsRespawning))
                    missedLaunchShelf = true;
            }
        }

        internal void PlaceAtStart()
        {
            if (!car || !books || Stage != Phase.Drive) return;
            car.PlaceAtCheckpoint(books.StartPose);
        }

        internal void BeginFreeDrive()
        {
            if (!car) return;
            IsFreeMode = true;
            UnlockHarpoon();
            EnableSuction();
            Stage = Phase.FreeDrive;
        }

        internal void GrantHarpoon()
        {
            if (!car || HasHarpoon) return;
            UnlockHarpoon();
            if (Stage < Phase.Parcel) Stage = Phase.Parcel;
        }

        internal void GrantBattery()
        {
            if (!car || HasBattery) return;
            UnlockHarpoon();
            EnableSuction();
            if (Stage < Phase.Traverse) Stage = Phase.Traverse;
        }

        private void UnlockHarpoon()
        {
            winch.Available = true;
            if (books) books.HideHarpoon();
            if (rally.harpoonPickup) rally.harpoonPickup.gameObject.SetActive(false);
        }

        private void EnableSuction()
        {
            parcel.CollectCell();
            suction.PowerAvailable = true;
        }

        private void FixedUpdate()
        {
            if (!car) return;
            UpdateHintProgress();

            if (!HasHarpoon && rally.harpoonPickup && !car.IsRespawning && car.GroundedWheels >= 2 &&
                Vector3.Distance(car.transform.position, rally.harpoonPickup.position) < .15f)
            {
                GrantHarpoon();
                car.SetCheckpoint(new Pose(car.transform.position, car.transform.rotation));
            }

            switch (Stage)
            {
                case Phase.Drive:
                    if (car.IsRespawning) crossedBridge = false;
                    if (books && !car.IsRespawning && car.GroundedWheels >= 2 && car.transform.up.y > .75f)
                    {
                        Vector3 pos = car.transform.position;
                        if (books.OnBridge(pos)) crossedBridge = true;
                        if (crossedBridge && books.AtExit(pos))
                        {
                            Stage = Phase.Seesaw;
                            car.SetCheckpoint(new Pose(car.transform.position, car.transform.rotation));
                        }
                    }
                    break;
                case Phase.Parcel:
                    if (parcel.Released) Stage = Phase.Battery;
                    break;
                case Phase.Battery:
                    if (!parcel.TryCollect(car)) break;
                    EnableSuction();
                    Stage = Phase.Traverse;
                    Vector3 heading = Vector3.ProjectOnPlane(car.transform.forward, Vector3.up);
                    car.SetCheckpoint(new Pose(car.transform.position, Quaternion.LookRotation(
                        heading.sqrMagnitude > .001f ? heading : Vector3.forward)));
                    break;
            }

            var before = Stage;
            Stage = rally.Step(car, Stage);
            if (before == Phase.Seesaw && Stage == Phase.Parcel)
            {
                UnlockHarpoon();
                if (HasBattery) Stage = Phase.Traverse;
            }
            if (before != Phase.FreeDrive && Stage == Phase.FreeDrive)
            {
                PlayerPrefs.SetInt(CompletionPreference, 1);
                PlayerPrefs.Save();
            }
        }
    }
}
