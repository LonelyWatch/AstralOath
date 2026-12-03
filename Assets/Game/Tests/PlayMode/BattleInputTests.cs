#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using AstralOath.Client.BattleScene;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class BattleInputTests
    {
        [UnityTest]
        public IEnumerator BattleInputWaitsForHomeThenOwnsOnlyItsScene()
        {
            var home = new GameObject("HomeInput", typeof(EventSystem));
            var scene = SceneManager.CreateScene("InputOwnership");
            var input = new GameObject("BattleInput");
            input.SetActive(false);
            input.AddComponent<EventSystem>().enabled = false;
            input.SetActive(true);
            SceneManager.MoveGameObjectToScene(input, scene);
            var host = new GameObject("BattleHost");
            host.SetActive(false);
            SceneManager.MoveGameObjectToScene(host, scene);
            host.AddComponent<BattleHudPreview>();
            try
            {
                host.SetActive(true);
                yield return null;
                Assert.That(input.GetComponent<EventSystem>().enabled, Is.False,
                    "A scene must not take input from a still-active home page.");
                Assert.That(EventSystem.current, Is.SameAs(home.GetComponent<EventSystem>()));
                home.GetComponent<EventSystem>().enabled = false;
                host.SetActive(false);
                host.SetActive(true);
                yield return null;
                Assert.That(input.GetComponent<EventSystem>().enabled, Is.True,
                    "Standalone entry and staged activation need the scene's input owner.");
                Assert.That(EventSystem.current, Is.SameAs(input.GetComponent<EventSystem>()));
                Assert.That(Object.FindObjectsOfType<EventSystem>().Count(item => item.isActiveAndEnabled), Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(home);
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(input);
                SceneManager.UnloadSceneAsync(scene);
            }
        }
    }
}
#endif
