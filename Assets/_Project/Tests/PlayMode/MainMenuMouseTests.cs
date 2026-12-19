using System.Collections;
using System.Linq;
using BasketArcade.Game;
using BasketArcade.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BasketArcade.Tests.PlayMode
{
    /// <summary>
    /// The title screen with no headset (pressing Play in the Editor without Quest Link): a mouse click on PLAY must
    /// open the mode select, and a click there must hit the mode buttons, not the title buttons under the panel.
    /// </summary>
    public sealed class MainMenuMouseTests
    {
        [UnitySetUp]
        public IEnumerator LoadMenu()
        {
            LogAssert.ignoreFailingMessages = true; // the XR rig may complain without a headset
            yield return SceneManager.LoadSceneAsync(GameLaunch.MenuScene, LoadSceneMode.Single);
            yield return null;
            yield return null;
        }

        static Button Active(string name) =>
            Object.FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(b => b.name == name && b.isActiveAndEnabled);

        static Vector2 ScreenCentre(Button button, Camera camera) =>
            RectTransformUtility.WorldToScreenPoint(camera, button.GetComponent<RectTransform>().TransformPoint(button.GetComponent<RectTransform>().rect.center));

        [UnityTest]
        public IEnumerator MouseOnPlay_OpensModeSelect_ThenHitsModeButtons()
        {
            var camera = Camera.main;
            Assert.IsNotNull(camera, "main camera");
            var menu = Object.FindFirstObjectByType<MainMenuController>();
            Assert.IsNotNull(menu, "main menu controller");
            Assert.IsFalse(menu.ModeSelectOpen);

            var play = Active("Play Button");
            Assert.IsNotNull(play, "PLAY button");
            var hit = DesktopMouseClicks.ButtonAt(ScreenCentre(play, camera), camera);
            Assert.AreSame(play, hit, "a click on PLAY hits PLAY");
            hit.onClick.Invoke();
            Assert.IsTrue(menu.ModeSelectOpen, "PLAY opens the mode select");

            yield return null;
            yield return null;

            foreach (var name in new[] { "Practice Button", "Challenge Button", "3v3 Button" })
            {
                var button = Active(name);
                Assert.IsNotNull(button, name);
                Assert.AreSame(button, DesktopMouseClicks.ButtonAt(ScreenCentre(button, camera), camera), $"a click on {name} hits it");
            }
            Assert.IsTrue(GameLaunch.TeamModesAvailable, "3 vs 3 against bots is available");
        }
    }
}
