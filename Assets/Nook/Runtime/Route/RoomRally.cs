using UnityEngine;
using Phase = Nook.WorkshopRoute.Phase;

namespace Nook
{
    public sealed class RoomRally : MonoBehaviour
    {
        public Rigidbody album;
        public SurfaceSystem albumFace;
        public Transform drawerStart, drawerExit;
        public Transform traverseStart, undersideEntry, undersideExit, lowerRest, upperRest;
        public Transform belay, landing, door, ribbon, finish;
        public Transform drawerFlag, shelfFlag;
        public RoomToyControls toyControls;
        public Transform harpoonPickup;

        private WheelPhysics wheels;
        private SuctionController suction;
        private WinchController winch;
        private Quaternion levelBoard;
        private const float DeckTravel = 9f;
        private float tilt = -DeckTravel, angularSpeed, gateAngle;
        private bool holdDeckAtExit;
        private bool enteredAlbum, tippedAlbum, enteredUnderside;
        private bool onBelay, nearLanding;
        private float startingLength, lengthPaid;
        private Transform lastCheckpoint;

        public void Bind(CarController car)
        {
            wheels = car.GetComponent<WheelPhysics>();
            suction = car.GetComponent<SuctionController>();
            winch = car.GetComponent<WinchController>();
            if (album) levelBoard = album.transform.parent.rotation;
            ribbon.SetParent(door, true);
        }

        private static bool Inside(Transform volume, Vector3 position)
        {
            Vector3 p = volume.InverseTransformPoint(position);
            return Mathf.Abs(p.x) < .5f && Mathf.Abs(p.y) < .5f && Mathf.Abs(p.z) < .5f;
        }

        private void Remember(CarController car, Transform point)
        {
            if (lastCheckpoint == point) return;
            car.SetCheckpoint(new Pose(point.position, point.rotation));
            lastCheckpoint = point;
        }

        // The suspension uses raycasts, so the moving board receives the wheel loads explicitly.
        private void BalanceAlbum(Vector3 carPosition, out bool entryLoad, out bool exitLoad)
        {
            float moment = 0f;
            entryLoad = exitLoad = false;
            for (int i = 0; i < wheels.ContactCount; i++)
            {
                var hit = wheels.Contacts[i];
                if (hit.Load <= 0f || hit.Surface is not SurfaceSystem surface ||
                    (surface != albumFace && surface.transform.GetComponentInParent<Rigidbody>() != album)) continue;
                float arm = album.transform.InverseTransformPoint(hit.Point).z;
                moment += arm * hit.Load;
                entryLoad |= arm < -.20f;
                exitLoad |= arm > .10f;
            }
            // Keep the low end down until the rear axle clears the deck. Otherwise the
            // counterweight raises the last support under the car just as the nose drops.
            Vector3 localCar = album.transform.parent.InverseTransformPoint(carPosition);
            holdDeckAtExit = (holdDeckAtExit || tilt >= DeckTravel - .2f && exitLoad) &&
                Mathf.Abs(localCar.x) < .24f && localCar.y > -.04f && localCar.y < .28f &&
                localCar.z > .10f && localCar.z < .62f;
            if (holdDeckAtExit)
            {
                angularSpeed = 0f;
                return;
            }

            float dt = Time.fixedDeltaTime;
            angularSpeed += ((moment - .17f) / .19f * Mathf.Rad2Deg - 6f * angularSpeed) * dt;
            angularSpeed = Mathf.Clamp(angularSpeed, -35f, 35f);
            float previousTilt = tilt;
            tilt = Mathf.Clamp(tilt + angularSpeed * dt, -DeckTravel, DeckTravel);
            if (tilt <= -DeckTravel || tilt >= DeckTravel) angularSpeed = 0f;
            if (tilt != previousTilt)
                album.MoveRotation(levelBoard * Quaternion.AngleAxis(tilt, Vector3.right));
        }

