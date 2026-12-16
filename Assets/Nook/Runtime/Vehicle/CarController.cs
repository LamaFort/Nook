// Ответственность: единственное применение сил и момента Rigidbody в FixedUpdate.
// SPEC: §2, §4, §14
using UnityEngine;

namespace Nook
{
    /// <summary>Динамика шасси, колесо за колесом, с отдельными силами троса и присоски.</summary>
    [RequireComponent(typeof(Rigidbody), typeof(WheelPhysics))]
    public sealed class CarController : MonoBehaviour
    {
        [SerializeField] private MonoBehaviour inputProvider;
        [SerializeField, Min(0.1f)] private float maxSpeed = 1.1f;
        [SerializeField, Min(0.1f)] private float maxReverseSpeed = 0.45f;
        [SerializeField, Min(0f)] private float acceleration = 2.2f;
        [SerializeField, Min(0f)] private float braking = 3f;
        [SerializeField, Min(0f)] private float releaseBraking = 2f;
        [SerializeField, Min(0f)] private float lateralDamping = 8f;
        [SerializeField, Min(0f)] private float inputResponse = 2.5f;
        [SerializeField, Min(0f)] private float steeringResponse = 1.7f;
        [SerializeField, Range(0f, 60f)] private float maxSteeringAngle = 30f;
        [SerializeField] private AnimationCurve tractionCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
        [SerializeField] private AnimationCurve brakeCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
        private Rigidbody body;
        private WheelPhysics wheels;
        private BoxCollider hull;
        private WinchController winch;
        private SuctionController suction;
        private bool debugSupport;
        private Camera desktopCamera;
        private Transform desktopView;
        private Vector3 smoothedEye;
        private bool filteringEye;

        private Quaternion neutralView;
        internal const string DriverEyePath = "Vuena Convertible/NookCarVisual/DriverEye";
        private Vector3 cockpitPosition;
        private bool thirdPerson;
        [SerializeField] private Transform cockpitSteering;
        [SerializeField] private CockpitControls cockpitControls;

        public void SetCockpitSteering(Transform steering) => cockpitSteering = steering;
        private bool desktopAimActive;
        private RigidbodyConstraints originalConstraints;
        private GravityAligner.Transition transition;
        private float transitionTime;
        private bool transitioning;
        private GravityAligner.Transition suctionTurn;
        private float suctionTurnTime;
        private bool suctionTurning;
        private GravityAligner.CableLanding cableLanding;
        private Collider cableLandingTarget;
        private float cableLandingTime;
        private Vector3 debugUp = Vector3.up;
        private Collider climbingFace;
        private Vector3 climbHeading;
        private Vector3 hullSupportNormal;
        private bool settlingAfterFall;
        private Quaternion fallFlipStart, fallFlipTarget;
        private float fallFlipDuration, fallFlipElapsed;
        private Vector3 unlockedInertia;
        private Quaternion unlockedInertiaRotation;
        private Collider sealedFace;
        private PhysicsMaterial chassisMaterial;
        private const float VacuumPressure = 21f;
        private const float SealReach = .19f;
        private IDrivingInput input;
        private float smoothSteer, smoothThrottle;
        private const float MaxAirborneTilt = 70f;
        private const float FadeOut = .18f;
        private const float FadeIn = .22f;
        private Pose checkpointPose;
        private float respawnElapsed;
        private bool falling, respawning, movedToCheckpoint;

        /// <summary>Текущий профиль опоры либо null вне контакта.</summary>
        public SurfaceProfile CurrentSurface { get; private set; }
        /// <summary>Число колёс на опоре.</summary>
        public int GroundedWheels => wheels?.ContactCount ?? 0;
        internal float SteeringAngle => smoothSteer * maxSteeringAngle;
        public bool IsRespawning => respawning;
        internal bool IsFalling => falling;
        internal bool IsSettlingAfterFall => settlingAfterFall;
        internal int LandingSequence { get; private set; }
        internal bool UseChaseCamera { get; set; }
#if UNITY_EDITOR
        internal bool AllowEditorSurfaceTransition { get; set; }
#endif
        public float RespawnOpacity => !respawning ? 0f : Mathf.Clamp01(movedToCheckpoint
            ? 1f - (respawnElapsed - FadeOut) / FadeIn
            : respawnElapsed / FadeOut);

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            checkpointPose = new Pose(body.position, body.rotation);
            wheels = GetComponent<WheelPhysics>();
            hull = GetComponent<BoxCollider>();
            winch = GetComponent<WinchController>();
            suction = GetComponent<SuctionController>();
            if (winch && GetComponentInChildren<Camera>() is { } cockpitCamera && cockpitCamera)
            {
                desktopCamera = cockpitCamera;
                desktopView = cockpitCamera.transform;
                neutralView = desktopView.localRotation;
                var driverEye = transform.Find(DriverEyePath);
                cockpitPosition = driverEye
                    ? desktopView.parent.InverseTransformPoint(driverEye.position - transform.forward * .012f - transform.up * .005f)
                    : desktopView.localPosition;
            }
            originalConstraints = body.constraints & RigidbodyConstraints.FreezePosition;
            body.constraints = originalConstraints;
            if (hull)
            {
                body.centerOfMass = hull.center + Vector3.up * .009f;
                var dimensions = hull.size + new Vector3(.01f, .07f, .014f);
                var squared = Vector3.Scale(dimensions, dimensions);
                body.inertiaTensorRotation = Quaternion.identity;
                body.inertiaTensor = (body.mass / 12f) * new Vector3((squared.y + squared.z) * 1.45f,
                    squared.x + squared.z, squared.x + squared.y);
                if (hull.center.y < -.02f)
                {
                    var size = hull.size;
                    // Clearance for the underside as the front axle tips over an edge.
                    size.z = Mathf.Min(size.z, 2f * wheels.RearOverhang - .02f);
                    size.y *= .75f;
                    hull.size = size;
                    hull.center += Vector3.up * .009f;
                    // Округлый нос скользит по краю и полу при приземлении.
                    var frontSkid = gameObject.AddComponent<SphereCollider>();
                    frontSkid.radius = .028f;
                    frontSkid.center = new Vector3(0f, -.042f, .079f);
                    frontSkid.sharedMaterial = ChassisMaterial();
                }
                hull.sharedMaterial = ChassisMaterial();
            }
            input = inputProvider as IDrivingInput;
            body.useGravity = true;
            if (input == null) { Debug.LogError("Nook: поставщик действий не реализует IDrivingInput.", this); enabled = false; }

