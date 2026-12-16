using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Nook
{
    [DefaultExecutionOrder(60)]
    internal sealed class NookGameplayAudio : MonoBehaviour
    {
        private const float LowReserve = .22f;
        private const float SuctionVolume = .75f;
        private readonly Dictionary<string, AudioClip> clips = new();
        private readonly List<AudioSource> voices = new();
        private CarController car;
        private InputMapper input;
        private Rigidbody body;
        private SuctionController suction;
        private WinchController winch;
        private RoomPuzzle puzzle;
        private RoomToyControls toys;
        private GameObject worldAudio;
        private AudioSource motor, tyres, winchMotor, pump, nearSound, hookSound, roomSound, train, clock, city, arrival;
        private bool paused, lastAdhered, lastSuction, lastTaut, lastSwitch, lastSignal, lastArrival;
        private bool lastFalling;
        private float lastVerticalSpeed, lastReserve = 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            SceneManager.sceneLoaded -= Install;
            SceneManager.sceneLoaded += Install;
        }

        private static void Install(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "NookRoom" && scene.name != "NookDriving") return;
            var car = FindFirstObjectByType<CarController>();
            if (car && car.gameObject.scene == scene && !car.GetComponent<NookGameplayAudio>())
                car.gameObject.AddComponent<NookGameplayAudio>();
        }

        private void Awake()
        {
            foreach (var clip in Resources.LoadAll<AudioClip>("NookAudio")) clips.Add(clip.name, clip);
            if (clips.Count == 0)
            {
                enabled = false;
                return;
            }

            car = GetComponent<CarController>();
            body = GetComponent<Rigidbody>();
            input = GetComponent<InputMapper>();
            winch = GetComponent<WinchController>();
            suction = GetComponent<SuctionController>();
            puzzle = FindFirstObjectByType<RoomPuzzle>();
            worldAudio = new GameObject("Nook room audio");
            SceneManager.MoveGameObjectToScene(worldAudio, gameObject.scene);
            var world = worldAudio.transform;
            motor = Voice("Drive motor", transform, 1f, 2f);
            tyres = Voice("Tyres", transform, 1f, 2f);
            winchMotor = Voice("Winch drum", transform, 1f, 2f);
            pump = Voice("Vacuum pump", transform, 1f, 2f);
            nearSound = Voice("Cockpit effects", transform, .35f, 2f);
            hookSound = Voice("Hook contact", world, 1f, 4f);
            roomSound = Voice("Room effects", world, 1f, 5f);
            if (winch)
            {
                winch.ShotResolved += OnShot;
                winch.Returned += OnHookReturn;
            }
            if (suction && clips.GetValueOrDefault("suction-reject"))
            {
                suction.HasExternalRejectAudio = true;
                suction.Rejected += OnSuctionReject;
            }

            if (gameObject.scene.name == "NookRoom")
            {
                clock = RoomVoice("Clock ticking", "Wall Clock");
                city = RoomVoice("Distant traffic", "Window Fill");
                toys = FindFirstObjectByType<RoomToyControls>();
                if (puzzle || toys) train = Voice("Railway rolling stock", world, 1f, 5f);
                if (puzzle)
                {
                    arrival = Voice("Station bell", world, 1f, 6f);
                }
            }
        }

        private void Update()
        {
            if (arrival && puzzle.Completed && !lastArrival)
            {
                lastArrival = true;
                arrival.transform.position = puzzle.StationAudioPoint.position;
                Play(arrival, "station", .48f);
            }
            bool menuOpen = input && input.Suspended;
            if (menuOpen != paused)
            {
                paused = menuOpen;
                foreach (var voice in voices)
                {
                    if (voice == arrival) continue;
                    if (paused) voice.Pause(); else voice.UnPause();
                }
            }
            if (paused) return;

            UpdateCarSound();
            SetLoop(clock, "clock", .07f);
            SetLoop(city, "traffic", .095f);
            if (toys && toys.trainEngine)
            {
                if (toys.TrainMoving && !lastSwitch) PlayInRoom(toys.trainLever.transform, "turnout", .25f);
                lastSwitch = toys.TrainMoving;
                train.transform.position = toys.trainEngine.position;
                SetLoop(train, "train", toys.TrainMoving && toys.trainEngine.isKinematic ? .24f : 0f);
            }
            else if (puzzle) UpdateRailway();
        }

        private void UpdateCarSound()
        {
            float speed = body.linearVelocity.magnitude;
            float speedScale = Mathf.Clamp01(speed / .8f);
            float throttle = input ? input.Current.Throttle + input.Current.Brake : 0f;
            bool active = !car.IsRespawning;
            bool inContact = car.GroundedWheels >= 2;
            float motorLevel = Mathf.Max(speedScale * .12f, throttle * .18f);
            SetLoop(motor, "motor", active && inContact ? motorLevel * .375f : 0f, Mathf.Lerp(.77f, 1.23f, speedScale));
            bool soft = car.CurrentSurface && car.CurrentSurface.Kind == SurfaceKind.Porous;
            SetLoop(tyres, "tyres-wood", active && inContact && !soft ? speedScale * .115f * .85f : 0f,
                Mathf.Lerp(.72f, 1.12f, speedScale));

            float tautThreshold = lastTaut ? .004f : .012f;
            bool taut = winch && winch.Attached &&
                Vector3.Distance(winch.CableOrigin, winch.HookPoint) > winch.CableLength + tautThreshold;
            bool retract = winch && winch.State == WinchState.Retracting;
            bool payOut = winch && winch.State == WinchState.PayingOut;
            SetLoop(winchMotor, payOut ? "winch-payout" : "winch-reel",
                active && (retract || payOut) ? (taut ? .23f : .15f) * .5f : 0f);
            if (active && taut && !lastTaut) Play(nearSound, "winch-tension", .06f);
            lastTaut = taut;

            bool on = suction && suction.IsOn;
            bool adhered = suction && suction.Adhered;
            bool falling = car.IsFalling;
            float reserve = suction ? suction.Reserve : 1f;
            if (active)
            {
                if (on && !lastSuction)
                {
                    Play(nearSound, "suction-switch", .24f * SuctionVolume);
                    if (adhered) Play(nearSound, "suction-seal", .27f * SuctionVolume);
                }
                if (lastSuction && !on) Play(nearSound, "suction-release", .19f * SuctionVolume);
                else if (lastAdhered && !adhered && falling) Play(nearSound, "suction-release", .25f * SuctionVolume);
                if (on && reserve <= LowReserve && lastReserve > LowReserve)
                    Play(nearSound, "suction-low", .24f * SuctionVolume);
                if (inContact && lastFalling && !falling && lastVerticalSpeed < -.38f)
                    Play(nearSound, "landing", Mathf.Clamp(-lastVerticalSpeed * .12f, .10f, .25f));
            }

            SetLoop(pump, "suction-pump", active && on ? (adhered ? .12f : .075f) * SuctionVolume : 0f);
            lastSuction = on;
            lastAdhered = adhered;
            lastReserve = reserve;
            lastFalling = falling;
            lastVerticalSpeed = body.linearVelocity.y;
        }

        private void UpdateRailway()
        {
            if (train)
            {
                train.transform.position = puzzle.TrainAudioPoint.position;
                SetLoop(train, "train", puzzle.SignalSet && !puzzle.Completed ? .24f : 0f);
            }

            if (puzzle.SwitchSet && !lastSwitch) PlayInRoom(puzzle.TurnoutAudioPoint, "turnout", .25f);
            if (puzzle.SignalSet && !lastSignal) PlayInRoom(puzzle.SignalAudioPoint, "station", .14f);
            lastSwitch = puzzle.SwitchSet;
            lastSignal = puzzle.SignalSet;
        }

        private AudioSource RoomVoice(string name, string landmark)
        {
            var point = GameObject.Find(landmark);
            if (!point) return null;
            var source = Voice(name, worldAudio.transform, 1f, 6f);
            source.transform.position = point.transform.position;
            return source;
        }

        private AudioSource Voice(string name, Transform parent, float spatial, float distance)
        {
            var node = new GameObject(name);
            node.transform.SetParent(parent, false);
            var source = node.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = spatial;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = .18f;
            source.maxDistance = distance;
            source.dopplerLevel = 0f;
            voices.Add(source);
            return source;
        }

        private void OnShot(Vector3 point, bool hit)
        {
            Play(nearSound, "winch-fire", .12f);
            hookSound.transform.position = point;
            Play(hookSound, hit ? "hook-latch" : "hook-miss", hit ? .24f : .19f);
        }

        private void OnHookReturn() => Play(nearSound, "winch-return", .08f);
        private void OnSuctionReject() => Play(nearSound, "suction-reject", .28f * SuctionVolume);

        private void PlayInRoom(Transform point, string key, float volume)
        {
            roomSound.transform.position = point.position;
            Play(roomSound, key, volume);
        }

        private void Play(AudioSource source, string key, float volume)
        {
            var clip = clips.GetValueOrDefault(key);
            if (clip) source.PlayOneShot(clip, volume * PlayerOptions.Current.SoundGain(key));
        }

        private void SetLoop(AudioSource source, string key, float volume, float pitch = 1f)
        {
            if (!source) return;
            var clip = clips.GetValueOrDefault(key);
            if (source.clip != clip)
            {
                source.Stop();
                source.clip = clip;
                source.loop = true;
                source.volume = 0f;
            }
            if (!clip) return;
            volume *= PlayerOptions.Current.SoundGain(key);
            source.pitch = pitch;
            source.volume = Mathf.MoveTowards(source.volume, volume, 1.8f * Time.deltaTime);
            if (volume > 0f && !source.isPlaying) source.Play();
            else if (source.volume <= 0f && source.isPlaying) source.Stop();
        }

        private void OnDestroy()
        {
            if (winch)
            {
                winch.ShotResolved -= OnShot;
                winch.Returned -= OnHookReturn;
            }
            if (suction)
            {
                suction.Rejected -= OnSuctionReject;
                suction.HasExternalRejectAudio = false;
            }
            if (worldAudio) Destroy(worldAudio);
        }
    }
}
