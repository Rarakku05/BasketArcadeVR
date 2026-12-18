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
            ["msg.zoneReady"] = new[] { "ZONE READY!  R-stick click", "ゾーン準備OK！ 右スティック押し込み" },
            ["msg.zoneActivated"] = new[] { "ZONE!  On fire while the ZONE music plays", "ゾーン！ ゾーンBGMが鳴っている間、燃えるボール" },
            ["msg.zoneCharging"] = new[] { "ZONE {0}%", "ゾーン {0}%" },
            ["board.zoneCharge"] = new[] { "ZONE {0}%", "ゾーン {0}%" },
            ["board.zoneReady"] = new[] { "ZONE READY", "ゾーンOK" },
            ["board.zoneActive"] = new[] { "ZONE ON", "ゾーン発動中" },
            ["lb.title"] = new[] { "LEADERBOARD", "ランキング" },
            ["lb.anonymous"] = new[] { "Anonymous", "名無しプレイヤー" },
            ["lb.win"] = new[] { "W", "勝" },
            ["lb.loss"] = new[] { "L", "負" },
            ["lb.empty"] = new[] { "No scores yet. Play to get on the board!", "まだ記録がありません。プレイしてランクインしよう！" },
            ["lb.tabChallenge"] = new[] { "60s", "60秒" },
            ["lb.tab1"] = new[] { "1 vs 1", "1対1" },
            ["lb.tab3"] = new[] { "3 vs 3", "3対3" },
            ["lb.tab5"] = new[] { "5 vs 5", "5対5" },
            ["lb.newRecord"] = new[] { "NEW RECORD!", "新記録！" },
            ["lb.rank"] = new[] { "RANK #{0}", "{0}位" },
            ["lb.outside"] = new[] { "Saved (not in the top {0})", "保存しました（トップ{0}圏外）" },
            ["kb.title"] = new[] { "ENTER YOUR NAME", "名前を入力" },
            ["kb.hint"] = new[] { "Point and pull the trigger. Leave it empty to stay Anonymous.", "指してトリガー。空のままなら「名無しプレイヤー」" },
            ["kb.ok"] = new[] { "OK", "決定" },
            ["kb.skip"] = new[] { "SKIP", "スキップ" },
            ["kb.del"] = new[] { "DEL", "削除" },
            ["kb.space"] = new[] { "SPACE", "スペース" },
            ["kb.kana"] = new[] { "KANA", "かな" },
            ["kb.abc"] = new[] { "ABC", "英字" },
            ["kb.katakana"] = new[] { "KATAKANA", "カタカナ" },
            ["kb.hiragana"] = new[] { "HIRAGANA", "ひらがな" },
            ["results.title"] = new[] { "RESULTS", "リザルト" },
            ["results.challenge"] = new[] { "60s CHALLENGE", "60秒チャレンジ" },
            ["results.ot"] = new[] { "OVERTIME", "延長戦" },
            ["results.score"] = new[] { "SCORE", "スコア" },
            ["results.best"] = new[] { "BEST {0}", "ベスト {0}" },
            ["results.made"] = new[] { "MADE {0}", "成功 {0}" },
            ["results.streak"] = new[] { "BEST STREAK {0}", "最高連続 {0}" },
            ["results.grade"] = new[] { "GRADE", "評価" },
            ["results.zone"] = new[] { "ZONE x{0}", "ゾーン {0}回" },
            ["results.pts"] = new[] { "{0} PTS", "{0}点" },
            ["results.fg"] = new[] { "FG {0}", "シュート {0}" },
            ["results.three"] = new[] { "3PT {0}", "3ポイント {0}" },
            ["results.reb"] = new[] { "{0} REB", "リバウンド {0}" },
            ["results.ast"] = new[] { "{0} AST", "アシスト {0}" },
            ["results.dunks"] = new[] { "{0} DUNKS", "ダンク {0}" },
            ["results.colPts"] = new[] { "PTS", "得点" },
            ["results.colReb"] = new[] { "REB", "リバ" },
            ["results.colAst"] = new[] { "AST", "アシ" },
            ["results.box"] = new[] { "BOX SCORE", "ボックススコア" },
            ["results.again"] = new[] { "PLAY AGAIN  (B / X)", "もう一度  (B / X)" },
            ["results.rematch"] = new[] { "REMATCH  (B)", "再戦  (B)" },
            ["results.modeSelect"] = new[] { "MODE SELECT  (Y)", "モード選択  (Y)" },
            ["results.toTitle"] = new[] { "TITLE  (Menu)", "タイトルへ  (Menu)" },
            ["board.zoneTime"] = new[] { "ZONE {0}s", "ゾーン 残り{0}秒" },
            ["jumbo.zone"] = new[] { "ZONE!", "ゾーン！" },
            ["msg.dunk"] = new[] { "DUNK!!", "ダンク！！" },
            // Matches vs bots
            ["match.you"] = new[] { "YOU", "あなた" },
            ["match.home"] = new[] { "HOME", "ホーム" },
            ["match.away"] = new[] { "AWAY", "アウェイ" },
            ["match.tipOff"] = new[] { "TIP-OFF!", "ティップオフ！" },
            ["match.foul"] = new[] { "FOUL!", "ファウル！" },
            ["match.freeThrows"] = new[] { "FREE THROWS x{0}", "フリースロー x{0}" },
            ["match.freeThrowMade"] = new[] { "FREE THROW +1", "フリースロー +1" },
            ["match.outOfBounds"] = new[] { "OUT OF BOUNDS", "アウトオブバウンズ" },
            ["match.overtime"] = new[] { "TIED! OVERTIME", "同点！延長戦" },
            ["match.win"] = new[] { "YOU WIN!", "勝利！" },
            ["match.lose"] = new[] { "YOU LOSE", "敗北" },
            ["match.rematch"] = new[] { "B / Enter: rematch   Menu: title", "B / Enter: もう一度　メニュー: タイトルへ" },
            ["match.here"] = new[] { "HERE!", "こっち！" },
            ["match.assistBy"] = new[] { "assist {0}", "アシスト {0}" },
            ["match.final"] = new[] { "FINAL", "試合終了" },
            ["match.fouls"] = new[] { "FOULS", "ファウル" },
            ["match.shot"] = new[] { "SHOT", "ショット" },
            ["match.pts"] = new[] { "PTS", "得点" },
            ["match.reb"] = new[] { "REB", "リバウンド" },
            ["match.ast"] = new[] { "AST", "アシスト" },
            ["match.mvp"] = new[] { "MVP", "MVP（最優秀選手）" },
            ["match.quarter"] = new[] { "Q{0}", "第{0}Q" },
            ["match.ot"] = new[] { "OT", "延長" },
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
            ["assist.god"] = new[] { "ZONE", "ゾーン" },

            // Main menu
            ["menu.play"] = new[] { "PLAY", "プレイ" },
            ["menu.challenge"] = new[] { "60s CHALLENGE", "60秒チャレンジ" },
            ["menu.musicOn"] = new[] { "MUSIC: ON", "音楽: オン" },
            ["menu.musicOff"] = new[] { "MUSIC: OFF", "音楽: オフ" },
            ["menu.best"] = new[] { "BEST SCORE: {0}", "ベストスコア: {0}" },
            ["menu.quit"] = new[] { "QUIT", "終了" },
            ["menu.settings"] = new[] { "SETTINGS", "設定" },
            ["settings.title"] = new[] { "SETTINGS", "設定" },
            ["settings.language"] = new[] { "LANGUAGE: ENGLISH", "言語: 日本語" },
            ["settings.dribbleOn"] = new[] { "AUTO DRIBBLE: ON", "オートドリブル: オン" },
            ["settings.dribbleOff"] = new[] { "AUTO DRIBBLE: OFF", "オートドリブル: オフ" },
            ["menu.hint"] = new[] { "Point at a button and pull the trigger", "ボタンを指してトリガーを引いてね" },
            ["menu.howTo"] = new[] { "HOW TO PLAY", "あそびかた" },

            // Mode select (PLAY)
            ["mode.title"] = new[] { "SELECT MODE", "モードをえらぶ" },
            ["mode.practice"] = new[] { "PRACTICE", "練習" },
            ["mode.practiceSub"] = new[] { "Free shooting, no timer", "時間制限なしで自由にシュート" },
            ["mode.challengeSub"] = new[] { "Score as much as you can in 60 s", "60秒でハイスコアをめざせ" },
            ["mode.vsBots"] = new[] { "vs AI bots", "AIボットと対戦" },
            ["mode.soon"] = new[] { "COMING SOON", "近日登場" },
            ["mode.difficulty"] = new[] { "BOTS: {0}", "ボット: {0}" },
            ["difficulty.easy"] = new[] { "EASY", "かんたん" },
            ["difficulty.normal"] = new[] { "NORMAL", "ふつう" },
            ["difficulty.hard"] = new[] { "HARD", "むずかしい" },

            // HOW TO PLAY panel (title screen)
            ["howto.title"] = new[] { "HOW TO PLAY", "あそびかた" },
            ["howto.back"] = new[] { "BACK", "もどる" },
            ["howto.controls"] = new[]
            {
                "<b><color=#FFD54A>CONTROLS</color></b>\n" +
                "<b>GRIP</b> near a ball: grab it\n" +
                "Swing toward the hoop, let go of <b>GRIP</b>: shoot\n" +
                "<b>TRIGGER</b> (empty hand): the ball comes to you\n" +
                "<b>Left stick</b>: walk    <b>Right stick</b>: turn\n" +
                "<b>B</b> or <b>X</b>: start the 60s challenge\n" +
                "<b>A</b>: jump (hold 1 s: reset the ball rack)\n" +
                "<b>X</b> in a match: pass to the teammate you look at\n" +
                "  (empty hands: call for the ball, HERE!)\n" +
                "<b>Right stick click</b>: <color=#FF7A3A>ZONE</color> when the meter on your\n" +
                "  left wrist is full: the ball is on fire and every shot\n" +
                "  is perfect until the ZONE music ends (Practice: press again to stop)\n" +
                "<b>Left stick click</b>: English / Japanese (or SETTINGS on the title screen)\n" +
                "<b>Menu</b>: back to this screen (hold 1 s: height)",

                "<b><color=#FFD54A>操作</color></b>\n" +
                "ボールの近くで<b>グリップ</b>: つかむ\n" +
                "ゴールに向かって振って<b>グリップ</b>を離す: シュート\n" +
                "<b>トリガー</b> (手が空いてる時): ボールが手元に来る\n" +
                "<b>左スティック</b>: 移動　<b>右スティック</b>: 向きを変える\n" +
                "<b>B</b> か <b>X</b>: 60秒チャレンジ開始\n" +
                "<b>A</b>: ジャンプ (1秒長押し: ボールラックをリセット)\n" +
                "<b>X</b> (試合中): 見ている味方にパス\n" +
                "  (手が空いてる時: 「こっち！」とボールを呼ぶ)\n" +
                "<b>右スティック押し込み</b>: 左手首のメーターが満タンで<color=#FF7A3A>ゾーン</color>\n" +
                "  ボールが燃えて、ゾーンBGMが終わるまで全部のシュートが入る (練習: もう一度押すと終了)\n" +
                "<b>左スティック押し込み</b>: English / 日本語 (タイトルの「設定」でも変更できます)\n" +
                "<b>メニュー</b>: この画面に戻る (1秒長押し: 身長合わせ)"
            },
            ["howto.scoring"] = new[]
            {
                "<b><color=#FFD54A>SCORING</color></b>\n" +
                "Inside the 3-point line: <b>2</b>   Behind it / corners: <b>3</b>\n" +
                "3 in a row: <color=#FF7A3A>ON FIRE x2</color>   6 in a row: <color=#FF7A3A>x3</color>\n" +
                "Every 5th ball: gold <color=#FFD54A>MONEY BALL</color>, double points\n" +
                "Shot clock: 24 s while you hold the ball\n" +
                "<color=#FF7A3A>ZONE</color>: charges in 60 s, each basket -10 s\n" +
                "<b><color=#FFD54A>MODES</color></b> (PLAY)\n" +
                "<b>PRACTICE</b>: free play, no timer\n" +
                "<b>60s CHALLENGE</b>: 3 in a row = +5 s\n" +
                "  last 20 s the hoop moves · shot clock -2 s\n" +
                "  in the air at the buzzer still counts!\n" +
                "Grades S 60+  A 40+  B 20+ · best score saved",

                "<b><color=#FFD54A>得点</color></b>\n" +
                "3ポイントラインの内側: <b>2点</b>　外側・コーナー: <b>3点</b>\n" +
                "3連続: <color=#FF7A3A>ファイヤー x2</color>　6連続: <color=#FF7A3A>x3</color>\n" +
                "5個に1個は金色の<color=#FFD54A>マネーボール</color>: 得点2倍\n" +
                "ショットクロック: ボールを持てるのは24秒まで\n" +
                "<color=#FF7A3A>ゾーン</color>: 60秒でたまる、ゴールごとに-10秒\n" +
                "<b><color=#FFD54A>モード</color></b> (プレイ)\n" +
                "<b>練習</b>: 時間制限なし\n" +
                "<b>60秒チャレンジ</b>: 3連続で+5秒\n" +
                "  残り20秒でゴールが動く・ショットクロック違反は-2秒\n" +
                "  ブザーの時に空中のシュートも入ればOK！\n" +
                "ランク S 60+  A 40+  B 20+・ベストスコアを保存"
            },

            // First launch of Quick Play
            ["tips.firstLaunch"] = new[]
            {
                "<b>GRIP</b> to grab  ·  Swing and let go to shoot  ·  <b>TRIGGER</b> calls the ball back",
                "<b>グリップ</b>でつかむ ・ 振って離してシュート ・ <b>トリガー</b>でボールを呼ぶ"
            },

            // How To Play board
            ["help"] = new[]
            {
                "<b><color=#FFD54A>HOW TO PLAY</color></b>\n" +
                "GRIP: grab a ball, swing toward the hoop, let go\n" +
                "TRIGGER (empty hand): a ball comes to your hand\n" +
                "Left stick: walk   Right stick left/right: turn\n" +
                "R-stick click / Tab: <color=#FF7A3A>ZONE</color> when charged (fire ball, perfect shots until its music ends)\n" +
                "L-stick click / L: language (Japanese)\n" +
                "Menu button / Esc: main menu   (hold Menu 1s: height)\n" +
                "B or X: start the 60s challenge   A: reset the balls\n" +
                "Score on either hoop. Outside the 3-point arc\n" +
                "or in the corners: 3 points\n" +
                "3 in a row: ON FIRE x2, 6 in a row: x3\n" +
                "<color=#FFD54A>Gold MONEY BALL: double points</color>\n" +
                "Challenge: 3 in a row = +5s, last 20s the hoop moves!\n" +
                "Shot clock 24s while holding (challenge: -2s), buzzer beaters count\n" +
                "Grades: S 60+  A 40+  B 20+",

                "<b><color=#FFD54A>あそびかた</color></b>\n" +
                "グリップ: ボールをつかんで、ゴールに向かって振って離す\n" +
                "トリガー (手が空いてる時): ボールが手元に来る\n" +
                "左スティック: 移動　右スティック左右: 向きを変える\n" +
                "右スティック押し込み / Tab: <color=#FF7A3A>ゾーン</color> (炎のボール、ゾーンBGMが終わるまで必ず入る)\n" +
                "左スティック押し込み / L: 言語 (English)\n" +
                "メニューボタン / Esc: メインメニュー　(1秒長押し: 身長合わせ)\n" +
                "B か X: 60秒チャレンジ開始　A: ボールをリセット\n" +
                "どっちのゴールでもOK。3ポイントラインの外か\n" +
                "コーナーから: 3点\n" +
                "3連続でファイヤー x2、6連続で x3\n" +
                "<color=#FFD54A>金色のマネーボール: 得点2倍</color>\n" +
                "チャレンジ: 3連続で+5秒、残り20秒でゴールが動く！\n" +
                "ショットクロック24秒 (チャレンジは-2秒)、ブザービーターも得点\n" +
                "ランク: S 60+  A 40+  B 20+"
            },
        };
    }
}