            PhysicsMaterial ChassisMaterial()
            {
                return chassisMaterial ??= new PhysicsMaterial("Nook chassis")
                {
                    dynamicFriction = .04f,
                    staticFriction = .04f,
                    frictionCombine = PhysicsMaterialCombine.Minimum,
                    bounciness = 0f
                };
            }
        }

        /// <summary>Назначает поставщика действий до запуска сцены.</summary>
        public void Configure(MonoBehaviour provider) => inputProvider = provider;

        private void OnDestroy()
        {
            if (chassisMaterial) Destroy(chassisMaterial);
        }

        private void Update()
        {
            if (!winch || respawning || (inputProvider is InputMapper suspended && suspended.Suspended)) return;
            bool mouse = inputProvider is InputMapper mapper && mapper.Source == InputSource.Debug;
            winch.Aim(input.Current.WinchAim, mouse);
            bool followAim = desktopView && mouse && !UnityEngine.XR.XRSettings.isDeviceActive;
            if (followAim && !UseChaseCamera)
            {
                var target = CockpitAimRotation();
                desktopView.localRotation = Quaternion.RotateTowards(desktopView.localRotation, target, PlayerOptions.Current.cameraSpeed * Time.deltaTime);
            }
            else if (!followAim && desktopAimActive && desktopView)
            {
                if (!UnityEngine.XR.XRSettings.isDeviceActive) desktopView.localRotation = neutralView;
            }
            desktopAimActive = followAim;
        }

        private Quaternion CockpitAimRotation()
        {
            var target = winch.AimRotation * neutralView * Quaternion.Euler(PlayerOptions.Current.seatPitch, 0, 0);
            if (!winch.TryGetAimHit(out var hit)) return target;

            // У близкой цели направление от глаз отличается от направления выстрела.
            var towardHit = desktopView.parent.InverseTransformDirection(hit.point - desktopView.position);
            var centered = Quaternion.LookRotation(towardHit, Vector3.up);
            float visibleAngle = Mathf.Max(1f, desktopCamera.fieldOfView * .5f - 6f);
            return Quaternion.RotateTowards(centered, target, visibleAngle);
        }

        internal Vector3 BodyVisualOffset => wheels ? wheels.BodyVisualOffset : Vector3.zero;

        private Vector3 DesktopSeatPosition => cockpitPosition + Vector3.up * PlayerOptions.Current.seatHeight;
        private Quaternion DesktopSeatRotation => neutralView * Quaternion.Euler(PlayerOptions.Current.seatPitch, 0, 0);

        internal void PrepareDesktopSeat()
        {
            if (!desktopView || UseChaseCamera || UnityEngine.XR.XRSettings.isDeviceActive) return;
            desktopView.SetLocalPositionAndRotation(DesktopSeatPosition +
                desktopView.parent.InverseTransformVector(BodyVisualOffset), DesktopSeatRotation);
            filteringEye = false;
        }

