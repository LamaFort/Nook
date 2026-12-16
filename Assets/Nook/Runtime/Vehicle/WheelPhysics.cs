// Ответственность: измерение raycast-контактов и расчёт сил подвески без записи Rigidbody.
// SPEC: §4
using System;
using UnityEngine;

namespace Nook
{
    /// <summary>Результат расчёта одной raycast-подвески.</summary>
    public readonly struct WheelContact
    {
        /// <summary>Точка приложения сил на опоре.</summary>
        public readonly Vector3 Point;
        /// <summary>Нормаль опоры.</summary>
        public readonly Vector3 Normal;
        /// <summary>Рассчитанная сила пружины и демпфера.</summary>
        public readonly Vector3 SuspensionForce;
        /// <summary>Поставщик профиля поверхности, если он задан.</summary>
        public readonly ISurfaceProvider Surface;
        public readonly Vector3 Velocity;
        public readonly float Load;
        public readonly int Wheel;
        /// <summary>Создаёт описание контакта.</summary>
        public WheelContact(Vector3 point, Vector3 normal, Vector3 force, ISurfaceProvider surface,
            Vector3 velocity, float load, int wheel)
        {
            Point = point;
            Normal = normal;
            SuspensionForce = force;
            Surface = surface;
            Velocity = velocity;
            Load = load;
            Wheel = wheel;
        }
    }

    /// <summary>Контракт расчёта подвески, не изменяющий состояние физического тела.</summary>
    public interface IWheelPhysics
    {
        /// <summary>Буфер действительных контактов; читать первые ContactCount элементов.</summary>
        WheelContact[] Contacts { get; }
        /// <summary>Количество колёс с контактом.</summary>
        int ContactCount { get; }
        /// <summary>Обновляет контакты и вычисляет силы относительно локального up.</summary>
        void Sample(Rigidbody body, Vector3 up);
        /// <summary>Обновляет параметры визуального вращения колёс.</summary>
        void SetVisualMotion(float speed, float steeringAngle);
    }

    /// <summary>Пружинно-демпферная raycast-подвеска с отдельными визуальными колёсами.</summary>
    public sealed class WheelPhysics : MonoBehaviour, IWheelPhysics
    {
        [SerializeField] private Vector3[] mounts = {
            new Vector3(-0.065f, 0f, 0.105f), new Vector3(0.065f, 0f, 0.105f),
            new Vector3(-0.065f, 0f, -0.105f), new Vector3(0.065f, 0f, -0.105f)
        };
        [SerializeField] private Transform[] visualWheels = Array.Empty<Transform>();
        [SerializeField] private Quaternion[] visualBindRotations = Array.Empty<Quaternion>();
        [SerializeField] private float[] visualRadii = Array.Empty<float>();
        [SerializeField, Min(0.001f)] private float radius = 0.03f;
        [SerializeField, Min(0.001f)] private float restLength = 0.09f;
        [SerializeField, Min(0f)] private float travel = 0.035f;
        [SerializeField, Min(1f)] private float spring = 450f;
        [SerializeField, Min(0f)] private float damper = 18f;
        [SerializeField, Min(1f)] private float maxForce = 20f;
        [SerializeField] private LayerMask supportMask = 1;
        private Vector3[] visualPositions;
        private Vector3[] importedBindPositions;
        [SerializeField, Min(0f)] private float importedVisualDroop = .008f;
        private float wheelRotation;
        private float[] importedWheelRotations;
        private float visualSteering;
        private SuctionController suction;
        private Transform visualBody;
        private Vector3 visualBodyRest;
        private float suctionCompression;
        private const float SuctionCompressionDistance = .0015f;
        private const float SuctionCompressionSpeed = .012f;

        /// <inheritdoc/>
        public WheelContact[] Contacts { get; private set; }
        /// <inheritdoc/>
        public int ContactCount { get; private set; }

        private void Awake()
        {
            suction = GetComponent<SuctionController>();
            visualBody = transform.Find("Vuena Convertible") ?? transform.Find("Nook Rally Car")
                ?? transform.Find("Vuena Blue Car") ?? transform.Find("Car Body");
            if (visualBody) visualBodyRest = visualBody.localPosition;
            Contacts = new WheelContact[mounts.Length];
            visualPositions = new Vector3[mounts.Length];
            importedWheelRotations = new float[mounts.Length];
            importedBindPositions = new Vector3[visualBindRotations.Length];
            for (int i = 0; i < mounts.Length; i++)
            {
                visualPositions[i] = mounts[i] + Vector3.down * restLength;
                if (i < importedBindPositions.Length && visualWheels[i])
                    importedBindPositions[i] = transform.InverseTransformPoint(visualWheels[i].position);
            }
        }

