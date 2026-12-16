// SPEC §6, M3. Управляет длиной и визуалом троса; силы применяет CarController.
using UnityEngine;

namespace Nook
{
    public enum WinchState { Idle, AttachedHolding, Retracting, PayingOut, Returning }

    /// <summary>Прицел, зацеп, длина троса и расчёт одностороннего натяжения.</summary>
    public sealed class WinchController : MonoBehaviour
    {
        [SerializeField] private LineRenderer cable;
        [SerializeField] private Transform cableExit;
        [SerializeField] private Renderer hook;
        [SerializeField] private Renderer reticle;
        [SerializeField] private Vector3 localCableMount = new(0f, 0f, .085f);
        [SerializeField] private LayerMask shotMask = ~(1 << 2);
        [SerializeField, Min(.25f)] private float maxLength = 2f;
        [SerializeField, Min(.05f)] private float minLength = .25f;
        [SerializeField, Min(.01f)] private float reelSpeed = .30f;
        [SerializeField, Min(.01f)] private float payOutSpeed = .40f;
        [SerializeField, Range(0,1)] private float throttleBoost = .45f;
        [SerializeField, Min(1)] private float maxAcceleration = 52f;
        [SerializeField, Min(0)] private float mouseDegreesPerPixel = .17f;
        private static readonly Color ReadyColor = new(.18f,.83f,.60f);
        private static readonly Color NeutralColor = new(.85f,.88f,.90f);
        private static readonly Color BusyColor = new(.96f, .72f, .34f);
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private MaterialPropertyBlock colors;
        private Vector2 aimAngles;
        private float returnRemaining;
        private Vector3 returnFrom;
        private WinchAnchor highlighted;
        private Collider surfaceHit;
        private WinchSurface surface;
        private Rigidbody attachedBody;
        private InputMapper input;
        private Camera aimView;
        private Vector3 localHit;
        private Vector3 bodyHookPoint;
        private Vector3 localNormal;
        private float contactClearance;
        private float attachmentAge;
        private bool unlimitedLength;
        private readonly Vector3[] cableCorners = new Vector3[8];
        private int cableCornerCount;
        private bool restingOnShelf;
        private readonly RaycastHit[] cableHits = new RaycastHit[16];
        private const float InitialSlack = .025f;
        private const float EngagementTime = .16f;
        private Vector3 AttachmentPoint => Anchor ? Anchor.transform.position
            : PullsBody ? attachedBody.transform.position + attachedBody.transform.rotation * bodyHookPoint
            : surfaceHit.transform.TransformPoint(localHit);
        internal Vector3 HookPoint => Attached ? PhysicsAttachmentPoint : CableOrigin;
        private Vector3 PhysicsAttachmentPoint => PullsBody
            ? attachedBody.position + attachedBody.rotation * bodyHookPoint
            : AttachmentPoint;
        internal bool AtMinimumLength => CableLength <= WorkingMinimum + .003f;
        private float WorkingMinimum => PullsBody ? .06f
            : LandingSurface ? Mathf.Min(minLength, .14f)
            : contactClearance > 0f ? Mathf.Min(minLength, contactClearance) : minLength;
        private float Range => unlimitedLength ? float.PositiveInfinity : maxLength;

        internal bool UnlimitedLength
        {
            get => unlimitedLength;
            set
            {
                unlimitedLength = value;
                if (value || !Attached) return;
                if (Vector3.Distance(CableOrigin, AttachmentPoint) > maxLength) BeginReturn(AttachmentPoint);
                else CableLength = Mathf.Min(CableLength, maxLength);
            }
        }

        public Vector3 CableOrigin => CableOriginAt(transform.position, transform.rotation);

        internal Vector3 CableOriginAt(Vector3 position, Quaternion rotation) => position + rotation * localCableMount;