        private void LateUpdate()
        {
            if (cockpitControls && input != null) cockpitControls.Animate(smoothSteer, input.Current);
            if (cockpitSteering) cockpitSteering.localRotation = Quaternion.Euler(0f, 0f, -smoothSteer * CockpitControls.SteeringLockDegrees);
            if (!desktopView || (inputProvider is InputMapper mapper && mapper.Suspended)) return;
            bool inHeadset = UnityEngine.XR.XRSettings.isDeviceActive;
            if (!UseChaseCamera || inHeadset)
            {
                if (!inHeadset && desktopCamera)
                {
                    var targetEye = desktopView.parent.TransformPoint(DesktopSeatPosition);
                    float filter = PlayerOptions.Current.shakeFilter;
                    if (filter > 0 && filteringEye)
                    {
                        float blend = 1 - Mathf.Exp(-Time.deltaTime / (.06f * filter));
                        smoothedEye = targetEye + Vector3.ClampMagnitude(Vector3.Lerp(smoothedEye, targetEye, blend) - targetEye, .006f * filter);
                    }
                    else smoothedEye = targetEye;
                    filteringEye = filter > 0;
                    desktopView.position = smoothedEye + BodyVisualOffset;
                    if (thirdPerson && desktopAimActive && winch) desktopView.localRotation = CockpitAimRotation();
                    else if (!desktopAimActive) desktopView.localRotation = DesktopSeatRotation;
                }
                else filteringEye = false;
                thirdPerson = false;
                return;
            }
            filteringEye = false;
            thirdPerson = true;
            var up = transform.up;
            var target = transform.position + up * .05f;
            var offset = up * .25f - transform.forward * .62f;
            if (Physics.SphereCast(target, .035f, offset.normalized, out var obstacle, offset.magnitude,
                wheels.SupportMask, QueryTriggerInteraction.Ignore))
                offset = offset.normalized * Mathf.Max(.065f, obstacle.distance - .015f);
            desktopView.SetPositionAndRotation(target + offset, Quaternion.LookRotation(-offset, up));
        }

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            if (respawning)
            {
                AdvanceRespawn(dt);
                if (respawning) return;
            }
            var controls = input.Current;
            smoothThrottle = controls.Throttle <= 0f ? 0f : Mathf.MoveTowards(smoothThrottle, controls.Throttle, inputResponse * dt);
            var up = body.rotation * Vector3.up;
            var heading = body.rotation * Vector3.forward;
            UpdateSteering(controls.Steer, Vector3.Dot(body.linearVelocity, heading), dt);
            wheels.Sample(body, up);
            if (UpdateDebugTransition(dt))
            {
                EndFall();
                return;
            }
            var normal = SampleSupport(up, out int loaded);
            var origin = winch ? winch.CableOriginAt(body.position, body.rotation) : body.position;
            if (winch)
            {
                bool fire = inputProvider is InputMapper mapper ? mapper.ConsumeWinchFire() : controls.WinchFireOrReturn;
                winch.Step(controls, fire, origin, body.rotation, dt, cableLandingTarget && cableLanding.IsStarLift);
            }

            var tension = winch ? winch.Acceleration(origin, body.GetPointVelocity(origin), body.mass, Physics.gravity, dt) : Vector3.zero;
            bool cableLoaded = tension.sqrMagnitude > .01f && !winch.PullsBody;
            bool surfaceContact = wheels.ContactCount >= 2 && normal.y < .77f;
            if (suction)
            {
                bool toggle = inputProvider is InputMapper mapper ? mapper.ConsumeSuctionToggle() : controls.SuctionToggle;
                suction.Step(toggle, wheels, up, surfaceContact, dt);
                if (UpdateCableLanding(dt) || UpdateSuctionTurn(controls, heading, dt))
                {
                    EndFall();
                    return;
                }
            }

            if (tension.sqrMagnitude > 0f)
            {
                var force = tension * body.mass;
                body.AddForceAtPosition(force, origin);
                winch.PullTarget(force);
            }
            bool climbing = ApplyClimbGuide(up, tension);

            bool vacuum = suction && suction.Adhered;
            bool controlled = debugSupport || climbing || vacuum ||
                (cableLoaded && winch.HookPoint.y > body.worldCenterOfMass.y);
            if (StabilizeFall(controlled, up, dt)) return;
            if (settlingAfterFall) smoothThrottle = 0f;
            if (vacuum)
            {
                sealedFace = Physics.Raycast(body.position, -normal, out var seal, SealReach, wheels.SupportMask,
                    QueryTriggerInteraction.Ignore) ? seal.collider : null;
                // As the cable moves the nose onto another face, reduce pressure on the departure face.
                float pressure = VacuumPressure;
                if (climbing && climbingFace != sealedFace)
                    pressure *= Mathf.Clamp01(Vector3.Dot(up, normal) * 1.6f - .6f) * .35f;
                else if (climbing && normal.y < -.77f)
                    pressure *= .65f;
                body.AddForce(-normal * pressure, ForceMode.Acceleration);
            }
            if (debugSupport)
            {
                body.AddForce(-Physics.gravity - debugUp * Physics.gravity.magnitude, ForceMode.Acceleration);
                ApplyAttitude(debugUp, 230f, 25f, 95f);
            }
            else if (!climbing && vacuum)
                ApplyAttitude(normal, 180f, 22f, 90f);
            else if (!climbing && cableLoaded && loaded < 2)
            {
                var velocity = body.linearVelocity;
                body.AddForce(-Vector3.ProjectOnPlane(velocity, tension) * 4.5f, ForceMode.Acceleration);
                body.AddTorque(-body.angularVelocity * 11f, ForceMode.Acceleration);
            }
            else if (!climbing && !settlingAfterFall && loaded >= 3 && normal.y > .77f)
                ApplyAttitude(normal, 30f, 10f, 24f);
            else if (!climbing && !settlingAfterFall && !cableLoaded && !vacuum && loaded < 3)
            {
                var angular = body.angularVelocity;
                float damping = loaded > 0 ? 10f : 2f;
                body.AddTorque(-angular * damping, ForceMode.Acceleration);
            }

