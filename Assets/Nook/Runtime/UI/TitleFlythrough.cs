using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Nook
{
    internal sealed class TitleFlythrough
    {
        private readonly struct Shot
        {
            internal readonly Vector3 Start, End, Focus;
            internal readonly float FieldOfView;

            internal Shot(Vector3 start, Vector3 end, Vector3 focus, float fieldOfView)
            {
                Start = start;
                End = end;
                Focus = focus;
                FieldOfView = fieldOfView;
            }
        }

        private static readonly Shot[] Shots =
        {
            // The garage at the end of the route.
            new(new(-1.34f, 1.94f, -.62f), new(-1.75f, 2.06f, -.34f), new(-2.87f, 2.13f, .61f), 44f),
            // Writing desk and the window above it.
            new(new(1.008f, 1.152f, 1.944f), new(1.494f, 1.053f, 1.782f), new(2.637f, 0.972f, 1.611f), 48f),
            // Wooden railway on the wall shelf.
            new(new(1.332f, 1.503f, 0.18f), new(1.764f, 1.359f, -0.234f), new(2.772f, 1.26f, -0.297f), 44f),
            // Bookcases and toys on the back wall.
            new(new(-1.107f, 1.323f, 1.629f), new(-0.504f, 1.413f, 1.881f), new(0.108f, 0.99f, 3.1635f), 50f),
            // A low shot across the toys on the rug.
            new(new(-1.638f, 0.657f, -1.341f), new(-0.999f, 0.621f, -1.098f), new(-0.198f, 0.261f, 0.018f), 51f)
        };

        private const float ShotDuration = 11f;
        private const float ShotFadeDuration = .8f;
        private readonly Camera cockpit;
        private Camera camera;
        private float elapsed;

        internal TitleFlythrough(Camera cockpit) => this.cockpit = cockpit;
        internal float Darkness { get; private set; }

        internal void Update(bool visible, float dt)
        {
            if (!visible)
            {
                if (camera) camera.enabled = false;
                if (cockpit) cockpit.enabled = true;
                return;
            }

            elapsed = Mathf.Repeat(elapsed + dt, Shots.Length * ShotDuration);
            var shot = Shots[(int)(elapsed / ShotDuration)];
            float localTime = Mathf.Repeat(elapsed, ShotDuration);
            float movement = Mathf.SmoothStep(0f, 1f, localTime / ShotDuration);
            ShowShot(shot, movement);
            Darkness = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Min(localTime, ShotDuration - localTime) / ShotFadeDuration);
        }

        internal void ShowFinish(float progress) => ShowShot(
            new Shot(new(-2.10f, 2.08f, -.23f), new(-.82f, 2.32f, -1.02f), new(-2.64f, 1.29f, .65f), 58f),
            Mathf.SmoothStep(0f, 1f, progress));

        private void ShowShot(Shot shot, float movement)
        {
            if (!camera)
            {
                camera = new GameObject("Nook title flythrough").AddComponent<Camera>();
                camera.CopyFrom(cockpit);
                camera.cullingMask &= ~LayerMask.GetMask("UI");
                camera.nearClipPlane = .05f;
                var settings = camera.GetUniversalAdditionalCameraData();
                settings.renderPostProcessing = cockpit.GetUniversalAdditionalCameraData().renderPostProcessing;
                settings.allowXRRendering = false;
            }

            cockpit.enabled = false;
            camera.enabled = true;
            var position = Vector3.Lerp(shot.Start, shot.End, movement);
            camera.fieldOfView = shot.FieldOfView;
            camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(shot.Focus - position));
        }

        internal void Dispose()
        {
            Update(false, 0f);
            if (camera) Object.Destroy(camera.gameObject);
        }
    }
}