        internal Phase Step(CarController car, Phase phase)
        {
            Vector3 pos = car.transform.position;
            bool entryLoad = false, exitLoad = false;
            if (album) BalanceAlbum(pos, out entryLoad, out exitLoad);
            float upright = car.transform.up.y;
            bool onFeet = upright > .82f && car.GroundedWheels >= 2;

            if (phase == Phase.FreeDrive && ribbon.gameObject.activeSelf) ribbon.gameObject.SetActive(false);
            float targetAngle = !toyControls && phase >= Phase.Finish ? 88f : 0f;
            if (gateAngle != targetAngle)
            {
                gateAngle = Mathf.MoveTowards(gateAngle, targetAngle, 135f * Time.fixedDeltaTime);
                door.localRotation = Quaternion.AngleAxis(-gateAngle, Vector3.right);
            }
            if (car.IsRespawning)
            {
                enteredAlbum = tippedAlbum = enteredUnderside = onBelay = nearLanding = false;
                return phase;
            }
            if (toyControls && toyControls.GateBroken && onFeet && !winch.Attached && Inside(finish, pos))
            {
                ribbon.gameObject.SetActive(false);
                toyControls.LightGarage();
                return Phase.FreeDrive;
            }

            switch (phase)
            {
                case Phase.Seesaw when album:
                    var local = album.transform.parent.InverseTransformPoint(pos);
                    if (Mathf.Abs(local.x) > .26f || Mathf.Abs(local.y) > .30f || local.z < -.62f || local.z > .85f)
                        enteredAlbum = tippedAlbum = false;
                    if (entryLoad && onFeet)
                    {
                        enteredAlbum = true;
                        Remember(car, drawerStart);
                    }
                    if (enteredAlbum && exitLoad && tilt > 4f) tippedAlbum = true;
                    if (tippedAlbum && onFeet && Inside(drawerExit, pos))
                    {
                        drawerFlag.localRotation = Quaternion.Euler(0, 0, -70f);
                        Remember(car, drawerExit);
                        if (!harpoonPickup) return Phase.Parcel;
                    }
                    break;
                case Phase.Traverse:
                    if (onFeet && Inside(traverseStart, pos)) Remember(car, traverseStart);
                    if (!suction.Adhered || upright > -.84f || car.GroundedWheels < 2)
                        enteredUnderside = false;
                    else if (Inside(undersideEntry, pos)) enteredUnderside = true;
                    else if (enteredUnderside && Inside(undersideExit, pos))
                    {
                        shelfFlag.localRotation = Quaternion.Euler(0, 0, -70f);
                        Remember(car, lowerRest);
                        return Phase.Descent;
                    }
                    break;
                case Phase.Descent:
                    if (onFeet && Inside(upperRest, pos)) Remember(car, upperRest);
                    bool hooked = winch.AttachedSurface && winch.AttachedSurface.transform.IsChildOf(belay);
                    if (hooked && !onBelay && suction.Adhered && upright < -.84f)
                    {
                        onBelay = true;
                        startingLength = winch.CableLength;
                        lengthPaid = 0f;
                    }
                    if (onBelay && hooked && !suction.IsOn && winch.State == WinchState.PayingOut)
                        lengthPaid = Mathf.Max(lengthPaid, winch.CableLength - startingLength);
                    var offset = pos - landing.position;
                    if (onBelay && hooked && !suction.IsOn && lengthPaid > .32f &&
                        Mathf.Abs(offset.x) < .35f && Mathf.Abs(offset.z) < .34f && Mathf.Abs(offset.y) < .24f)
                        nearLanding = true;
                    if (!hooked) onBelay = false;
                    if (Mathf.Abs(offset.x) > .40f || Mathf.Abs(offset.z) > .40f || offset.y < -.16f)
                        nearLanding = false;
                    if (nearLanding && onFeet && Inside(landing, pos))
                    {
                        Remember(car, landing);
                        return Phase.Finish;
                    }
                    break;
                case Phase.Finish:
                    if (!toyControls && gateAngle >= 85f && onFeet && !winch.Attached && Inside(finish, pos))
                    {
                        ribbon.gameObject.SetActive(false);
                        return Phase.FreeDrive;
                    }
                    break;
            }
            return phase;
        }
    }
}
