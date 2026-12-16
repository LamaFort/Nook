// SPEC: §3, §13, M7. Привязывает отслеживание головы к посадке в игрушечной кабине.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace Nook
{
    [DefaultExecutionOrder(-20)]
    public sealed class SeatedView : MonoBehaviour
    {
        [SerializeField] private Transform rig;
        [SerializeField] private Transform head;
        [SerializeField] private MeshRenderer fadePanel;
        [SerializeField] private CarController car;
        private readonly List<XRDisplaySubsystem> displays = new();
        private Vector3 seat;
        private Vector3 appliedBodyOffset;
        private Quaternion basis;
        private bool wasTracked;
        private bool resetRequested;
        private bool awaitingInitialPose;
        private MaterialPropertyBlock fade;
        internal float StartGameOpacity { get; set; }
        internal event System.Action TrackingSpaceInitialized;
        private static readonly int Opacity = Shader.PropertyToID("_Opacity");

        public void Configure(Transform origin, Transform camera, MeshRenderer overlay, CarController vehicle)
        {
            rig = origin;
            head = camera;
            fadePanel = overlay;
            car = vehicle;
        }

        private void Awake()
        {
            basis = rig.localRotation;
            var driverEye = car.transform.Find(CarController.DriverEyePath);
            // The XR Origin's initial camera pose includes the tracking-space offset.
            seat = driverEye
                ? rig.parent.InverseTransformPoint(driverEye.position)
                : rig.parent.InverseTransformPoint(head.position + car.transform.forward * .025f);
            fade = new MaterialPropertyBlock();
        }

        private void OnEnable() => Application.onBeforeRender += BeforeRender;
        private void OnDisable() => Application.onBeforeRender -= BeforeRender;

        internal void Recenter() => resetRequested = true;

        [BeforeRenderOrder(100)]
        private void BeforeRender()
        {
            SubsystemManager.GetSubsystems(displays);
            bool stereo = displays.Exists(display => display.running);
            var bodyOffset = stereo ? rig.parent.InverseTransformVector(car.BodyVisualOffset) : Vector3.zero;
            rig.localPosition += bodyOffset - appliedBodyOffset;
            appliedBodyOffset = bodyOffset;
            if (stereo && !wasTracked) awaitingInitialPose = resetRequested = true;
            wasTracked = stereo;
            if (stereo && resetRequested)
            {
                var headset = InputDevices.GetDeviceAtXRNode(XRNode.Head);
                if (headset.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool tracked) && tracked)
                {
                    rig.localRotation = basis;
                    var direction = rig.InverseTransformDirection(head.forward);
                    float yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
                    rig.localRotation = basis * Quaternion.Euler(0f, -yaw, 0f);
                    rig.localPosition += seat + Vector3.up * PlayerOptions.Current.seatHeight + bodyOffset
                        - rig.parent.InverseTransformPoint(head.position);
                    resetRequested = false;
                    if (awaitingInitialPose)
                    {
                        awaitingInitialPose = false;
                        TrackingSpaceInitialized?.Invoke();
                    }
                }
            }

            float opacity = stereo ? Mathf.Max(car.RespawnOpacity, StartGameOpacity) : 0f;
            float vignette = stereo && car.IsFalling ? PlayerOptions.Current.comfort : 0;
            fadePanel.enabled = opacity > 0f || vignette > 0f;
            if (!fadePanel.enabled) return;
            fade.SetFloat(Opacity, opacity);
            fade.SetFloat("_Vignette", vignette);
            fadePanel.SetPropertyBlock(fade);
        }
    }
}
