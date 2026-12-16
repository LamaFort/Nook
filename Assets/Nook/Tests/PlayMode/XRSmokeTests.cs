// Ответственность: проверка загрузки XR smoke-сцены в Play Mode без оборудования.
// SPEC: §15 M0, §18.3
using System.Collections;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs;

namespace Nook.Tests
{
    /// <summary>Проверяет конфигурацию и стабильность сцены; не заменяет проверку VR.</summary>
    public sealed class XRSmokeTests
    {
        /// <summary>Проверяет единственный XR Origin, камеру, ввод и отсутствие свободной локомоции.</summary>
        [UnityTest]
        public IEnumerator SmokeSceneLoadsAndRemainsStableWithoutHeadset()
        {
            yield return SceneManager.LoadSceneAsync("NookXRSmoke");
            for (var i = 0; i < 30; i++) yield return null;
            var origins = Object.FindObjectsByType<XROrigin>(FindObjectsSortMode.None);
            Assert.That(origins, Has.Length.EqualTo(1));
            var origin = origins[0];
            Assert.That(origin.Camera, Is.Not.Null);
            Assert.That(origin.Camera.isActiveAndEnabled, Is.True);
            Assert.That(Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None), Has.Length.EqualTo(1));
            Assert.That(Object.FindObjectsByType<XRInteractionManager>(FindObjectsSortMode.None), Has.Length.EqualTo(1));
            Assert.That(origin.GetComponent<InputActionManager>().actionAssets, Has.Count.EqualTo(1));
            Assert.That(origin.GetComponent<InputActionManager>().actionAssets[0].enabled, Is.True);
            Assert.That(origin.transform.Find("Locomotion").gameObject.activeSelf, Is.False);
            var start = origin.transform.position;
            for (var i = 0; i < 90; i++) yield return null;
            Assert.That(Vector3.Distance(origin.transform.position, start), Is.LessThan(0.001f));
            Assert.That(float.IsNaN(origin.Camera.transform.position.y), Is.False);
            Assert.That(Keyboard.current == null || Keyboard.current.added, Is.True);
        }
    }
}
