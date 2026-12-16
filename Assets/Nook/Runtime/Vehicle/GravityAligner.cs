// SPEC §4. Дуги для перехода между опорами.
using System;
using UnityEngine;

namespace Nook
{
    /// <summary>Строит дугу между двумя близкими перпендикулярными опорами.</summary>
    public static class GravityAligner
    {
        public const float Duration = .5f;
        private const float MinDistance = .26f;
        private const float MaxDistance = .55f;

        /// <summary>Положение и ориентация на дуге, с плавным стартом и остановкой.</summary>
        public readonly struct Transition
        {
            private readonly Vector3 pivot;
            private readonly float radius;
            private readonly Quaternion from, to;
            private readonly Vector3 startOffset;
            public Vector3 TargetUp => to * Vector3.up;

            internal Transition(Vector3 pivot, float radius, Quaternion from, Quaternion to, Vector3 startOffset = default)
            {
                this.pivot = pivot; this.radius = radius; this.from = from; this.to = to;
                this.startOffset = startOffset;
            }

            public Pose Evaluate(float progress)
            {
                float eased = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress));
                var rotation = Quaternion.Slerp(from, to, eased);
                // Allow the chassis to clear the corner as the nose begins rotating.
                float remainingOffset = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress / .42f));
                var position = pivot - (rotation * Vector3.up) * radius + startOffset * remainingOffset;
                return new Pose(position, rotation);
            }
        }

        internal readonly struct CableLanding
        {
            private readonly Pose start, end;
            private readonly Pose[] via;
            internal bool IsStarLift { get; }
            internal float Duration { get; }
            internal bool GoesAroundEdge => via.Length > 0;

            internal CableLanding(Pose start, Pose end, bool starLift = false, params Pose[] via)
            {
                this.start = start;
                this.end = end;
                this.via = via;
                IsStarLift = starLift;
                Duration = GravityAligner.Duration + via.Length * .16f;
                if (!starLift) return;

                // Time the actual arc, including easing, by its fastest part and the total turn.
                float duration = 1.5f * Quaternion.Angle(start.rotation, end.rotation) / 105f;
                const int samples = 32;
                Vector3 previous = start.position;
                for (int i = 1; i <= samples; i++)
                {
                    Vector3 next = LiftPosition(Mathf.SmoothStep(0f, 1f, (float)i / samples));
                    duration = Mathf.Max(duration, samples * Vector3.Distance(previous, next) / .68f);
                    previous = next;
                }
                Duration = Mathf.Max(Duration, duration);
            }

            // Join two quadratic curves at a shared tangent outside the lip.
            private Vector3 LiftPosition(float t)
            {
                Vector3 lower = via[0].position, upper = via[1].position;
                Vector3 middle = (lower + upper) * .5f;
                return t < .5f ? Curve(start.position, lower, middle, t * 2f)
                                : Curve(middle, upper, end.position, t * 2f - 1f);

                static Vector3 Curve(Vector3 a, Vector3 b, Vector3 c, float u) =>
                    Vector3.Lerp(Vector3.Lerp(a, b, u), Vector3.Lerp(b, c, u), u);
            }

            internal Pose Evaluate(float progress)
            {
                if (IsStarLift)
                {
                    float eased = Mathf.SmoothStep(0f, 1f, progress);
                    return new Pose(LiftPosition(eased), Quaternion.Slerp(start.rotation, end.rotation, eased));
                }
                float path = Mathf.Clamp01(progress) * (via.Length + 1);
                int segment = Mathf.Min(Mathf.FloorToInt(path), via.Length);
                Pose from = segment == 0 ? start : via[segment - 1];
                Pose to = segment == via.Length ? end : via[segment];
                float t = Mathf.SmoothStep(0f, 1f, path - segment);
                float turn = via.Length == 0 ? Mathf.SmoothStep(0f, 1f, progress / .72f) : t;
                return new Pose(Vector3.Lerp(from.position, to.position, t), Quaternion.Slerp(from.rotation, to.rotation, turn));
            }
        }

        /// <summary>Проверяет опоры, конечные контакты колёс и свободную траекторию кузова.</summary>
        public static bool TryPlan(Rigidbody body, BoxCollider hull, WheelPhysics wheels, out Transition transition)
        {
            transition = default;
            if (!hull || wheels.ContactCount != 4) return false;
            var up = body.rotation * Vector3.up;
            var forward = body.rotation * Vector3.forward;
            if (!Physics.Raycast(body.position, -up, out var support, .18f, wheels.SupportMask, QueryTriggerInteraction.Ignore)
                || Vector3.Dot(up, support.normal) < .98f
                || !Physics.Raycast(body.position + up * .18f, forward, out var next, MaxDistance, wheels.SupportMask, QueryTriggerInteraction.Ignore)
                || Mathf.Abs(Vector3.Dot(up, next.normal)) > .03f
                || Vector3.Dot(forward, -next.normal) < .94f)
                return false;

            float reach = Vector3.Dot(body.position - next.point, next.normal);
            if (reach > MaxDistance || reach < MinDistance) return false;
            float radius = reach - support.distance;
            if (radius <= 0f) return false;
            var target = Quaternion.FromToRotation(up, next.normal) * body.rotation;
            var plan = new Transition(body.position + up * radius, radius, body.rotation, target);
            if (!wheels.HasSupportAt(plan.Evaluate(1f), next.collider)) return false;
            if (!ClearPath(plan.Evaluate, hull, wheels.SupportMask, .006f)) return false;
            transition = plan;
            return true;
        }

        internal static bool TryPlanSuction(Rigidbody body, BoxCollider hull, WheelPhysics wheels,
            Vector3 travel, out Transition transition)
        {
            transition = default;
            if (!hull || wheels.ContactCount < 3) return false;
            var position = body.position;
            var up = body.rotation * Vector3.up;
            var mask = wheels.SupportMask;
            if (!Physics.Raycast(position, -up, out var current, .18f, mask, QueryTriggerInteraction.Ignore) ||
                Vector3.Dot(up, current.normal) < .94f || !AllowsSuction(current.collider) ||
                !Physics.Raycast(position + up * .11f, travel, out var next, .245f, mask, QueryTriggerInteraction.Ignore) ||
                Mathf.Abs(Vector3.Dot(up, next.normal)) > .23f || Vector3.Dot(travel, -next.normal) < .84f ||
                !AllowsSuction(next.collider))
                return false;

            float reach = Vector3.Dot(position - next.point, next.normal);
            var targetRotation = Quaternion.FromToRotation(up, next.normal) * body.rotation;
            // At a tight corner, create enough clearance for the rear axle to leave the previous face.
            for (float clearance = Mathf.Max(reach, .19f); clearance <= .29f; clearance += .025f)
            {
                float radius = clearance - current.distance;
                var adjustment = next.normal * (clearance - reach);
                var plan = new Transition(position + adjustment + up * radius, radius,
                    body.rotation, targetRotation, -adjustment);
                if (!wheels.HasSupportAt(plan.Evaluate(1f), next.collider) || !ClearPath(plan.Evaluate, hull, mask, -.002f))
                    continue;
                transition = plan;
                return true;
            }
            return false;
        }

        internal static bool TryPlanCableLanding(Rigidbody body, BoxCollider hull, WheelPhysics wheels,
            Collider target, Vector3 anchor, Vector3 normal, out CableLanding landing)
        {
            landing = default;
            if (!hull || Mathf.Abs(normal.y) < .78f || !AllowsSuction(target)) return false;

            var offset = body.position - anchor;
            float distance = Vector3.Dot(offset, normal);
            var along = Vector3.ProjectOnPlane(offset, normal);
            if (distance < .045f || distance > .48f || along.sqrMagnitude > .45f * .45f) return false;
            var localUp = body.rotation * Vector3.up;
            if (distance < .14f && Vector3.Dot(localUp, normal) > .97f && wheels.ContactCount >= 3) return false;

            var forward = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, normal);
            if (forward.sqrMagnitude < .08f)
                forward = Vector3.ProjectOnPlane(localUp, normal);
            var start = new Pose(body.position, body.rotation);
            var rotation = Quaternion.LookRotation(forward, normal);
            var clearance = normal * wheels.RideHeight(body.mass, Mathf.Abs(Physics.gravity.y));
            var inward = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(target.bounds.center - anchor, normal), .24f);

            // Keep the closest patch of the face where all four wheels fit.
            if (TryLanding(anchor + along, out landing) || TryLanding(anchor, out landing)) return true;
            for (int i = 1; i <= 3; i++)
                if (TryLanding(anchor + inward * (i / 3f), out landing)) return true;
            return false;

            bool TryLanding(Vector3 point, out CableLanding plan)
            {
                var end = new Pose(point + clearance, rotation);
                plan = new CableLanding(start, end);
                return wheels.HasSupportAt(end, target) && ClearPath(plan.Evaluate, hull, wheels.SupportMask, -.002f);
            }
        }

        internal static bool TryPlanShelfHandoff(Rigidbody body, BoxCollider hull, WheelPhysics wheels,
            Collider target, Vector3 top, WinchAnchor guide, out CableLanding landing)
        {
            landing = default;
            if (!hull) return false;
            Vector3 position = body.position;
            Bounds bounds = target.bounds;
            float height = position.y - top.y;
            bool onDeparture = guide && guide.AssistsFromAdjacentShelf && height >= -.32f && wheels.ContactCount >= 3 && (body.rotation * Vector3.up).y > .86f;
            float approach = onDeparture ? .36f : .20f;
            if (height < -.30f || height > .22f ||
                Vector3.ProjectOnPlane(position - bounds.ClosestPoint(position), Vector3.up).magnitude > approach)
                return false;

            var forward = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, Vector3.up);
            if (forward.sqrMagnitude < .04f) forward = Vector3.ProjectOnPlane(body.rotation * Vector3.up, Vector3.up);
            // When the cable pulls the nose almost vertical, its projected yaw can flip.
            // Roll over the lip facing into the receiving shelf, away from the anchor.
            // The authored book landing runs along the cover, with the wall at its back.
            if (!guide)
            {
                var alongCover = Vector3.ProjectOnPlane(-target.transform.forward, Vector3.up);
                if (alongCover.sqrMagnitude > .01f) forward = alongCover;
            }
            else
            {
                var inward = Vector3.ProjectOnPlane(top - position, Vector3.up);
                if (inward.sqrMagnitude > .01f) forward = inward;
                // Stop as soon as both axles fit, leaving the rest of the shelf to the driver.
                for (int axis = 0; axis <= 2; axis += 2)
                {
                    float room = Mathf.Max(0f, bounds.extents[axis] - .17f);
                    top[axis] += Mathf.Clamp(position[axis] - top[axis], -room, room);
                }
            }
            Quaternion level = Quaternion.LookRotation(forward, Vector3.up);
            var end = new Pose(top + Vector3.up * wheels.RideHeight(body.mass, Mathf.Abs(Physics.gravity.y)), level);
            if (!wheels.HasSupportAt(end, target)) return false;

            var start = new Pose(position, body.rotation);
            float best = float.PositiveInfinity;
            for (int face = 0; face < 4; face++)
            {
                int axis = face < 2 ? 0 : 2;
                float sign = face % 2 == 0 ? -1f : 1f;
                Vector3 outside = position;
                outside[axis] = bounds.center[axis] + sign * (bounds.extents[axis] + .19f);
                if (Mathf.Abs(outside[axis] - position[axis]) > .46f) continue;
                if (guide && sign * (position[axis] - outside[axis]) > 0f)
                    outside[axis] = position[axis];
                var clear = new Pose(outside, start.rotation);
                outside.y = top.y + (guide ? .29f : .22f);
                var above = new Pose(outside, level);
                float distance = Vector3.Distance(position, clear.position) + Vector3.Distance(above.position, end.position);
                if (distance >= best) continue;
                var plan = new CableLanding(start, end, guide, clear, above);
                if (!ClearPath(plan.Evaluate, hull, wheels.SupportMask, -.002f)) continue;
                best = distance;
                landing = plan;
            }

            return best < float.PositiveInfinity;
        }

        private static bool AllowsSuction(Collider collider) =>
            collider.GetComponentInParent<ISurfaceProvider>()?.Profile?.SuctionAllowed == true;

        internal static bool IsClear(Pose pose, BoxCollider hull, int mask, float margin) =>
            !Physics.CheckBox(pose.position + pose.rotation * hull.center, hull.size * .5f + Vector3.one * margin,
                pose.rotation, mask, QueryTriggerInteraction.Ignore);

        private static bool ClearPath(Func<float, Pose> evaluate, BoxCollider hull, int mask, float margin)
        {
            for (int i = 0; i <= 24; i++)
                if (!IsClear(evaluate(i / 24f), hull, mask, margin)) return false;
            return true;
        }
    }
}