        internal bool Available { get; set; } = true;
        public WinchState State { get; private set; }
        public WinchAnchor Anchor { get; private set; }
        public float CableLength { get; private set; }
        public Collider AttachedSurface => surfaceHit;
        public bool Attached => Anchor != null || surfaceHit != null;
        private Collider LandingSurface => surfaceHit && surface && !PullsBody ? surface.LandingSurface : null;
        internal bool GuidesOntoShelf => Anchor ? Anchor.GuidesOntoShelf : LandingSurface != null;
        internal Collider Support => Anchor ? Anchor.Support : LandingSurface ? LandingSurface
            : surfaceHit && !PullsBody && surfaceHit.gameObject.layer == 0 ? surfaceHit : null;
        internal bool PullsBody => attachedBody && !attachedBody.isKinematic;
        private bool IsInteractable => Anchor && Anchor.IsInteractable;
        public bool IsTaut { get; private set; }
        internal event System.Action<Vector3, bool> ShotResolved;
        internal event System.Action Returned;

        private void Awake()
        {
            input = GetComponent<InputMapper>();
            if (reticle) aimView = GetComponentInChildren<Camera>(true);
        }

        /// <summary>Настраивает отдельные визуальные компоненты крюка, троса и прицела.</summary>
        public void Configure(LineRenderer line, Renderer hookVisual, Renderer aimVisual)
        {
            cable = line;
            hook = hookVisual;
            reticle = aimVisual;
        }

        internal void Aim(Vector2 value, bool mouse)
        {
            if (!mouse && State != WinchState.Idle) return;
            aimAngles = mouse ? aimAngles + value * mouseDegreesPerPixel : Vector2.ClampMagnitude(value, 1f) * 65f;
            aimAngles.x = Mathf.Clamp(aimAngles.x, -78f, 78f);
            aimAngles.y = Mathf.Clamp(aimAngles.y, -65f, 80f);
        }

        internal Quaternion AimRotation => Quaternion.Euler(-aimAngles.y, aimAngles.x, 0f);

        private Vector3 AimDirection(Quaternion rotation) => rotation * AimRotation * Vector3.forward;

        private bool Trace(Vector3 origin, Quaternion rotation, out RaycastHit hit) =>
            Physics.Raycast(origin, AimDirection(rotation), out hit, Range, shotMask, QueryTriggerInteraction.Collide);

        internal bool TryGetAimHit(out RaycastHit hit) =>
            Trace(CableOrigin, transform.rotation, out hit) && AnchorAt(hit)?.GuidesOntoShelf != true;

        private static WinchAnchor AnchorAt(RaycastHit hit)
        {
            var target = hit.collider.GetComponentInParent<WinchAnchor>();
            return target && target.isActiveAndEnabled && target.CompareTag("WinchAnchor") ? target : null;
        }

        private static WinchSurface SurfaceAt(RaycastHit hit)
        {
            if (hit.collider.isTrigger) return null;
            var target = hit.collider.GetComponentInParent<WinchSurface>();
            return target && target.AllowsHook ? target : null;
        }