            bool cableDriving = (climbing && (!vacuum || climbingFace != sealedFace)) ||
                (cableLoaded && (loaded < 3 || winch.State != WinchState.AttachedHolding));
            DriveContacts(settlingAfterFall ? default : controls, heading, cableDriving, vacuum, normal, loaded, dt);
        }

        private bool StabilizeFall(bool controlled, Vector3 up, float dt)
        {
            Vector3 landingNormal = hullSupportNormal;
            hullSupportNormal = Vector3.zero;
            if (controlled)
            {
                EndFall();
                return false;
            }

            int supportedWheels = 0;
            for (int i = 0; i < wheels.ContactCount; i++)
            {
                var contact = wheels.Contacts[i];
                if (contact.Normal.y <= .5f || contact.Load <= .1f) continue;
                landingNormal += contact.Normal;
                supportedWheels++;
            }

            if (landingNormal.sqrMagnitude < .01f)
            {
                if (!falling)
                {
                    if (!settlingAfterFall)
                    {
                        body.angularVelocity = Vector3.zero;
                        unlockedInertia = body.inertiaTensor;
                        unlockedInertiaRotation = body.inertiaTensorRotation;
                        body.constraints = originalConstraints | RigidbodyConstraints.FreezeRotation;
                    }
                    float tiltLimit = MaxAirborneTilt * Mathf.Deg2Rad;
                    float minUpright = Mathf.Cos(tiltLimit);
                    if (up.y < -.77f)
                    {
                        BeginFallFlip();
                    }
                    else if (up.y < minUpright)
                    {
                        var lean = Vector3.ProjectOnPlane(up, Vector3.up);
                        var limitedUp = Vector3.up * minUpright + lean.normalized * Mathf.Sin(tiltLimit);
                        body.rotation = Quaternion.FromToRotation(up, limitedUp) * body.rotation;
                    }
                    falling = true;
                    settlingAfterFall = false;
                }
                if (fallFlipElapsed < fallFlipDuration)
                {
                    fallFlipElapsed = Mathf.Min(fallFlipElapsed + dt, fallFlipDuration);
                    float blend = Mathf.SmoothStep(0f, 1f, fallFlipElapsed / fallFlipDuration);
                    body.MoveRotation(Quaternion.Slerp(fallFlipStart, fallFlipTarget, blend));
                }
                return true;
            }

            if (!falling && !settlingAfterFall) return false;

            landingNormal.Normalize();
            if (supportedWheels >= 2 && Vector3.Dot(up, landingNormal) >= .995f)
            {
                LandingSequence++;
                EndFall();
                return false;
            }

            falling = false;
            settlingAfterFall = true;
            fallFlipDuration = 0f;
            // Ограничиваем скорость выравнивания. Удар о край не должен раскручивать кузов,
            // пока колёса ищут опору.
            var rotation = body.rotation;
            var aligned = Quaternion.FromToRotation(up, landingNormal) * rotation;
            body.MoveRotation(Quaternion.RotateTowards(rotation, aligned, 220f * dt));
            return false;
        }

        private void BeginFallFlip()
        {
            fallFlipStart = body.rotation;
            var heading = Vector3.ProjectOnPlane(fallFlipStart * Vector3.forward, Vector3.up);
            fallFlipTarget = Quaternion.LookRotation(heading, Vector3.up);
            fallFlipElapsed = 0f;
            fallFlipDuration = .75f;
            float gravity = -Physics.gravity.y;
            if (gravity <= .01f || !Physics.Raycast(body.position, Vector3.down, out var surface,
                Mathf.Infinity, wheels.SupportMask, QueryTriggerInteraction.Ignore)) return;

            float clearance = Mathf.Max(0f, surface.distance - wheels.RideHeight(body.mass, gravity));
            float downSpeed = -body.linearVelocity.y;
            float landingTime = (Mathf.Sqrt(downSpeed * downSpeed + 2f * gravity * clearance) - downSpeed) / gravity;
            fallFlipDuration = Mathf.Max(.22f, landingTime * .96f);
        }

        private void EndFall()
        {
            if (falling || settlingAfterFall)
            {
                body.constraints = originalConstraints;
                // Возвращаем настроенную инерцию, чтобы руль и подвеска снова могли поворачивать кузов.
                body.inertiaTensor = unlockedInertia;
                body.inertiaTensorRotation = unlockedInertiaRotation;
            }
            falling = settlingAfterFall = false;
            fallFlipDuration = 0f;
        }

        internal event System.Action<Collision> HullContact;

        private void OnCollisionEnter(Collision collision) => SampleHullSupport(collision);
        private void OnCollisionStay(Collision collision) => SampleHullSupport(collision);

        private void SampleHullSupport(Collision collision)
        {
            if (collision.rigidbody) HullContact?.Invoke(collision);
            if ((wheels.SupportMask.value & (1 << collision.gameObject.layer)) == 0) return;
            // Когда кузов сильно наклонён, щупы колёс могут ещё не видеть поверхность.
            for (int i = 0; i < collision.contactCount; i++)
            {
                var normal = collision.GetContact(i).normal;
                if (normal.y > .5f && normal.y > hullSupportNormal.y) hullSupportNormal = normal;
            }
        }

        private void UpdateSteering(float requested, float forwardSpeed, float dt)
        {
            if (inputProvider is InputMapper { Source: InputSource.Stand })
            {
                smoothSteer = requested;
                return;
            }

            float step = steeringResponse * dt;
            if (step <= 0f) return;
            if (inputProvider is InputMapper)
            {
                float deflection = Mathf.Abs(smoothSteer);
                if (requested == 0f)
                {
                    float rolling = Mathf.InverseLerp(0f, .55f, Mathf.Abs(forwardSpeed));
                    float returnRate = 1.15f * Mathf.Lerp(.22f, 1.05f, deflection) * Mathf.Lerp(.6f, 1f, rolling);
                    smoothSteer = Mathf.MoveTowards(smoothSteer, 0f, step * returnRate);
                    return;
                }
                if (requested * smoothSteer < 0f)
                {
                    float reverseRate = 1.65f + .85f * deflection;
                    float spent = deflection / reverseRate;
                    if (spent >= step)
                    {
                        smoothSteer = Mathf.MoveTowards(smoothSteer, 0f, step * reverseRate);
                        return;
                    }
                    // Once centred, spend the rest of this physics step at the normal steering rate.
                    smoothSteer = 0f;
                    step -= spent;
                }
            }
            smoothSteer = Mathf.MoveTowards(smoothSteer, requested, step);
        }

        private Vector3 SampleSupport(Vector3 up, out int loaded)
        {
            CurrentSurface = null;
            Vector3 normal = Vector3.zero;
            loaded = 0;
            float highestLoad = -1f;
            for (int i = 0; i < wheels.ContactCount; i++)
            {
                var contact = wheels.Contacts[i];
                normal += contact.Normal;
                if (contact.Load > .1f) loaded++;
                if (contact.Load > highestLoad && contact.Surface?.Profile is { } profile)
                {
                    CurrentSurface = profile;
                    highestLoad = contact.Load;
                }
            }
            return normal.sqrMagnitude > .001f ? normal.normalized : up;
        }

        private void DriveContacts(DrivingInput controls, Vector3 heading, bool cableDriving, bool vacuum,
            Vector3 supportNormal, int loaded, float dt)
        {
            float speed = Vector3.Dot(body.linearVelocity, heading);
            float steeringAngle = SteeringAngle;
            wheels.SetVisualMotion(speed, steeringAngle);
            bool holdOnWall = vacuum && !cableDriving;
            var weightAlongSurface = -Vector3.ProjectOnPlane(Physics.gravity, supportNormal) * body.mass;
            float frictionBudget = 0f;
            if (holdOnWall)
            {
                for (int i = 0; i < wheels.ContactCount; i++)
                    frictionBudget += FrictionLimit(wheels.Contacts[i]);
            }
            var holdingForcePerGrip = frictionBudget > 0f
                ? Vector3.ClampMagnitude(weightAlongSurface / frictionBudget, 1f) : Vector3.zero;
            var wallSupport = Vector3.zero;

            for (int i = 0; i < wheels.ContactCount; i++)
            {
                var contact = wheels.Contacts[i];
                if (contact.Load <= 0f) continue;
                var profile = contact.Surface?.Profile;
                var axleHeading = contact.Wheel < 2
                    ? Quaternion.AngleAxis(steeringAngle, body.rotation * Vector3.up) * heading : heading;
                var forward = Vector3.ProjectOnPlane(axleHeading, contact.Normal).normalized;
                var right = Vector3.Cross(contact.Normal, forward);
                float rolling = Vector3.Dot(body.linearVelocity, forward);
                float slipping = Vector3.Dot(contact.Velocity, right);
                float grip = profile ? profile.Grip : 1f;
                float drag = profile ? profile.Drag : .5f;
                float speedFactor = profile ? profile.SpeedFactor : 1f;

                float longitudinal = -rolling * drag;
                if (!cableDriving)
                {
                    if (controls.Brake > 0f)
                    {
                        if (speed > .06f) longitudinal -= Mathf.Min(braking * brakeCurve.Evaluate(controls.Brake), speed / dt);
                        else if (controls.Throttle <= 0f)
                            longitudinal -= acceleration * controls.Brake * Mathf.Clamp01(1f + speed / (maxReverseSpeed * speedFactor));
                    }
                    else if (smoothThrottle > 0f)
                        longitudinal += acceleration * smoothThrottle *
                            Mathf.Max(0f, tractionCurve.Evaluate(Mathf.Max(0f, speed) / (maxSpeed * speedFactor)));
                    else
                        longitudinal = -Mathf.Sign(rolling) * Mathf.Min(Mathf.Abs(rolling) / dt, releaseBraking + Mathf.Abs(rolling) * drag);
                }

                float lateral = -slipping * lateralDamping * grip;
                float share = body.mass / Mathf.Max(2, loaded);
                var traction = (forward * longitudinal + right * lateral) * share;
                if (!cableDriving && !vacuum && loaded >= 3 && supportNormal.y > .77f)
                    traction += weightAlongSurface * (share / body.mass);
                if (cableDriving)
                    traction += right * (smoothSteer * 1.2f * body.mass * .25f);
                float limit = FrictionLimit(contact);
                if (holdOnWall)
                {
                    // Нагруженные колёса берут на себя большую долю веса. Тяга расходует оставшийся запас сцепления.
                    var holdingForce = Vector3.ProjectOnPlane(holdingForcePerGrip * limit, contact.Normal);
                    traction = WithReservedTraction(holdingForce, traction, limit) - holdingForce;
                    wallSupport += holdingForce;
                }
                else traction = Vector3.ClampMagnitude(traction, limit);
                body.AddForceAtPosition(contact.SuspensionForce + traction, contact.Point);
            }
            // Присоска стабилизирует кузов. Удержание веса не должно доворачивать нос вниз из-за разной нагрузки осей.
            if (holdOnWall) body.AddForce(wallSupport);
        }

        private static float FrictionLimit(WheelContact contact) =>
            contact.Load * Mathf.Max(.12f, contact.Surface?.Profile?.Grip ?? 1f);

        private static Vector3 WithReservedTraction(Vector3 reserved, Vector3 requested, float limit)
        {
            if ((reserved + requested).sqrMagnitude <= limit * limit) return reserved + requested;
            float length = requested.magnitude;
            if (length < .0001f) return reserved;
            var direction = requested / length;
            float parallel = Vector3.Dot(reserved, direction);
            float headroom = limit * limit - reserved.sqrMagnitude + parallel * parallel;
            float available = Mathf.Max(0f, Mathf.Sqrt(Mathf.Max(0f, headroom)) - parallel);
            return reserved + direction * Mathf.Min(length, available);
        }

        private bool ApplyClimbGuide(Vector3 up, Vector3 tension)
        {
            if (!winch || !winch.TryGetSupportPlane(out var plane, out var normal) ||
                (!winch.IsTaut && tension.sqrMagnitude < .01f))
            {
                climbingFace = null;
                if (winch) winch.SetContactClearance(0f);
                return false;
            }

            float distance = Vector3.Dot(body.position - plane, normal);
            float alignment = Vector3.Dot(up, normal);
            if (climbingFace != winch.Support)
            {
                if (winch.State != WinchState.Retracting || normal.y > .55f ||
                    distance < .035f || distance > .44f || alignment < -.44f) return false;
                var approach = Vector3.ProjectOnPlane(up, normal);
                var toHook = Vector3.ProjectOnPlane(winch.HookPoint - body.position, normal);
                if (normal.y < -.77f && toHook.sqrMagnitude < .18f * .18f)
                {
                    if (approach.sqrMagnitude < .035f)
                        approach = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, normal);
                }
                else if (approach.sqrMagnitude < .035f || Vector3.Dot(approach.normalized, toHook) < .105f)
                    approach = toHook;
                if (approach.sqrMagnitude < .012f) return false;
                approach.Normalize();

                // Проверяем участок за крюком. Узкая кромка может держать трос, но не все четыре колеса.
                float ride = wheels.RideHeight(body.mass, 12f);
                var landing = new Pose(plane + normal * ride - approach * .31f, Quaternion.LookRotation(approach, normal));
                if (!wheels.HasSupportAt(landing, winch.Support))
                {
                    var towardHook = Vector3.ProjectOnPlane(winch.HookPoint - body.position, normal);
                    if (towardHook.sqrMagnitude < .01f) return false;
                    approach = towardHook.normalized;
                    landing = new Pose(plane + normal * ride - approach * .31f, Quaternion.LookRotation(approach, normal));
                    if (!wheels.HasSupportAt(landing, winch.Support)) return false;
                }
                climbingFace = winch.Support;
                climbHeading = approach;
            }

            var along = Vector3.ProjectOnPlane(winch.HookPoint - body.position, normal);
            // Под вертикальным крюком разрешаем короткий ход до контакта колёс с потолком.
            bool directlyUnderHook = normal.y < -.77f && along.magnitude < .20f;
            winch.SetContactClearance(directlyUnderHook ? .115f : 0f);
            float toward = Vector3.Dot(along, climbHeading);
            if (normal.y < -.77f && toward < -.1f)
                climbHeading = along.normalized;
            var desired = Vector3.Dot(along, climbHeading) > .09f
                ? Vector3.Slerp(climbHeading, along.normalized, .35f) : climbHeading;
            ApplyAttitude(normal, 220f, 25f, 160f, desired, 38f);

            // На подъёме усилие прижатия ограничено натяжением и действует только рядом с опорой.
            // Это даёт колёсам реакцию при почти касательном тросе и исчезает при его ослаблении.
            if (alignment > .38f)
            {
                float normalSpeed = Vector3.Dot(body.linearVelocity, normal);
                float gravityNormal = Vector3.Dot(Physics.gravity, normal);
                float rideHeight = wheels.RideHeight(body.mass, 11f);
                float targetLoad = normal.y < -.77f ? 7f : 0f;
                float correction = (distance - rideHeight) * 175f + normalSpeed * 19f + gravityNormal + targetLoad;
                float inward = Mathf.Clamp(correction, 0f, tension.magnitude * 1.7f);
                body.AddForce(-normal * inward, ForceMode.Acceleration);
                if (directlyUnderHook && distance < .18f)
                    body.AddForce(-normal * Mathf.Min(tension.magnitude, 8f), ForceMode.Acceleration);
                if (normal.y < -.77f && wheels.ContactCount >= 2)
                {
                    // Колёса гасят накат под потолком в конце намотки.
                    var alongCeiling = Vector3.ProjectOnPlane(body.linearVelocity, normal);
                    float brake = winch.AtMinimumLength ? 11f : 1.6f;
                    body.AddForce(-alongCeiling * brake, ForceMode.Acceleration);
                }
            }
            if (normal.y < -.77f && distance > .26f && tension.sqrMagnitude > 1f)
            {
                // Ограничиваем раскачку до контакта с потолком.
                var horizontalVelocity = Vector3.ProjectOnPlane(body.linearVelocity, normal);
                body.AddForce(-horizontalVelocity * 7f, ForceMode.Acceleration);
            }
            return true;
        }

        private void ApplyAttitude(Vector3 normal, float spring, float damping, float limit,
            Vector3 heading = default, float yawSpring = 0f)
        {
            var rotation = body.rotation;
            var up = rotation * Vector3.up;
            var tilt = Quaternion.FromToRotation(up, normal);
            tilt.ToAngleAxis(out float angle, out var axis);
            var tiltVelocity = Vector3.ProjectOnPlane(body.angularVelocity, normal);
            var correction = axis * (Mathf.DeltaAngle(0f, angle) * Mathf.Deg2Rad * spring) - tiltVelocity * damping;
            if (yawSpring > 0f)
            {
                var forward = tilt * (rotation * Vector3.forward);
                float yaw = Vector3.SignedAngle(forward, heading, normal) * Mathf.Deg2Rad;
                correction += normal * (yaw * yawSpring - Vector3.Dot(body.angularVelocity, normal) * 8f);
            }
            body.AddTorque(Vector3.ClampMagnitude(correction, limit), ForceMode.Acceleration);
        }

        private bool UpdateDebugTransition(float dt)
        {
#if UNITY_EDITOR
            bool debug = inputProvider is InputMapper mapper && mapper.isActiveAndEnabled && mapper.Source == InputSource.Debug;
            bool requested = debug && ((InputMapper)inputProvider).ConsumeSupportTransition();
            if (!debug || !AllowEditorSurfaceTransition)
            {
                debugSupport = false;
                if (transitioning) body.isKinematic = transitioning = false;
                return false;
            }
            if (transitioning)
            {
                transitionTime += dt;
                var pose = transition.Evaluate(transitionTime / GravityAligner.Duration);
                body.MovePosition(pose.position);
                body.MoveRotation(pose.rotation);
                if (transitionTime + .0001f >= GravityAligner.Duration)
                {
                    body.position = pose.position;
                    body.rotation = pose.rotation;
                    body.isKinematic = transitioning = false;
                    debugUp = transition.TargetUp;
                    debugSupport = debugUp.y < .98f;
                }
                return true;
            }
            if (requested && !suctionTurning && cableLandingTarget is null && !(winch && winch.Attached) &&
                GravityAligner.TryPlan(body, hull, wheels, out transition))
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = transitioning = true;
                transitionTime = 0f;
                return true;
            }
