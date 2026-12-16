using System;
using UnityEngine;

namespace Nook
{
    [Serializable]
    internal sealed class PlayerOptions
    {
        private const string Key = "Nook.PlayerOptions.v1";
        private static PlayerOptions current;
        internal static PlayerOptions Current
        {
            get
            {
                if (current != null) return current;
                current = new PlayerOptions();
                if (PlayerPrefs.HasKey(Key)) JsonUtility.FromJsonOverwrite(PlayerPrefs.GetString(Key), current);
                return current;
            }
        }
        internal void Save() => PlayerPrefs.SetString(Key, JsonUtility.ToJson(this));
        internal static void ClearCache() => current = null;

        public bool vestEnabled = true;
        public float vestIntensity = .5f;
        public float motor = 1, tyres = 1, winch = 1, suction = 1, ambience = 1, menuSound = .5f, music = .30f, gameplayMusic = .20f;
        public float fov, seatHeight, seatPitch, cameraSpeed = 540, menuDistance = .92f, menuSize = 1, textSize = 1;
        public float sightSize = 1, gaugeSize = 1, comfort, shakeFilter;
        public int sightShape;
        public bool contrast, signals = true, hints, confirmReturn;
        public int fps = -1, sync = -1, aa;
        public float renderScale, shadows = -1, xrScale = 1;
        public int width, height, displayMode;
        public int pauseButton, recenterButton, checkpointButton;
        public string pauseKey = "Escape", recenterKey = "F8", checkpointKey = "None";

        internal float SoundGain(string key)
        {
            if (key == "motor") return motor;
            if (key == "tyres-wood") return tyres;
            if (key.StartsWith("hook-", StringComparison.Ordinal) || key.StartsWith("winch-", StringComparison.Ordinal)) return winch;
            if (key.StartsWith("suction-", StringComparison.Ordinal)) return suction;
            return ambience;
        }
    }
}