        internal void Step(DrivingInput controls, bool fire, Vector3 origin, Quaternion rotation, float dt, bool starLift = false)
        {
            if (!Available) return;
            if (State == WinchState.Returning)
            {
                returnRemaining -= dt;
                if (returnRemaining <= 0f)
                {
                    State = WinchState.Idle;
                    Returned?.Invoke();
                }
                return;
            }
            if (State != WinchState.Idle && !(Anchor ? Anchor.isActiveAndEnabled
                : surfaceHit && surfaceHit.enabled && surface && surface.AllowsHook))
            {
                BeginReturn(Attached ? AttachmentPoint : origin);
                return;
            }
            if (fire)
            {
                if (Attached) BeginReturn(AttachmentPoint);
                else if (State == WinchState.Idle)
                {
                    bool hitSomething = Trace(origin, rotation, out var hit);
                    var target = hitSomething ? AnchorAt(hit) : null;
                    var targetSurface = hitSomething && !target ? SurfaceAt(hit) : null;
                    float distance = target ? Vector3.Distance(origin, target.transform.position) : hit.distance;
                    if ((target || targetSurface) && distance <= Range)
                    {
                        Anchor = target;
                        if (targetSurface)
                        {
                            surface = targetSurface;
                            surfaceHit = hit.collider;
                            localHit = surfaceHit.transform.InverseTransformPoint(hit.point);
                            localNormal = surfaceHit.transform.InverseTransformDirection(hit.normal);
                            attachedBody = hit.rigidbody;
                            if (attachedBody)
                                bodyHookPoint = Quaternion.Inverse(attachedBody.rotation) * (hit.point - attachedBody.position);
                        }
                        CableLength = Mathf.Clamp(distance + InitialSlack, WorkingMinimum, Range);
                        attachmentAge = 0f;
                        State = WinchState.AttachedHolding;
                        ShotResolved?.Invoke(hit.point, true);
                    }
                    else
                    {
                        var miss = hitSomething ? hit.point : origin + AimDirection(rotation) * maxLength;
                        BeginReturn(miss);
                        ShotResolved?.Invoke(miss, false);
                    }
                }
            }
            if (!Attached) return;
            attachmentAge += dt;
            if (controls.WinchRetract == controls.WinchPayOut) State = WinchState.AttachedHolding;
            else State = controls.WinchRetract ? WinchState.Retracting : WinchState.PayingOut;
            if (State == WinchState.Retracting && !restingOnShelf)
            {
                var tuning = input ? input.Settings.axes : null;
                float speed = tuning != null ? tuning.reelSpeed : reelSpeed;
                float boost = tuning != null ? tuning.throttleBoost : throttleBoost;
                float amount = speed * (1f + (IsInteractable ? 0f : controls.Throttle * boost)) * dt;
                float available = Mathf.Min(amount, Mathf.Max(0f, CableLength - WorkingMinimum));
                CableLength -= available;
                // На направляющей ход предмета не ограничен минимальной длиной троса для подъёма машины.
                if (IsInteractable && Vector3.Distance(origin, AttachmentPoint) <= Range) Anchor.Pull(amount);
            }
            else if (State == WinchState.PayingOut)
                CableLength = Mathf.Min(Range, CableLength + (input ? input.Settings.axes.payoutSpeed : payOutSpeed) * dt);
            cableCornerCount = RouteAroundShelf(origin, PhysicsAttachmentPoint);
            float length = PathLength(origin, PhysicsAttachmentPoint);
            // Keep the guided cable at its actual routed length. Paying out or interrupting
            // the lift must not release an artificial spring impulse into the chassis.
            if (starLift) CableLength = Mathf.Max(WorkingMinimum, length);
            IsTaut = !IsInteractable && length - CableLength >= -.035f;
        }

        private float PathLength(Vector3 origin, Vector3 end)
        {
            float length = 0f;
            for (int i = 0; i < cableCornerCount; i++)
            {
                length += Vector3.Distance(origin, cableCorners[i]);
                origin = cableCorners[i];
            }

            return length + Vector3.Distance(origin, end);
        }

        private int RouteAroundShelf(Vector3 origin, Vector3 end)
        {
            if (IsInteractable) return 0;
            int bends = 0;
            int segment = 0;
            while (segment <= bends && bends <= cableCorners.Length - 2)
            {
                Vector3 start = segment == 0 ? origin : cableCorners[segment - 1];
                Vector3 finish = segment == bends ? end : cableCorners[segment];
                var obstacle = FindCableObstacle(start, finish);
                if (!obstacle || !TryBypass(obstacle, start, finish, out var first, out var second))
                {
                    segment++;
                    continue;
                }

                int added = first == second ? 1 : 2;
                System.Array.Copy(cableCorners, segment, cableCorners, segment + added, bends - segment);
                cableCorners[segment] = first;
                if (added == 2) cableCorners[segment + 1] = second;
                bends += added;
            }

            return bends;
        }