#endif
            return false;
        }

        private bool UpdateSuctionTurn(DrivingInput controls, Vector3 heading, float dt)
        {
            if (!suction.IsOn || (winch && winch.Attached))
            {
                if (suctionTurning) body.isKinematic = suctionTurning = false;
                return false;
            }

            if (!suctionTurning)
            {
                float speed = Vector3.Dot(body.linearVelocity, heading);
                float direction = controls.Throttle > .15f ? 1f : controls.Brake > .2f && speed < .04f ? -1f : 0f;
                if (direction == 0f || Mathf.Abs(speed) > .36f ||
                    !GravityAligner.TryPlanSuction(body, hull, wheels, heading * direction, out suctionTurn))
                    return false;

                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = suctionTurning = true;
                suctionTurnTime = 0f;
            }

            suctionTurnTime += dt;
            var pose = suctionTurn.Evaluate(suctionTurnTime / GravityAligner.Duration);
            if (suctionTurnTime + .0001f < GravityAligner.Duration)
            {
                body.MovePosition(pose.position);
                body.MoveRotation(pose.rotation);
                return true;
            }

            body.position = pose.position;
            body.rotation = pose.rotation;
            body.isKinematic = suctionTurning = false;
            return true;
        }

        private bool UpdateCableLanding(float dt)
        {
            bool landing = cableLandingTarget is not null;
            if (!winch || !TryGetCableLandingPlane(out var point, out var normal) ||
                winch.State == WinchState.PayingOut || (landing && cableLandingTarget != winch.Support))
            {
                if (landing)
                {
                    cableLandingTarget = null;
                    body.isKinematic = false;
                }
                return false;
            }

            if (!landing)
            {
                if (suctionTurning || winch.IsRestingOnShelf || winch.State != WinchState.Retracting || (!winch.IsTaut && winch.CableLength > .36f) ||
                    !TryPlanCableLanding(point, normal))
                    return false;

                winch.SetContactClearance(normal.y < 0f ? .115f : 0f);
                climbingFace = null;
                cableLandingTarget = winch.Support;
                cableLandingTime = 0f;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
            }

            // A shelf star must not finish the climb after a tap of the reel button.
            if (cableLanding.IsStarLift && winch.State != WinchState.Retracting)
                return true;
            cableLandingTime += dt;
            var pose = cableLanding.Evaluate(cableLandingTime / cableLanding.Duration);
            if (cableLanding.GoesAroundEdge && !GravityAligner.IsClear(pose, hull, wheels.SupportMask, -.002f))
            {
                cableLandingTarget = null;
                body.isKinematic = false;
                return false;
            }

            if (cableLandingTime + .0001f < cableLanding.Duration)
            {
                body.MovePosition(pose.position);
                body.MoveRotation(pose.rotation);
                return true;
            }

            body.position = pose.position;
            body.rotation = pose.rotation;
            body.isKinematic = false;
            // The final MovePosition velocity belongs to the guide, not the wheels.
            if (winch.GuidesOntoShelf)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            cableLandingTarget = null;
            winch.HoldOnShelf(winch.CableOriginAt(pose.position, pose.rotation));
            return true;
        }

        private bool TryPlanCableLanding(Vector3 point, Vector3 normal)
        {
            if (GravityAligner.TryPlanCableLanding(body, hull, wheels, winch.Support, point, normal, out cableLanding))
                return true;

            return winch.GuidesOntoShelf && winch.IsTaut &&
                GravityAligner.TryPlanShelfHandoff(body, hull, wheels, winch.Support, point,
                    winch.Anchor, out cableLanding);
        }

        private bool TryGetCableLandingPlane(out Vector3 point, out Vector3 normal)
        {
            normal = Vector3.up;
            return winch.TryGetShelfLandingPlane(out point) ||
                (suction.IsOn && winch.TryGetSupportPlane(out point, out normal));
        }

        internal void SetCheckpoint(Pose pose)
        {
            if (!respawning) checkpointPose = pose;
        }

        internal void PlaceAtCheckpoint(Pose pose)
        {
            SetCheckpoint(pose);
            body.position = pose.position;
            body.rotation = pose.rotation;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            Physics.SyncTransforms();
        }

        internal void ReturnToCheckpoint()
        {
            if (respawning) return;
            respawning = true;
            movedToCheckpoint = false;
            respawnElapsed = 0f;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
            }
        }

        private void AdvanceRespawn(float dt)
        {
            if (inputProvider is InputMapper mapper)
            {
                mapper.ConsumeWinchFire();
                mapper.ConsumeSuctionToggle();
                mapper.ConsumeSupportTransition();
            }
            respawnElapsed += dt;
            if (!movedToCheckpoint && respawnElapsed >= FadeOut)
            {
                var destination = wheels.RestOnLevelSupport(checkpointPose, body.mass);
                body.position = destination.position;
                body.rotation = destination.rotation;
                wheels.Sample(body, body.rotation * Vector3.up);
                if (winch) winch.ResetForCheckpoint();
                if (suction) suction.ResetForCheckpoint();
                debugUp = Vector3.up;
                debugSupport = transitioning = false;
                suctionTurning = false;
                cableLandingTarget = null;
                climbingFace = null;
                sealedFace = null;
                hullSupportNormal = Vector3.zero;
                smoothSteer = smoothThrottle = 0f;
                EndFall();
                movedToCheckpoint = true;
            }
            if (respawnElapsed < FadeOut + FadeIn) return;
            body.isKinematic = false;
            respawning = false;
        }

        private void OnGUI()
        {
            if (!respawning || Event.current.type != EventType.Repaint || UnityEngine.XR.XRSettings.isDeviceActive) return;
            var previousColor = GUI.color;
            var previousDepth = GUI.depth;
            GUI.depth = -1000;
            GUI.color = new Color(0f, 0f, 0f, RespawnOpacity);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = previousColor;
            GUI.depth = previousDepth;
        }

    }
}
