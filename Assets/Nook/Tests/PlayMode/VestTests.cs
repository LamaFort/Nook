using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Nook.Tests
{
    public sealed class VestTests
    {
        [Test]
        public void TwelveDistinctPatternsUseShortBoundedPulses()
        {
            var signals = new HashSet<string>();
            Assert.That(VestPatterns.All.Length, Is.EqualTo(12));
            Assert.That(System.Enum.GetValues(typeof(VestCue)).Length, Is.EqualTo(12));
            foreach (var pattern in VestPatterns.All)
            {
                string signal = "";
                int end = 0;
                foreach (var beat in pattern.Beats)
                {
                    Assert.That(beat.Delay, Is.GreaterThanOrEqualTo(end));
                    Assert.That(beat.Duration, Is.InRange(1, 200));
                    Assert.That(beat.Strength, Is.InRange(1, 100));
                    Assert.That(VestPatterns.Frame(beat, 0f, default), Is.Null);
                    string json = VestPatterns.Frame(beat, 1f, default);
                    Assert.That(json, Does.Contain("pathPoints"));
                    Assert.That(VestPatterns.Frame(beat, 3f, default), Is.EqualTo(json));
                    signal += beat.Delay + json;
                    end = beat.Delay + beat.Duration;
                }
                Assert.That(signals.Add(signal), Is.True, pattern.Name);
            }
        }

        [Test]
        public void ImpactsAreDirectionalAndOnlyStopOurOwnKeys()
        {
            var beat = VestPatterns.All[(int)VestCue.Collision].Beats[0];
            string Hit(Vector3 dir) => VestPatterns.Frame(beat, .5f, dir);
            Assert.That(Hit(Vector3.left), Does.Contain("0.18").And.Not.Contain("0.82"));
            Assert.That(Hit(Vector3.right), Does.Contain("0.82").And.Not.Contain("0.18"));
            Assert.That(Hit(Vector3.back), Does.Contain("VestBack").And.Not.Contain("VestFront"));
            Assert.That(Hit(Vector3.forward), Does.Contain("VestFront").And.Contain("\"intensity\":45"));
            Assert.That(VestPatterns.Stop, Does.Contain("NookFront").And.Contain("NookBack").And.Not.Contain("turnOffAll"));
        }

        [Test]
        public void DeviceListDistinguishesThePlayerFromTheVest()
        {
            Assert.That(VestPlayer.Parse("{\"ConnectedPositions\":[\"Head\"],\"ActiveKeys\":[\"Vest\"]}"), Is.EqualTo(VestPlayer.State.NoVest));
            Assert.That(VestPlayer.Parse("{\"ConnectedPositions\": [\"Head\", \"Vest\"]}"), Is.EqualTo(VestPlayer.State.Ready));
            Assert.That(VestPlayer.Parse("{\"ConnectedPositions\":[\"VestBack\"]}"), Is.EqualTo(VestPlayer.State.Ready));
            Assert.That(VestPlayer.Parse("{}"), Is.EqualTo(VestPlayer.State.Unsupported));
        }

        [UnityTest]
        public IEnumerator MenuPreviewsAndSavesWithoutHardware()
        {
            var options = PlayerOptions.Current;
            string saved = JsonUtility.ToJson(options);
            try
            {
                yield return SceneManager.LoadSceneAsync("NookRoom");
                var car = Object.FindFirstObjectByType<CarController>();
                var menu = car.GetComponent<GameMenu>() ?? car.gameObject.AddComponent<GameMenu>();
                menu.SetScreen(GameMenu.Screen.Paused);
                Click("Настройки");
                Click("Стенд");
                Click("Жилет TactSuit Air");
                Assert.That(new PlayerOptions().vestIntensity, Is.EqualTo(.5f));
                GameObject.Find("Сила вибрации slider").GetComponent<Slider>().value = 7;
                Assert.That(options.vestIntensity, Is.EqualTo(.35f).Within(.001f));
                bool previous = options.vestEnabled;
                Click("Тактильная отдача binding");
                Assert.That(options.vestEnabled, Is.Not.EqualTo(previous));
                Click("Тактильная отдача binding");
                foreach (var pattern in VestPatterns.All)
                {
                    var value = GameObject.Find("Сценарий binding").GetComponentInChildren<Text>();
                    Assert.That(value.text, Does.Contain(pattern.Name));
                    Click("Проверить эффект");
                    Click("Сценарий binding");
                }
                Click("Назад");
                Assert.That(GameObject.Find("Платформа 4DoF"), Is.Not.Null);
                Assert.That(PlayerPrefs.GetString("Nook.PlayerOptions.v1"), Does.Contain("vestIntensity"));
            }
            finally
            {
                JsonUtility.FromJsonOverwrite(saved, options);
                options.Save();
                Time.timeScale = 1f;
            }
        }

        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
    }
}
