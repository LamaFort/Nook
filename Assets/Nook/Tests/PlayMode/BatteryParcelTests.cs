using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Nook.Tests
{
    public sealed class BatteryParcelTests
    {
        private GameObject fixture;
        private float previousTimeScale;

        [SetUp]
        public void SetUp()
        {
            previousTimeScale = Time.timeScale;
            Time.timeScale = 1f;
            fixture = new GameObject("Parcel test");
            fixture.transform.position = new Vector3(100f, 0f, 100f);
        }

        [TearDown]
        public void TearDown()
        {
            Object.Destroy(fixture);
            Time.timeScale = previousTimeScale;
        }

        [UnityTest]
        public IEnumerator DeskImpactKeepsCellPackedUntilParcelHitsFloor()
        {
            var floor = Block(fixture.transform, new Vector3(0f, -.05f, 0f), new Vector3(4f, .10f, 4f));
            var desk = Block(fixture.transform, Vector3.up * .75f, new Vector3(1f, .06f, 1f));
            var parcel = MakeParcel(floor, Quaternion.identity);
            for (int i = 0; i < 55; ++i) yield return new WaitForFixedUpdate();
            Assert.That(parcel.GetComponent<Rigidbody>().position.y, Is.InRange(.77f, .82f));
            Assert.That(parcel.Opened, Is.False);
            Assert.That(parcel.cell.gameObject.activeSelf, Is.False);

            desk.enabled = false;
            parcel.GetComponent<Rigidbody>().WakeUp();
            yield return CheckCellRollsOut(parcel);
        }

        [UnityTest]
        public IEnumerator InvertedParcelAlsoReleasesPhysicalCellOnFloor()
        {
            var floor = Block(fixture.transform, new Vector3(0f, -.05f, 0f), new Vector3(4f, .10f, 4f));
            var parcel = MakeParcel(floor, Quaternion.Euler(0f, 0f, 180f));
            yield return CheckCellRollsOut(parcel);
        }

        private static IEnumerator CheckCellRollsOut(BatteryParcel parcel)
        {
            for (int i = 0; i < 180 && !parcel.Released; ++i) yield return new WaitForFixedUpdate();
            Assert.That(parcel.Released, Is.True);
            Assert.That(parcel.cell.gameObject.activeSelf, Is.True);
            Assert.That(parcel.cell.isKinematic, Is.False);
            Assert.That(parcel.cell.transform.IsChildOf(parcel.transform), Is.False);
            Vector3 start = parcel.cell.position;
            for (int i = 0; i < 50; ++i) yield return new WaitForFixedUpdate();
            float travel = Vector3.ProjectOnPlane(parcel.cell.position - start, Vector3.up).magnitude;
            Assert.That(travel, Is.GreaterThan(.13f), "The released battery must clear the carton under physics.");
            Assert.That(parcel.cell.position.y, Is.InRange(.004f, .05f));
            Assert.That(parcel.Collected, Is.False);
        }

        private BatteryParcel MakeParcel(Collider floor, Quaternion orientation)
        {
            var carton = new GameObject("Carton");
            carton.SetActive(false);
            carton.transform.SetParent(fixture.transform, false);
            carton.transform.localPosition = Vector3.up * 1.65f;
            carton.transform.localRotation = orientation;
            var box = carton.AddComponent<Rigidbody>();
            box.mass = .08f;
            box.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Block(carton.transform, Vector3.up * .002f, new Vector3(.28f, .004f, .18f));
            foreach (float x in new[] { -.139f, .139f })
                Block(carton.transform, new Vector3(x, .085f, 0f), new Vector3(.003f, .17f, .18f));
            Block(carton.transform, new Vector3(0f, .085f, .089f), new Vector3(.28f, .17f, .003f));
            var parcel = carton.AddComponent<BatteryParcel>();
            parcel.floor = floor;
            parcel.openingFlap = new GameObject("Flap pivot").transform;
            parcel.openingFlap.SetParent(carton.transform, false);
            parcel.openingFlap.localPosition = new Vector3(0f, .004f, -.088f);
            Block(parcel.openingFlap, Vector3.up * .08f, new Vector3(.28f, .16f, .002f));
            parcel.lid = new GameObject("Lid pivot").transform;
            parcel.lid.SetParent(carton.transform, false);
            parcel.lid.localPosition = new Vector3(0f, .17f, .089f);
            Block(parcel.lid, Vector3.back * .089f, new Vector3(.28f, .003f, .18f));

            var battery = new GameObject("Cell");
            battery.transform.SetParent(carton.transform, false);
            battery.transform.localPosition = Vector3.up * .034f;
            battery.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            var shape = battery.AddComponent<CapsuleCollider>();
            shape.radius = .012f;
            shape.height = .065f;
            parcel.cell = battery.AddComponent<Rigidbody>();
            parcel.cell.mass = .012f;
            parcel.cell.isKinematic = true;
            carton.SetActive(true);
            Assert.That(box.constraints, Is.EqualTo(RigidbodyConstraints.FreezeAll));
            parcel.ReleaseFromShelf();
            return parcel;
        }

        private static BoxCollider Block(Transform parent, Vector3 center, Vector3 size)
        {
            var child = new GameObject("Panel");
            child.transform.SetParent(parent, false);
            child.transform.localPosition = center;
            var collider = child.AddComponent<BoxCollider>();
            collider.size = size;
            return collider;
        }
    }
}
