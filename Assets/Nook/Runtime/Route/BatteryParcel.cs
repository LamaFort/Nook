using UnityEngine;

namespace Nook
{
    [RequireComponent(typeof(Rigidbody), typeof(WinchSurface))]
    public sealed class BatteryParcel : MonoBehaviour
    {
        public Transform openingFlap;
        public Transform lid;
        public Rigidbody cell;
        public Collider floor;

        public bool Opened { get; private set; }
        public bool Released { get; private set; }
        public bool Collected { get; private set; }

        private const float OpeningSeconds = .24f;
        private const float RollSpeed = .52f;
        private const float PickupReach = .075f;
        private Rigidbody box;
        private RigidbodyConstraints freeConstraints;
        private Pose shelfPose;
        private Vector3 packedPosition;
        private Quaternion packedRotation;
        private Quaternion closedFront, closedLid;
        private float animationTime;
        private float releasedAt;
        private Vector3 lastGroundPosition;
        private float FloorHeight => floor ? floor.bounds.max.y : 0f;

        private void Awake()
        {
            box = GetComponent<Rigidbody>();
            freeConstraints = box.constraints;
            box.constraints = RigidbodyConstraints.FreezeAll;
            shelfPose = new Pose(box.position, box.rotation);
            closedFront = openingFlap.localRotation;
            closedLid = lid.localRotation;
            packedPosition = transform.InverseTransformPoint(cell.transform.position);
            packedRotation = Quaternion.Inverse(transform.rotation) * cell.transform.rotation;
            cell.gameObject.SetActive(false);
        }

        internal void ReleaseFromShelf() => box.constraints = freeConstraints;

        private void OnCollisionEnter(Collision collision)
        {
            if (Opened || Collected || box.position.y > shelfPose.position.y - .25f) return;
            // The parcel may bounce off the desk. Only contact with the room floor or
            // its parquet/rug covering releases the retaining insert.
            for (int i = 0; i < collision.contactCount; ++i)
            {
                var contact = collision.GetContact(i);
                if (contact.point.y > FloorHeight + .045f || contact.normal.y < .55f) continue;
                Opened = true;
                cell.isKinematic = true;
                cell.detectCollisions = false;
                cell.gameObject.SetActive(true);
                return;
            }
        }

        private void FixedUpdate()
        {
            if (Collected) return;
            if (!Opened)
            {
                if (box.position.y < FloorHeight - 1f)
                {
                    box.position = shelfPose.position;
                    box.rotation = shelfPose.rotation;
                    box.linearVelocity = box.angularVelocity = Vector3.zero;
                    box.constraints = RigidbodyConstraints.FreezeAll;
                }
                return;
            }

            if (!Released)
            {
                cell.position = transform.TransformPoint(packedPosition);
                cell.rotation = transform.rotation * packedRotation;
                animationTime += Time.fixedDeltaTime;
                float t = Mathf.SmoothStep(0f, 1f, animationTime / OpeningSeconds);
                openingFlap.localRotation = closedFront * Quaternion.AngleAxis(-88f * t, Vector3.right);
                lid.localRotation = closedLid * Quaternion.AngleAxis(96f * t, Vector3.right);
                if (animationTime >= OpeningSeconds) ReleaseCell();
            }
            else if (cell.position.y < FloorHeight - 1f)
            {
                cell.position = lastGroundPosition;
                cell.linearVelocity = cell.angularVelocity = Vector3.zero;
            }
        }

        private void ReleaseCell()
        {
            // After an overturned landing the lid can be the unobstructed side exit.
            Vector3 outlet = Mathf.Abs(transform.forward.y) <= Mathf.Abs(transform.up.y)
                ? -transform.forward : transform.up;
            Vector3 direction = Vector3.ProjectOnPlane(outlet, Vector3.up).normalized;
            Vector3 inside = transform.TransformPoint(packedPosition);
            cell.transform.SetParent(transform.parent, true);
            // The cylinder axis is local Y. Lay it across the rolling direction.
            cell.transform.SetPositionAndRotation(inside,
                Quaternion.LookRotation(direction, Vector3.up) * Quaternion.Euler(0f, 0f, 90f));
            cell.detectCollisions = true;
            cell.isKinematic = false;
            cell.useGravity = true;
            cell.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var shape = cell.GetComponent<Collider>();
            float radius = shape ? Mathf.Max(.006f, shape.bounds.extents.y) : .015f;
            cell.maxAngularVelocity = Mathf.Max(cell.maxAngularVelocity, RollSpeed / radius);
            cell.linearVelocity = direction * RollSpeed;
            cell.angularVelocity = Vector3.Cross(Vector3.up, direction) * (RollSpeed / radius);
            lastGroundPosition = inside + direction * .22f;
            lastGroundPosition.y = FloorHeight + .09f;
            Released = true;
            releasedAt = Time.fixedTime;
        }

        public bool TryCollect(CarController driver)
        {
            if (!driver || !Released || Collected || Time.fixedTime - releasedAt < .30f) return false;
            var chassis = driver.GetComponent<Collider>();
            var cellCenter = cell.worldCenterOfMass;
            if (!chassis || (chassis.ClosestPoint(cellCenter) - cellCenter).sqrMagnitude > PickupReach * PickupReach)
                return false;
            CollectCell();
            return true;
        }

        internal void CollectCell()
        {
            Collected = true;
            if (cell) cell.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (Released && cell) Destroy(cell.gameObject);
        }
    }
}