        private Collider FindCableObstacle(Vector3 start, Vector3 end)
        {
            Vector3 offset = end - start;
            float distance = offset.magnitude;
            if (distance <= .008f) return null;
            int hits = Physics.RaycastNonAlloc(start, offset / distance, cableHits,
                distance - .005f, shotMask, QueryTriggerInteraction.Ignore);
            Collider obstacle = null;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < hits; i++)
            {
                RaycastHit hit = cableHits[i];
                if (hit.distance >= nearest || hit.collider == surfaceHit ||
                    (hit.collider.attachedRigidbody && hit.collider.attachedRigidbody == attachedBody)) continue;
                obstacle = hit.collider;
                nearest = hit.distance;
            }

            return obstacle;
        }

        private static bool TryBypass(Collider shelf, Vector3 origin, Vector3 end, out Vector3 first, out Vector3 second)
        {
            first = second = default;
            const float clearance = .014f;
            var box = shelf as BoxCollider;
            Transform frame = box ? box.transform : null;
            Vector3 scale = frame ? frame.lossyScale : Vector3.one;
            Vector3 center = box ? box.center : shelf.bounds.center;
            Vector3 half = (box ? box.size * .5f : shelf.bounds.extents) + new Vector3(
                clearance / Mathf.Max(.001f, Mathf.Abs(scale.x)), clearance / Mathf.Max(.001f, Mathf.Abs(scale.y)),
                clearance / Mathf.Max(.001f, Mathf.Abs(scale.z)));
            Vector3 middle = (origin + end) * .5f;
            middle = (frame ? frame.InverseTransformPoint(middle) : middle) - center;
            System.Span<Vector3> edges = stackalloc Vector3[12];
            System.Span<bool> fromCar = stackalloc bool[12];
            System.Span<bool> fromHook = stackalloc bool[12];

            int count = 0;
            for (int axis = 0; axis < 3; axis++)
            {
                int side = (axis + 1) % 3;
                int other = (axis + 2) % 3;
                for (int signs = 0; signs < 4; signs++)
                {
                    Vector3 local = Vector3.zero;
                    local[axis] = Mathf.Clamp(middle[axis], -half[axis], half[axis]);
                    local[side] = (signs & 1) == 0 ? -half[side] : half[side];
                    local[other] = (signs & 2) == 0 ? -half[other] : half[other];
                    Vector3 edge = frame ? frame.TransformPoint(center + local) : center + local;
                    edges[count] = edge;
                    fromCar[count] = !Blocks(shelf, origin, edge);
                    fromHook[count++] = !Blocks(shelf, edge, end);
                }
            }

            float best = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                if (!fromCar[i]) continue;
                float prefix = Vector3.Distance(origin, edges[i]);
                for (int j = 0; j < count; j++)
                {
                    if (!fromHook[j]) continue;
                    float length = prefix + Vector3.Distance(edges[i], edges[j]) + Vector3.Distance(edges[j], end);
                    if (length >= best || (i != j && Blocks(shelf, edges[i], edges[j]))) continue;
                    best = length;
                    first = edges[i];
                    second = edges[j];
                }
            }

