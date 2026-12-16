using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Nook
{
    public sealed class RoomToyControls : MonoBehaviour
    {
        public WinchAnchor trainLever;
        public Rigidbody train;
        public Rigidbody trainEngine, trainCarriage;
        public Vector3 trainDisplacement;

        public Rigidbody plane;
        public Transform launchButton;
        public Rigidbody cloud;
        public Transform cloudContact;
        public Transform gate;
        public Transform gateContact;
        public Rigidbody[] gatePieces;
        [SerializeField] private Light garageLight;

        public bool GateBroken { get; private set; }
        internal bool TrainMoving => trainMoving;
        internal void LightGarage()
        {
            if (garageLight) garageLight.enabled = true;
        }

        private CarController car;
        private SuctionController suction;
        private float bumperHalfWidth;
        private bool touchingTrainRoof;
        private Rigidbody chassis;
        private bool trainMoving, planeLaunched;
        private Material buttonEmission;
        private Color idleEmission;
        private Volume buttonBloom;
        private Bloom bloom;
        private float signalTime;
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        private static readonly WaitForFixedUpdate PhysicsStep = new();

        private void Start()
        {
            car = FindFirstObjectByType<CarController>();
            if (!car) return;
            suction = car.GetComponent<SuctionController>();
            car.HullContact += CheckTrainRoof;
            chassis = car.GetComponent<Rigidbody>();
            bumperHalfWidth = car.GetComponent<BoxCollider>().size.x * .5f;
        }

        internal void ShowLaunchSignal(bool playing)
        {
            if (playing && !planeLaunched && !buttonEmission)
                PrepareLaunchSignal();
            if (!buttonEmission) return;

            const float interval = 3.2f;
            const float duration = .85f;
            float pulse = 0f;
            if (playing && !planeLaunched)
            {
                signalTime = Mathf.Repeat(signalTime + Time.deltaTime, interval);
                float elapsed = signalTime - (interval - duration);
                if (elapsed > 0f)
                {
                    float wave = Mathf.Sin(elapsed * Mathf.PI / duration);
                    pulse = wave * wave;
                }
            }

            buttonEmission.SetColor(EmissionColor, idleEmission + new Color(5.2f, 3.15f, .85f, 0f) * pulse);
            bloom.intensity.value = .35f * pulse;
            buttonBloom.enabled = pulse > .001f;
        }

        private void PrepareLaunchSignal()
        {
            var cap = launchButton ? launchButton.Find("Yellow launch button") : null;
            if (!cap || !cap.TryGetComponent<Renderer>(out var renderer) ||
                !renderer.sharedMaterial || !renderer.sharedMaterial.HasProperty(EmissionColor)) return;

            buttonEmission = renderer.material;
            idleEmission = buttonEmission.IsKeywordEnabled("_EMISSION")
                ? buttonEmission.GetColor(EmissionColor) : Color.black;
            buttonEmission.EnableKeyword("_EMISSION");

            buttonBloom = launchButton.gameObject.AddComponent<Volume>();
            buttonBloom.isGlobal = true;
            buttonBloom.enabled = false;
            bloom = buttonBloom.profile.Add<Bloom>();
            bloom.threshold.Override(2.4f);
            bloom.scatter.Override(.55f);
            bloom.intensity.Override(0f);
        }

        private void OnDestroy()
        {
            if (car) car.HullContact -= CheckTrainRoof;
            if (buttonBloom && buttonBloom.HasInstantiatedProfile())
            {
                Destroy(bloom);
                Destroy(buttonBloom.profile);
            }
            if (buttonEmission) Destroy(buttonEmission);
        }

        private void FixedUpdate()
        {
            if (!trainMoving)
            {
                SlideOffParkedTrain();
                float pull = trainLever.TravelProgress;
                if (pull >= .65f)
                {
                    trainMoving = true;
                    StartCoroutine(ReverseTrain());
                }
            }

            if (!planeLaunched && car && !car.IsRespawning && suction && suction.PowerAvailable)
            {
                // Measure from the nearest point across the bumper, in world metres.
                // Keep this distance independent of the scale inherited from the shelf.
                float lateral = car.transform.InverseTransformPoint(launchButton.position).x;
                float x = Mathf.Clamp(lateral, -bumperHalfWidth, bumperHalfWidth);
                Vector3 bumper = car.transform.TransformPoint(new Vector3(x, -.04f, .103f));
                Vector3 offset = launchButton.position - bumper;
                float height = Vector3.Dot(offset, launchButton.up);
                Vector3 planar = offset - launchButton.up * height;
                if (planar.sqrMagnitude <= .065f * .065f && Mathf.Abs(height) <= .085f)
                {
                    planeLaunched = true;
                    launchButton.localPosition += Vector3.down * .009f;
                    StartCoroutine(Fly());
                }
            }
        }

        private void CheckTrainRoof(Collision collision)
        {
            if (trainMoving || (collision.rigidbody != trainEngine && collision.rigidbody != trainCarriage)) return;
            // Rolling stock is excluded from wheel raycasts. Only the chassis can rest on it.
            for (int i = 0; i < collision.contactCount; i++)
                if (collision.GetContact(i).normal.y > .5f) touchingTrainRoof = true;
        }

        private void SlideOffParkedTrain()
        {
            if (!touchingTrainRoof) return;
            touchingTrainRoof = false;
            if (!chassis || chassis.isKinematic || car.IsRespawning || (suction && suction.Adhered)) return;

            // Approximate the rounded roof on the box colliders. Slide toward the room.
            var outward = Vector3.Cross(Vector3.up, trainDisplacement).normalized;
            float speed = Vector3.Dot(chassis.linearVelocity, outward);
            float slide = Mathf.Clamp((.75f - speed) / Time.fixedDeltaTime, 0f, Physics.gravity.magnitude * .6f);
            chassis.AddForce(outward * slide, ForceMode.Acceleration);
        }

        private IEnumerator ReverseTrain()
        {
            Vector3 start = train.position;
            const float duration = 1.25f;
            for (float time = 0f; time < duration; time += Time.fixedDeltaTime)
            {
                float t = Mathf.Clamp01(time / duration);
                train.MovePosition(start + trainDisplacement * (t * t));
                yield return PhysicsStep;
            }
            train.position = start + trainDisplacement;
            Vector3 velocity = trainDisplacement * (2f / duration);
            ReleaseRollingStock(trainEngine, velocity);
            ReleaseRollingStock(trainCarriage, velocity);
        }

        private void ReleaseRollingStock(Rigidbody stock, Vector3 velocity)
        {
            stock.transform.SetParent(train.transform.parent, true);
            stock.isKinematic = false;
            stock.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            stock.linearVelocity = velocity;
        }

        private IEnumerator Fly()
        {
            Vector3 start = plane.position;
            Quaternion modelRotation = plane.rotation;
            Vector3 gateNormal = gateContact.forward;
            Vector3 hitGate = gateContact.position;
            Vector3 cloudImpact = cloudContact.position;
            Vector3 horizontal = Vector3.ProjectOnPlane(cloudImpact - start, Vector3.up).normalized;
            Vector3 hitCloud = cloudImpact - horizontal * .19f;
            Vector3 launchForward = Vector3.ProjectOnPlane(-plane.transform.right, Vector3.up).normalized;
            if (launchForward.sqrMagnitude < .1f) launchForward = horizontal;
            Quaternion modelOffset = Quaternion.Inverse(Quaternion.LookRotation(launchForward)) * modelRotation;
            Vector3 takeoff = start + launchForward * .38f + Vector3.up * .32f;
            Vector3 departure = Vector3.ProjectOnPlane(hitGate - hitCloud, Vector3.up).normalized;
            Vector3 approach = Vector3.Slerp(horizontal, departure, .28f).normalized;
            var planeShape = plane.GetComponent<Collider>();
            var cloudShape = cloud.GetComponent<Collider>();
            Physics.IgnoreCollision(planeShape, cloudShape);
            yield return FlySegment(start, start + launchForward * .25f, takeoff,
                hitCloud, approach, modelOffset, 2.45f);
            cloud.AddForceAtPosition((approach + Vector3.up * .05f) * .105f, cloudImpact, ForceMode.Impulse);

            Vector3 beforeGate = hitGate + gateNormal * .48f;
            float approachDuration = Mathf.Max(.65f, Vector3.Distance(hitCloud, beforeGate) / 2.65f);
            yield return FlySegment(hitCloud, hitCloud + approach * .48f, beforeGate, hitGate,
                -gateNormal, modelOffset, approachDuration);
            Physics.IgnoreCollision(planeShape, cloudShape, false);

            gate.gameObject.SetActive(false);
            GateBroken = true;
            foreach (var piece in gatePieces)
                StartCoroutine(EjectGatePiece(piece, hitGate, gateNormal));

            // Release on the approach side, clear of the narrowed landing shelf.
            plane.position = hitGate + gateNormal * .22f;
            plane.isKinematic = false;
            plane.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            plane.linearVelocity = gateNormal * 1.15f + Vector3.down * .45f;
            plane.angularVelocity = gateContact.right * 2f;
        }

        private IEnumerator EjectGatePiece(Rigidbody piece, Vector3 impact, Vector3 normal)
        {
            Vector3 start = piece.transform.position;
            Quaternion rotation = piece.transform.rotation;
            Vector3 outward = Vector3.ProjectOnPlane(normal, Vector3.up).normalized;
            float side = Mathf.Sign(Vector3.Dot(start - impact, gateContact.right));
            Vector3 velocity = outward * 2.8f + gateContact.right * side * .45f + Vector3.up * 1.15f;
            const float edgeClearanceTime = .22f;

            piece.gameObject.SetActive(true);
            piece.isKinematic = true;
            piece.detectCollisions = false;
            for (float time = 0f; time < edgeClearanceTime; time += Time.fixedDeltaTime)
            {
                piece.MovePosition(start + velocity * time + Physics.gravity * (.5f * time * time));
                piece.MoveRotation(Quaternion.AngleAxis(side * 150f * time, gateContact.right) * rotation);
                yield return PhysicsStep;
            }

            piece.position = start + velocity * edgeClearanceTime + Physics.gravity * (.5f * edgeClearanceTime * edgeClearanceTime);
            piece.isKinematic = false;
            piece.detectCollisions = true;
            piece.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            piece.linearVelocity = velocity + Physics.gravity * edgeClearanceTime;
            piece.angularVelocity = gateContact.right * (side * 150f * Mathf.Deg2Rad);
        }

        private IEnumerator FlySegment(Vector3 start, Vector3 controlA, Vector3 controlB, Vector3 end,
            Vector3 endDirection, Quaternion modelOffset, float duration)
        {
            for (float time = 0f; time < duration; time += Time.fixedDeltaTime)
            {
                float t = Mathf.Clamp01(time / duration);
                float u = 1f - t;
                Vector3 point = u * u * u * start + 3f * u * u * t * controlA +
                    3f * u * t * t * controlB + t * t * t * end;
                Vector3 tangent = u * u * (controlA - start) + 2f * u * t * (controlB - controlA) +
                    t * t * (end - controlB);
                Quaternion orientation = Quaternion.LookRotation(tangent) * Quaternion.Euler(0f, 0f, 16f * Mathf.Sin(Mathf.PI * t));
                plane.MovePosition(point);
                plane.MoveRotation(orientation * modelOffset);
                yield return PhysicsStep;
            }
            plane.MovePosition(end);
            plane.MoveRotation(Quaternion.LookRotation(endDirection) * modelOffset);
            yield return PhysicsStep;
        }
    }
}
