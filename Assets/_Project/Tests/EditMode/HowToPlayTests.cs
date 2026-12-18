using System.Linq;
using BasketArcade.EditorTools;
using BasketArcade.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace BasketArcade.Tests.EditMode
{
    public sealed class HowToPlayTests
    {
        static readonly string[] s_Keys = { "menu.howTo", "howto.title", "howto.back", "howto.controls", "howto.scoring", "tips.firstLaunch", "help" };

        [Test]
        public void EveryHowToPlayText_HasEnglishAndJapanese()
        {
            foreach (var key in s_Keys)
            {
                var english = Loc.Get(key, Language.English);
                var japanese = Loc.Get(key, Language.Japanese);
                Assert.AreNotEqual(key, english, $"{key} missing");
                Assert.IsFalse(string.IsNullOrWhiteSpace(japanese), $"{key} has no Japanese");
                Assert.AreNotEqual(english, japanese, $"{key} Japanese is the English text");
            }
        }

        [Test]
        public void HowToPlay_DescribesTheRealControlsAndRules()
        {
            var controls = Loc.Get("howto.controls", Language.English);
            foreach (var part in new[] { "GRIP", "TRIGGER", "Left stick", "Right stick", "B</b> or <b>X", "<b>A</b>", "<b>X</b> in a match", "call for the ball", "Right stick click", "ZONE", "Left stick click", "Menu" })
                StringAssert.Contains(part, controls);
            foreach (var gone in new[] { "NORMAL", "OFF", "GOD MODE" })
                StringAssert.DoesNotContain(gone, controls);
            foreach (var part in new string[0])
                StringAssert.Contains(part, controls);
            var scoring = Loc.Get("howto.scoring", Language.English);
            foreach (var part in new[] { "<b>2</b>", "<b>3</b>", "x2", "x3", "MONEY BALL", "24 s", "+5 s", "20 s", "-2 s", "S 60+" })
                StringAssert.Contains(part, scoring);
        }

        [Test]
        public void TitleScreen_HasHowToPlayPanelThatStartsClosedWithBack()
        {
            EditorSceneManager.OpenScene(MainMenuSceneBuilder.ScenePath, OpenSceneMode.Single);
            var controller = Object.FindFirstObjectByType<MainMenuController>();
            Assert.IsNotNull(controller);
            var so = new SerializedObject(controller);
            var button = (Button)so.FindProperty("m_HowTo").objectReferenceValue;
            var panel = (GameObject)so.FindProperty("m_HowToPanel").objectReferenceValue;
            var back = (Button)so.FindProperty("m_HowToBack").objectReferenceValue;
            Assert.IsNotNull(button, "HOW TO PLAY button");
            Assert.IsNotNull(panel, "HOW TO PLAY panel");
            Assert.IsNotNull(back, "BACK button");
            Assert.IsFalse(panel.activeSelf, "the panel starts closed");
            Assert.IsTrue(back.transform.IsChildOf(panel.transform));
            Assert.IsTrue(panel.GetComponent<Image>().raycastTarget, "the open panel blocks the title buttons under it");
            Assert.AreEqual(panel.transform.parent.childCount - 1, panel.transform.GetSiblingIndex(), "panel draws on top");

            // No two title buttons overlap (the panels' own buttons are checked within each panel).
            var rects = panel.transform.parent.GetComponentsInChildren<Button>(true)
                .Where(b => b.transform.parent == panel.transform.parent)
                .Select(b => (b.name, r: (RectTransform)b.transform)).ToArray();
            for (var i = 0; i < rects.Length; i++)
            for (var j = i + 1; j < rects.Length; j++)
            {
                var a = new Rect(rects[i].r.anchoredPosition - rects[i].r.sizeDelta / 2f, rects[i].r.sizeDelta);
                var b = new Rect(rects[j].r.anchoredPosition - rects[j].r.sizeDelta / 2f, rects[j].r.sizeDelta);
                Assert.IsFalse(a.Overlaps(b), $"{rects[i].name} overlaps {rects[j].name}");
            }
        }

        [Test]
        public void TitleScreen_ShowsTheCredit()
        {
            EditorSceneManager.OpenScene(MainMenuSceneBuilder.ScenePath, OpenSceneMode.Single);
            var credit = Object.FindObjectsByType<TMPro.TextMeshProUGUI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(t => t.name == "Credit");
            Assert.IsNotNull(credit);
            Assert.AreEqual("Made by Raku Studios in collaboration with WACOM", credit.text);
            Assert.IsTrue(credit.gameObject.activeInHierarchy, "visible on the title screen");
        }

        [Test]
        public void TitleScreen_EveryText_IsTranslated_AndSettingsHasLanguage()
        {
            EditorSceneManager.OpenScene(MainMenuSceneBuilder.ScenePath, OpenSceneMode.Single);
            var controller = Object.FindFirstObjectByType<MainMenuController>();
            var so = new SerializedObject(controller);
            Assert.IsNotNull(so.FindProperty("m_Settings").objectReferenceValue, "SETTINGS button on the title screen");
            var settings = (GameObject)so.FindProperty("m_SettingsPanel").objectReferenceValue;
            Assert.IsNotNull(settings);
            Assert.IsFalse(settings.activeSelf, "settings start closed");
            Assert.IsTrue(((Button)so.FindProperty("m_Language").objectReferenceValue).transform.IsChildOf(settings.transform), "language is in SETTINGS");

            var texts = controller.GetComponentsInChildren<TMPro.TMP_Text>(true);
            var language = Loc.Current;
            try
            {
                Loc.Set(Language.English);
                controller.Refresh();
                var english = texts.Select(t => t.text).ToArray();
                Loc.Set(Language.Japanese);
                controller.Refresh();
                for (var i = 0; i < texts.Length; i++)
                {
                    if (texts[i].name == "Credit")
                        continue; // Ace's credit line is the same in both languages
                    Assert.AreNotEqual(english[i], texts[i].text, $"{texts[i].transform.parent.name}/{texts[i].name} is not translated");
                    Assert.IsTrue(texts[i].text.Any(c => c >= 0x3040 && c <= 0x9FFF), $"{texts[i].name}: no Japanese in \"{texts[i].text}\"");
                }
            }
            finally
            {
                Loc.Set(language);
            }
        }

        [Test]
        public void QuickPlay_HasFirstLaunchTips()
        {
            EditorSceneManager.OpenScene(QuickPlaySceneBuilder.ScenePath, OpenSceneMode.Single);
            var tips = Object.FindFirstObjectByType<FirstLaunchTips>(FindObjectsInactive.Include);
            Assert.IsNotNull(tips);
            var so = new SerializedObject(tips);
            Assert.IsNotNull(so.FindProperty("m_Text").objectReferenceValue);
            Assert.IsNotNull(so.FindProperty("m_Pool").objectReferenceValue);
        }
    }
}