        /// <summary>Назначает только визуальные меши; коллайдеры колёс не требуются.</summary>
        public void ConfigureVisuals(Transform[] wheels)
        {
            visualWheels = wheels;
            visualBindRotations = Array.Empty<Quaternion>();
            visualRadii = Array.Empty<float>();
        }

        /// <summary>Подключает импортированные колёса, сохраняя их оси, размер и положение лучей под осями модели.</summary>
        public void ConfigureImportedVisuals(Transform[] wheels, Vector3[] supportMounts, float[] wheelRadii)
        {
            if (wheels.Length != mounts.Length || supportMounts.Length != mounts.Length || wheelRadii.Length != mounts.Length)
                throw new ArgumentException("Для машины нужны четыре колеса, точки подвески и радиуса.");
            visualWheels = wheels;
            mounts = (Vector3[])supportMounts.Clone();
            visualRadii = (float[])wheelRadii.Clone();
            visualBindRotations = new Quaternion[wheels.Length];
            for (var i = 0; i < wheels.Length; i++)
            {
                if (wheels[i] == null || wheelRadii[i] <= 0f) throw new ArgumentException("Колесо или радиус не заданы.");
                visualBindRotations[i] = Quaternion.Inverse(transform.rotation) * wheels[i].rotation;
            }
        }

        /// <inheritdoc/>
        public void Sample(Rigidbody body, Vector3 up)
        {
            ContactCount = 0;
            float dt = Time.fixedDeltaTime;
            var inverseInertiaRotation = Quaternion.Inverse(body.rotation * body.inertiaTensorRotation);
            var inertia = body.inertiaTensor;
            // PhysX отдаёт нулевой момент инерции для заблокированных осей.
            var inverseInertia = new Vector3(inertia.x > 0f ? 1f / inertia.x : 0f,
                inertia.y > 0f ? 1f / inertia.y : 0f, inertia.z > 0f ? 1f / inertia.z : 0f);
            var center = body.worldCenterOfMass;
            for (var i = 0; i < mounts.Length; i++)
            {
                var mount = body.position + body.rotation * mounts[i];
                visualPositions[i] = mounts[i] + Vector3.down * (restLength + travel);
                float wheelRadius = i < visualRadii.Length ? visualRadii[i] : radius;
                float castRadius = wheelRadius * .55f;
                float reach = restLength + travel + wheelRadius - castRadius;
                // Луч даёт нормаль плоскости. Сфера учитывает ширину покрышки у кромки.
                float distance = restLength + travel;
                bool found = Physics.Raycast(mount, -up, out var hit, reach + castRadius, supportMask, QueryTriggerInteraction.Ignore)
                    && Vector3.Dot(hit.normal, up) >= .52f;
                if (found) distance = hit.distance - wheelRadius;
                else if (Physics.SphereCast(mount, castRadius, -up, out hit, reach, supportMask, QueryTriggerInteraction.Ignore)
                    && Vector3.Dot(hit.normal, up) >= .56f)
                {
                    found = true;
                    distance = hit.distance - (wheelRadius - castRadius);
                }
                if (!found) continue;
                float extension = Mathf.Clamp(distance, restLength - travel, restLength + travel);
                visualPositions[i] = mounts[i] - Vector3.up * extension;
                var velocity = body.GetPointVelocity(hit.point) -
                    (hit.rigidbody ? hit.rigidbody.GetPointVelocity(hit.point) : Vector3.zero);
                float alignment = Vector3.Dot(hit.normal, up);
                float compressionSpeed = -Vector3.Dot(velocity, hit.normal) / alignment;
                float compression = restLength - distance;
                float bump = Mathf.Max(0f, compression - travel * .8f) * spring * 2f;
                var lever = inverseInertiaRotation * Vector3.Cross(hit.point - center, hit.normal);
                float inverseMass = 1f / body.mass + Vector3.Dot(lever, Vector3.Scale(lever, inverseInertia));
                // В расчёт демпфера входит изменение скорости за текущий шаг и нагрузка соседних колёс.
                // Так демпфер не перекидывает лёгкий кузов в обратную сторону после каждого сжатия.
                float damping = damper / (1f + dt * damper * inverseMass * 2f / alignment);
                float force = Mathf.Clamp(compression * spring + compressionSpeed * damping + bump, 0f, maxForce);
                var surface = hit.collider.GetComponentInParent<ISurfaceProvider>();
                Contacts[ContactCount++] = new WheelContact(hit.point, hit.normal, hit.normal * force, surface, velocity, force, i);
            }
        }

