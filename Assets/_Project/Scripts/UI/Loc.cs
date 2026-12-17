using System;
using System.Collections.Generic;
using UnityEngine;

namespace BasketArcade.UI
{
    public enum Language
    {
        English = 0,
        Japanese = 1
    }

    /// <summary>
    /// Tiny localization table for the on-screen text (English / Japanese). The language is saved between sessions;
    /// default English. Numbers (+2, +3, countdown) stay numeric in both languages.
    /// </summary>
    public static class Loc
    {
        const string k_PrefsKey = "BasketArcade.Language";

        static Language? s_Current;

        public static event Action<Language> Changed;

        public static Language Current
        {
            get
            {
                if (!s_Current.HasValue)
                {
                    var stored = 0;
                    try { stored = PlayerPrefs.GetInt(k_PrefsKey, 0); } catch { /* prefs are a convenience */ }
                    s_Current = Enum.IsDefined(typeof(Language), stored) ? (Language)stored : Language.English;
                }
                return s_Current.Value;
            }
        }

        public static bool IsJapanese => Current == Language.Japanese;

        public static void Set(Language language)
        {
            if (s_Current.HasValue && s_Current.Value == language)
                return;
            s_Current = language;
            try
            {
                PlayerPrefs.SetInt(k_PrefsKey, (int)language);
                PlayerPrefs.Save();
            }
            catch { /* prefs are a convenience */ }
            Changed?.Invoke(language);
        }

        public static Language Toggle()
        {
            var next = Current == Language.English ? Language.Japanese : Language.English;
            Set(next);
            return next;
        }

        /// <summary>Forgets the cached value (used by tests).</summary>
        public static void ResetCache() => s_Current = null;

        public static string Get(string key) => Get(key, Current);

        public static string Get(string key, Language language)
        {
            if (!s_Table.TryGetValue(key, out var entry))
                return key;
            var index = (int)language;
            return index < entry.Length && !string.IsNullOrEmpty(entry[index]) ? entry[index] : entry[0];
        }

        public static string Format(string key, params object[] args) => string.Format(Get(key), args);

        /// <summary>Every key in the table (tests check each has both languages).</summary>
        public static IEnumerable<string> Keys => s_Table.Keys;