            return best < float.PositiveInfinity;
        }

        private static bool Blocks(Collider shelf, Vector3 start, Vector3 end)
        {
            Vector3 offset = end - start;
            float distance = offset.magnitude;
            return distance > .005f && shelf.Raycast(new Ray(start, offset / distance), out _, distance - .003f);
        }

        internal void HoldOnShelf(Vector3 origin)
        {
            if (!GuidesOntoShelf) return;
            restingOnShelf = true;
            cableCornerCount = RouteAroundShelf(origin, PhysicsAttachmentPoint);
            CableLength = Mathf.Max(CableLength, PathLength(origin, PhysicsAttachmentPoint) + InitialSlack);
        }

        internal bool IsRestingOnShelf => restingOnShelf;

        internal void SetContactClearance(float clearance) => contactClearance = clearance;

        internal bool TryGetShelfLandingPlane(out Vector3 point)
        {
            point = default;
            if (!GuidesOntoShelf || !Support) return false;
            Bounds bounds = Support.bounds;
            Vector3 fromAbove = new(bounds.center.x, bounds.max.y + .1f, bounds.center.z);
            if (!Support.Raycast(new Ray(fromAbove, Vector3.down), out var hit, .2f) || hit.normal.y < .98f)
                return false;

            point = hit.point;
            return true;
        }

        internal bool TryGetSupportPlane(out Vector3 point, out Vector3 normal)
        {
            point = normal = Vector3.zero;
            if (!Support || IsInteractable) return false;
            if (surfaceHit)
            {
                point = AttachmentPoint;
                normal = surfaceHit.transform.TransformDirection(localNormal);
                return true;
            }
            normal = Anchor.transform.forward;
            if (!Support.Raycast(new Ray(AttachmentPoint + normal * .09f, -normal), out var hit, .24f)) return false;
            point = hit.point;
            normal = hit.normal;
            return true;
        }

        internal Vector3 Acceleration(Vector3 origin, Vector3 velocity, float mass, Vector3 gravity, float dt)
        {
            if (!Attached || IsInteractable) return Vector3.zero;
            var point = PhysicsAttachmentPoint;
            bool moving = PullsBody;
            var offset = (cableCornerCount > 0 ? cableCorners[0] : point) - origin;
            float distance = offset.magnitude;
            if (distance < .001f) return Vector3.zero;
            var axis = offset / distance;
            float radial = Vector3.Dot(moving ? velocity - attachedBody.GetPointVelocity(point) : velocity, axis);
            float stretch = PathLength(origin, point) - CableLength;
            float engagement = Mathf.Clamp01(attachmentAge / EngagementTime);
            // Упругий трос тянет только вдоль линии от передней проушины к крюку.
            float extension = stretch - radial * dt;
            if (extension <= 0f) return Vector3.zero;
            const float stiffness = 410f;
            const float damping = 24f;
            float gravityLoad = moving ? 0f : Mathf.Max(0f, -Vector3.Dot(gravity, axis)) * Mathf.Clamp01(stretch / .03f);
            float tension = (stiffness * extension - damping * radial + gravityLoad)
                / (1f + damping * dt + stiffness * dt * dt);
            // For a movable target the relative acceleration is split between both masses.
            float massShare = moving ? attachedBody.mass / (mass + attachedBody.mass) : 1f;
            return axis * Mathf.Clamp(tension, 0f, maxAcceleration) * (engagement * massShare);
        }

        internal void PullTarget(Vector3 force)
        {
            if (!PullsBody) return;
            if (State == WinchState.Retracting && attachedBody.constraints == RigidbodyConstraints.FreezeAll &&
                attachedBody.TryGetComponent<BatteryParcel>(out var parcel))
                parcel.ReleaseFromShelf();
            Vector3 point = PhysicsAttachmentPoint;
            Vector3 pull = cableCornerCount > 0 ? (cableCorners[cableCornerCount - 1] - point).normalized * force.magnitude : -force;
            attachedBody.AddForceAtPosition(pull, point);
        }

        internal void ResetForCheckpoint()
        {
            BeginReturn(CableOrigin);
            State = WinchState.Idle;
            returnRemaining = 0f;
            aimAngles = Vector2.zero;
        }

        private void BeginReturn(Vector3 position)
        {
            if (Anchor) position = Anchor.VisualPoint;
            Anchor = null; surface = null; surfaceHit = null; IsTaut = false; CableLength = contactClearance = 0f;
            attachedBody = null;
            cableCornerCount = 0;
            restingOnShelf = false;
            returnFrom = position;
            returnRemaining = .22f;
            State = WinchState.Returning;
        }

        private void LateUpdate()
        {
            var origin = CableOrigin;
            // Крепление физического троса и выход троса на модели могут различаться.
            var visualOrigin = cableExit ? cableExit.position : origin;
            bool returning = State == WinchState.Returning;
            bool show = Attached || returning;
            var end = Attached ? (Anchor ? Anchor.VisualPoint : AttachmentPoint) : Vector3.Lerp(visualOrigin, returnFrom, returnRemaining / .22f);
            if (cable)
            {
                cable.enabled = show;
                if (show)
                {
                    float sag = cableCornerCount == 0 && Attached && State == WinchState.AttachedHolding && !IsTaut
                        ? Mathf.Min(.12f, Mathf.Max(0f, CableLength - Vector3.Distance(origin,end)) * .4f) : 0f;
                    Vector3 middle = (visualOrigin + end) * .5f + Vector3.down * sag;
                    if (sag > 0f &&
                        (FindCableObstacle(visualOrigin, middle) || FindCableObstacle(middle, end))) sag = 0f;
                    cable.positionCount = sag > 0f ? 3 : 2 + cableCornerCount;
                    Vector3 firstLeg = cableCornerCount > 0 ? cableCorners[0] : end;
                    Vector3 start = Attached && FindCableObstacle(visualOrigin, firstLeg) &&
                        !FindCableObstacle(origin, firstLeg) ? origin : visualOrigin;
                    cable.SetPosition(0, start);
                    for (int i = 0; i < cableCornerCount; i++) cable.SetPosition(i + 1, cableCorners[i]);
                    if (sag > 0f) cable.SetPosition(1, middle);
                    cable.SetPosition(cable.positionCount - 1, end);
                }
            }
            if (hook)
            {
                hook.enabled = show;
                if (show)
                {
                    hook.transform.position = end;
                    var towardCar = (cableCornerCount > 0 ? cableCorners[cableCornerCount - 1] : visualOrigin) - end;
                    if (towardCar.sqrMagnitude > .000001f) hook.transform.rotation = Quaternion.LookRotation(towardCar);
                }
            }
            if (!reticle) return;
            reticle.enabled = Available && (!input || !input.Suspended);
            if (!reticle.enabled)
            {
                Highlight(null);
                return;
            }
            bool hitSomething = Trace(origin, transform.rotation, out var hit);
            bool ready = State == WinchState.Idle;
            var target = ready && hitSomething ? AnchorAt(hit) : null;
            if (target && Vector3.Distance(origin, target.transform.position) > Range) target = null;
            Highlight(PlayerOptions.Current.signals ? target : null);
            var direction = AimDirection(transform.rotation);
            var point = hitSomething ? hit.point : origin + direction * maxLength;
            var viewingDirection = aimView ? point - aimView.transform.position : direction * maxLength;
            if (viewingDirection.sqrMagnitude < .000001f) viewingDirection = direction;
            var markerRotation = Quaternion.LookRotation(viewingDirection, aimView ? aimView.transform.up : transform.up);
            reticle.transform.SetPositionAndRotation(point, markerRotation);
            reticle.transform.localScale = Vector3.one * PlayerOptions.Current.sightSize * Mathf.Clamp(viewingDirection.magnitude * .046f, .006f, .12f);
            colors ??= new MaterialPropertyBlock();
            colors.SetFloat("_Shape", PlayerOptions.Current.sightShape);
            colors.SetFloat("_Contrast", PlayerOptions.Current.contrast ? 1 : 0);
            colors.SetColor(BaseColor, !PlayerOptions.Current.signals ? NeutralColor : !ready ? BusyColor :
                (target || (hitSomething && SurfaceAt(hit)) ? ReadyColor : NeutralColor));
            reticle.SetPropertyBlock(colors);
        }
        private void Highlight(WinchAnchor target)
        {
            if (target == highlighted) return;
            if (highlighted) highlighted.SetHighlighted(false);
            highlighted = target;
            if (highlighted) highlighted.SetHighlighted(true);
        }

        private void OnDisable() => Highlight(null);
    }
}