        internal LayerMask SupportMask => supportMask;
        internal float RearOverhang => mounts.Length >= 4 ? Mathf.Abs(mounts[2].z) + radius : radius;
        internal float RideHeight(float mass, float acceleration) =>
            restLength + radius - Mathf.Min(travel, mass * acceleration / (mounts.Length * spring));

        internal Pose RestOnLevelSupport(Pose pose, float mass)
        {
            if (Vector3.Dot(pose.rotation * Vector3.up, Vector3.up) < .999f) return pose;
            float sum = 0f;
            float lowest = float.PositiveInfinity;
            float highest = float.NegativeInfinity;
            for (int i = 0; i < mounts.Length; i++)
            {
                var mount = pose.position + pose.rotation * mounts[i];
                float wheelRadius = i < visualRadii.Length ? visualRadii[i] : radius;
                if (!Physics.Raycast(mount, Vector3.down, out var hit,
                        restLength + travel + wheelRadius, supportMask, QueryTriggerInteraction.Ignore)
                    || hit.rigidbody || hit.normal.y < .999f)
                    return pose;
                lowest = Mathf.Min(lowest, hit.point.y);
                highest = Mathf.Max(highest, hit.point.y);
                sum += hit.point.y + wheelRadius - (mount.y - pose.position.y);
            }
            if (highest - lowest > .002f) return pose;
            float compression = mass * Physics.gravity.magnitude / (mounts.Length * spring);
            pose.position.y = sum / mounts.Length + restLength - Mathf.Min(travel, compression);
            return pose;
        }

        internal bool HasSupportAt(Pose pose, Collider target)
        {
            var down = pose.rotation * Vector3.down;
            foreach (var mount in mounts)
            {
                var point = pose.position + pose.rotation * mount;
                if (!Physics.Raycast(point, down, out var hit, restLength + travel + radius, supportMask, QueryTriggerInteraction.Ignore)
                    || hit.collider != target || Vector3.Dot(hit.normal, -down) < .98f
                    || hit.distance < restLength + radius - travel)
                    return false;
            }
            return true;
        }

        /// <summary>Передаёт скорость и угол только для анимации колёс в LateUpdate.</summary>
        public void SetVisualMotion(float speed, float steeringAngle)
        {
            wheelRotation = Mathf.Repeat(wheelRotation + speed / radius * Mathf.Rad2Deg * Time.fixedDeltaTime, 360f);
            for (var i = 0; i < visualRadii.Length; i++)
                importedWheelRotations[i] = Mathf.Repeat(importedWheelRotations[i] + speed / visualRadii[i] * Mathf.Rad2Deg * Time.fixedDeltaTime, 360f);
            visualSteering = steeringAngle;
        }

        internal Vector3 BodyVisualOffset => transform.TransformVector(Vector3.down * suctionCompression);

        private void Update()
        {
            if (!visualBody) return;
            float target = suction && suction.IsOn && ContactCount > 0 ? SuctionCompressionDistance : 0f;
            suctionCompression = Mathf.MoveTowards(suctionCompression, target, SuctionCompressionSpeed * Time.deltaTime);
        }

        private void LateUpdate()
        {
            if (visualPositions == null) return;
            if (visualBody) visualBody.localPosition = visualBodyRest + Vector3.down * suctionCompression;
            // Position the wheels in vehicle space after moving the mesh, keeping the tyres on the support.
            for (var i = 0; i < Mathf.Min(visualWheels.Length, visualPositions.Length); i++)
            {
                if (visualWheels[i] == null) continue;
                var rotation = i < visualBindRotations.Length
                    ? Quaternion.AngleAxis(i < 2 ? visualSteering : 0f, Vector3.up)
                      * Quaternion.AngleAxis(importedWheelRotations[i], Vector3.right) * visualBindRotations[i]
                    : Quaternion.Euler(wheelRotation, i < 2 ? visualSteering : 0f, 90f);
                var position = visualPositions[i];
                if (i < importedBindPositions.Length)
                {
                    // Верхняя граница задана исходным положением в арке модели.
                    var bind = importedBindPositions[i];
                    bind.y = Mathf.Clamp(position.y, bind.y - importedVisualDroop, bind.y);
                    position = bind;
                }
                visualWheels[i].SetPositionAndRotation(transform.TransformPoint(position), transform.rotation * rotation);
            }
        }
    }
}