        // { English, Japanese }
        static readonly Dictionary<string, string[]> s_Table = new Dictionary<string, string[]>
        {
            // Messages
            ["msg.grab"] = new[] { "GRAB A BALL!", "ボールをつかめ！" },
            ["msg.go"] = new[] { "GO!", "スタート！" },
            ["msg.timeUp"] = new[] { "TIME UP!", "タイムアップ！" },
            ["msg.newBest"] = new[] { "NEW BEST!", "新記録！" },
            ["msg.hoopMoving"] = new[] { "HOOP IS MOVING!", "ゴールが動くぞ！" },
            ["msg.comboLost"] = new[] { "COMBO LOST", "コンボ終了…" },
            ["msg.three"] = new[] { "THREE!", "スリー！" },
            ["msg.swish"] = new[] { "SWISH!", "スウィッシュ！" },
            ["msg.moneyBall"] = new[] { "MONEY BALL x2!", "マネーボール x2！" },
            ["msg.onFire"] = new[] { "ON FIRE x{0}!", "ファイヤー！ x{0}" },
            ["msg.bonus"] = new[] { "BONUS +{0}s", "ボーナス +{0}秒" },
            ["msg.grade"] = new[] { "GRADE {0}", "ランク {0}" },
            ["msg.language"] = new[] { "LANGUAGE: ENGLISH", "言語: 日本語" },
            ["msg.godNoBest"] = new[] { "GOD MODE: best not saved", "ゴッドモード: ベストは記録されません" },
            ["msg.buzzerBeater"] = new[] { "BUZZER BEATER!", "ブザービーター！" },
            ["msg.shotClock"] = new[] { "SHOT CLOCK!", "ショットクロック！" },
            ["msg.shotClockPenalty"] = new[] { "-{0}s", "-{0}秒" },

            // Jumbotron flashes
            ["jumbo.threePointer"] = new[] { "3 POINTER!", "スリーポイント！" },
            ["jumbo.onFire"] = new[] { "ON FIRE!", "ファイヤー！" },
            ["jumbo.money"] = new[] { "MONEY BALL!", "マネーボール！" },

            // Scoreboard
            ["board.getReady"] = new[] { "GET READY", "よーい…" },
            ["board.time"] = new[] { "TIME {0}", "残り {0}" },
            ["board.timeUpGrade"] = new[] { "TIME UP  GRADE {0}", "タイムアップ  ランク {0}" },
            ["board.again"] = new[] { "B / X: again", "B / X: もう一回" },
            ["board.freePlay"] = new[] { "FREE PLAY", "フリープレイ" },
            ["board.challengeHint"] = new[] { "B / X: 60s challenge", "B / X: 60秒チャレンジ" },
            ["board.score"] = new[] { "SCORE", "スコア" },
            ["board.best"] = new[] { "BEST", "ベスト" },
            ["board.made"] = new[] { "MADE", "成功" },
            ["board.streak"] = new[] { "STREAK", "連続" },
            ["board.assist"] = new[] { "ASSIST: {0}", "アシスト: {0}" },

            // Assist levels
            ["assist.easy"] = new[] { "EASY", "かんたん" },
            ["assist.normal"] = new[] { "NORMAL", "ふつう" },
            ["assist.off"] = new[] { "OFF", "オフ" },
            ["assist.god"] = new[] { "GOD MODE", "ゴッドモード" },

            // Main menu
            ["menu.play"] = new[] { "PLAY", "フリープレイ" },
            ["menu.challenge"] = new[] { "60s CHALLENGE", "60秒チャレンジ" },
            ["menu.musicOn"] = new[] { "MUSIC: ON", "音楽: オン" },
            ["menu.musicOff"] = new[] { "MUSIC: OFF", "音楽: オフ" },
            ["menu.best"] = new[] { "BEST SCORE: {0}", "ベストスコア: {0}" },
            ["menu.quit"] = new[] { "QUIT", "終了" },
            ["menu.hint"] = new[] { "Point at a button and pull the trigger", "ボタンを指してトリガーを引いてね" },

            // How To Play board
            ["help"] = new[]
            {
                "<b><color=#FFD54A>HOW TO PLAY</color></b>\n" +
                "GRIP: grab a ball, swing toward the hoop, let go\n" +
                "TRIGGER (empty hand): a ball comes to your hand\n" +
                "Left stick: walk   Right stick left/right: turn\n" +
                "R-stick click / Tab: assist EASY / NORMAL / OFF / <color=#FFD54A>GOD MODE</color>\n" +
                "L-stick click / L: language (Japanese)\n" +
                "Menu button / Esc: main menu   (hold Menu 1s: height)\n" +
                "B or X: start the 60s challenge   A: reset the balls\n" +
                "Score on either hoop. Outside the 3-point arc\n" +
                "or in the corners: 3 points\n" +
                "3 in a row: ON FIRE x2, 6 in a row: x3\n" +
                "<color=#FFD54A>Gold MONEY BALL: double points</color>\n" +
                "Challenge: 3 in a row = +5s, last 20s the hoop moves!\n" +
                "Grades: S 60+  A 40+  B 20+   (GOD MODE: best not saved)",

                "<b><color=#FFD54A>あそびかた</color></b>\n" +
                "グリップ: ボールをつかんで、ゴールに向かって振って離す\n" +
                "トリガー (手が空いてる時): ボールが手元に来る\n" +
                "左スティック: 移動　右スティック左右: 向きを変える\n" +
                "右スティック押し込み / Tab: アシスト かんたん / ふつう / オフ / <color=#FFD54A>ゴッドモード</color>\n" +
                "左スティック押し込み / L: 言語 (English)\n" +
                "メニューボタン / Esc: メインメニュー　(1秒長押し: 身長合わせ)\n" +
                "B か X: 60秒チャレンジ開始　A: ボールをリセット\n" +
                "どっちのゴールでもOK。3ポイントラインの外か\n" +
                "コーナーから: 3点\n" +
                "3連続でファイヤー x2、6連続で x3\n" +
                "<color=#FFD54A>金色のマネーボール: 得点2倍</color>\n" +
                "チャレンジ: 3連続で+5秒、残り20秒でゴールが動く！\n" +
                "ランク: S 60+  A 40+  B 20+　(ゴッドモードはベスト記録なし)"
            },
        };
    }
}
