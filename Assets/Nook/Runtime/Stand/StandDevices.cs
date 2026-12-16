// SPEC: §3. Подключение менеджеров ввода из лабораторных пакетов.
using MOZA;
using ThrustmasterT16000M;
using UnityEngine;

namespace Nook
{
    internal static class StandDevices
    {
        internal static void Connect(StandInputProfile profile)
        {
            if (!profile) return;
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            if (profile.useMoza && !Object.FindFirstObjectByType<MozaWheelManager>())
                new GameObject("MOZA Wheel Manager").AddComponent<MozaWheelManager>();
#endif
            if (profile.useT16000MStick && !Object.FindFirstObjectByType<T16000MManager>())
                new GameObject("T.16000M Manager").AddComponent<T16000MManager>();
        }
    }
}
