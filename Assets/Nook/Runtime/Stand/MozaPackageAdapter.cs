// SPEC: §11. Короткий эффект MOZA SDK с ограниченной амплитудой.
using System;
using UnityEngine;

namespace Nook
{
    internal sealed class MozaPackageAdapter : IForceFeedback
    {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        private mozaAPI.ETConstantForce effect;
        private float nextRefresh;
#endif
        public bool Send(float force)
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            if (!MOZA.MozaWheelInput.IsConnected) return false;
            if (Time.unscaledTime < nextRefresh) return true;
            try
            {
                if (effect == null)
                {
                    var window = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
                    if (window == IntPtr.Zero) return false;
                    var error = mozaAPI.ERRORCODE.NORMAL;
                    effect = mozaAPI.mozaAPI.createWheelbaseETConstantForce(window, ref error);
                    if (effect == null || error != mozaAPI.ERRORCODE.NORMAL) return false;
                    effect.setDuration(100);
                }

                effect.setMagnitude((long)(Mathf.Clamp(force, -1f, 1f) * 10000f));
                effect.start();
                nextRefresh = Time.unscaledTime + .05f;
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"MOZA FFB: {exception.Message}");
                return false;
            }
#else
            return false;
#endif
        }

        public void Stop()
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            if (effect == null) return;
            try
            {
                effect.setMagnitude(0);
                effect.stop();
                mozaAPI.mozaAPI.stopForceFeedback();
            }
            catch (Exception exception) { Debug.LogWarning($"MOZA FFB stop: {exception.Message}"); }
            finally { effect = null; nextRefresh = 0f; }
#endif
        }
    }
}
