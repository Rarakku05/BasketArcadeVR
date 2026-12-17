using System.Linq;
using BasketArcade.Basketball;
using BasketArcade.Player;
using BasketArcade.UI;
using BasketArcade.XR;
using NUnit.Framework;
using UnityEngine;

namespace BasketArcade.Tests.EditMode
{
    public class GodModeTests
    {
        static readonly Vector3 k_Gravity = new Vector3(0f, -9.81f, 0f);
        static readonly Vector3 k_Centre = new Vector3(0f, 2.40f, 2.615f);

        BasketballThrowSettings m_Settings;

        [SetUp]
        public void SetUp() => m_Settings = ScriptableObject.CreateInstance<BasketballThrowSettings>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(m_Settings);

        /// <summary>Where the ball centre crosses the plane of <paramref name="centre"/> on the way down. dt &lt;= 0 = exact parabola.</summary>
        static bool DescendingCrossing(Vector3 from, Vector3 velocity, Vector3 gravity, float planeY, float dt, out Vector3 crossing)
        {
            crossing = Vector3.zero;
            var step = dt > 0f ? dt : 0.0002f;
            var p = from;
            var v = velocity;
            for (var t = 0f; t < 4f; t += step)
            {
                var previous = p;
                if (dt > 0f)
                {
                    v += gravity * dt;  // semi-implicit Euler, like PhysX
                    p += v * dt;
                }
                else
                {
                    var next = t + step;
                    p = from + velocity * next + 0.5f * next * next * gravity;
                    v = velocity + gravity * next;
                }
                if (previous.y > planeY && p.y <= planeY && v.y < 0f)
                {
                    var k = (previous.y - planeY) / Mathf.Max(1e-6f, previous.y - p.y);
                    crossing = Vector3.Lerp(previous, p, k);
                    return true;
                }
            }
            return false;
        }

        static readonly Vector3[] k_ReleasePoints =
        {
            new Vector3(0.1f, 1.4f, 0.2f),      // the usual spot
            new Vector3(0f, 1.5f, -3.385f),     // 6 m straight back
            new Vector3(-3.5f, 1.3f, -2.2f),    // far left, 6 m away
            new Vector3(4.2f, 1.6f, 1.6f),      // far right, from the side
            new Vector3(0.05f, 1.2f, 2.4f),     // almost under the rim
            new Vector3(0f, 3.0f, 1.0f),        // released above the rim
        };

        [Test]
        public void GodMode_PassesThroughTheHoopCentre_FromEverywhere([Values(0f, 1f / 72f, 1f / 90f)] float dt)
        {
            foreach (var from in k_ReleasePoints)
            {
                Assert.IsTrue(ThrowAssist.TrySolveGodMode(from, _ => k_Centre, k_Gravity, out var v, out _, dt), $"solve from {from}");
                Assert.IsTrue(DescendingCrossing(from, v, k_Gravity, k_Centre.y, dt, out var crossing), $"no descent from {from}");
                var miss = new Vector2(crossing.x - k_Centre.x, crossing.z - k_Centre.z).magnitude;
                Assert.Less(miss, 0.02f, $"from {from}: crossed {miss * 100f:F1} cm from the centre (dt {dt})");
            }
        }

        [Test]
        public void GodMode_ComesDownSteeply()
        {
            foreach (var from in k_ReleasePoints)
            {
                Assert.IsTrue(ThrowAssist.TrySolveGodMode(from, _ => k_Centre, k_Gravity, out var v, out var time));
                var arrival = v + k_Gravity * time;
                var descent = -ThrowAssist.LaunchAngle(arrival, k_Gravity);
                Assert.Greater(descent, 45f, $"from {from}: enters at {descent:F0}°");
            }
        }

        [Test]
        public void GodMode_ReplacesSidewaysAndBackwardsThrows()
        {
            var from = new Vector3(0f, 1.5f, -3.385f); // 6 m away
            foreach (var raw in new[] { new Vector3(3f, 1f, 0f), new Vector3(0f, 2f, -3f), new Vector3(0.5f, 0.6f, 0.3f) })
            {
                var release = ThrowCalculator.Compute(true, raw, Vector3.zero, m_Settings, 1f);
                var god = ThrowCalculator.ApplyGodMode(release, from, _ => k_Centre, k_Gravity, m_Settings);
                Assert.IsTrue(god.wasGodMode, $"raw {raw}");
                Assert.IsTrue(god.wasAssisted);
                Assert.IsTrue(DescendingCrossing(from, god.linearVelocity, k_Gravity, k_Centre.y, 0f, out var crossing));
                Assert.Less(new Vector2(crossing.x - k_Centre.x, crossing.z - k_Centre.z).magnitude, 0.02f);
            }
        }

        [Test]
        public void GodMode_LeavesDropsAndSlowTossesAlone()
        {
            var from = new Vector3(0f, 1.4f, 0.2f);
            var slow = ThrowCalculator.Compute(true, new Vector3(0f, 0.3f, 0.4f), Vector3.zero, m_Settings, 1f);
            var result = ThrowCalculator.ApplyGodMode(slow, from, _ => k_Centre, k_Gravity, m_Settings);
            Assert.IsFalse(result.wasGodMode);
            Assert.AreEqual(slow.linearVelocity, result.linearVelocity);
        }

        [Test]
        public void GodMode_LeadsAMovingHoop()
        {
            var from = new Vector3(0f, 1.4f, -1f);
            // Hoop sliding +X at 1.2 m/s.
            System.Func<float, Vector3> moving = s => k_Centre + Vector3.right * (1.2f * s);
            Assert.IsTrue(ThrowAssist.TrySolveGodMode(from, moving, k_Gravity, out var v, out var time));
            Assert.IsTrue(DescendingCrossing(from, v, k_Gravity, k_Centre.y, 0f, out var crossing));
            var expected = moving(time);
            Assert.Less(new Vector2(crossing.x - expected.x, crossing.z - expected.z).magnitude, 0.02f);
            Assert.Greater(crossing.x, 0.5f, "aimed where the hoop will be");
        }

        [Test]
        public void Zone_IsNamedZoneInBothLanguages()
        {
            Assert.AreEqual("ZONE", Loc.Get(ThrowAssistSetting.LabelKey(ThrowAssistLevel.GodMode), Language.English));
            Assert.AreEqual("ゾーン", Loc.Get(ThrowAssistSetting.LabelKey(ThrowAssistLevel.GodMode), Language.Japanese));
        }
    }

    public class ZoneSkillTests
    {
        [Test]
        public void Zone_StartsPartChargedAndChargesOverTime()
        {
            var zone = new BasketArcade.Game.ZoneSkill();
            Assert.AreEqual(BasketArcade.Game.ZoneSkill.State.Charging, zone.Current);
            Assert.AreEqual(30f, zone.Remaining, 1e-4f);
            Assert.AreEqual(0.5f, zone.Charge, 1e-4f);
            Assert.IsFalse(zone.Activate(), "not ready yet");
            Assert.IsFalse(zone.Tick(29f));
            Assert.IsTrue(zone.Tick(1f), "READY on the step it fills");
            Assert.IsTrue(zone.IsReady);
            Assert.AreEqual(1f, zone.Charge);
            Assert.IsFalse(zone.Tick(5f), "no second READY");
        }

        [Test]
        public void Zone_BasketsCutTheCooldown()
        {
            var zone = new BasketArcade.Game.ZoneSkill(60f);
            for (var i = 0; i < 5; i++)
                Assert.IsFalse(zone.OnBasket());
            Assert.AreEqual(10f, zone.Remaining, 1e-4f);
            Assert.IsTrue(zone.OnBasket(), "the 6th basket fills it");
            Assert.IsTrue(zone.IsReady);
        }

        [Test]
        public void Zone_StaysOnUntilTheGameEnds_ThenTheFullCooldown()
        {
            var zone = new BasketArcade.Game.ZoneSkill(0f);
            Assert.IsTrue(zone.IsReady);
            Assert.IsTrue(zone.Activate());
            Assert.IsTrue(zone.IsActive);
            Assert.IsFalse(zone.Activate(), "already on");
            Assert.IsFalse(zone.Tick(100f), "time does not run while ZONE is on");
            Assert.IsFalse(zone.OnBasket(), "baskets do not charge it while on");
            Assert.IsTrue(zone.IsActive, "stays on (ball on fire) until the game ends");
            zone.Consume();
            Assert.AreEqual(BasketArcade.Game.ZoneSkill.State.Charging, zone.Current);
            Assert.AreEqual(60f, zone.Remaining, 1e-4f, "about a minute");
            Assert.AreEqual(0f, zone.Charge, 1e-4f);
        }

        [Test]
        public void Zone_EndsWhenItsMusicEnds_AndTheMeterDrains()
        {
            var zone = new BasketArcade.Game.ZoneSkill(0f);
            Assert.IsTrue(zone.Activate(68.7f));
            Assert.AreEqual(1f, zone.Charge, 1e-4f, "full at the start");
            Assert.IsFalse(zone.TickActive(30f));
            Assert.AreEqual(38.7f, zone.ActiveRemaining, 1e-3f);
            Assert.AreEqual(38.7f / 68.7f, zone.Charge, 1e-3f, "the wrist meter drains");
            Assert.IsTrue(zone.TickActive(40f), "the music is over");
            Assert.IsTrue(zone.IsActive, "the game then calls Consume (EndZone)");
            Assert.IsFalse(zone.TickActive(1f), "only reports the end once");
            zone.Consume();
            Assert.AreEqual(60f, zone.Remaining, 1e-4f, "full cooldown");
            Assert.AreEqual(0f, zone.ActiveRemaining);
        }

        [Test]
        public void Zone_LastsExactlyTheLengthOfTheZoneMusic()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(BasketArcade.EditorTools.QuickPlaySceneBuilder.ScenePath);
            var game = Object.FindFirstObjectByType<BasketArcade.Game.QuickPlayGame>();
            var music = new UnityEditor.SerializedObject(game).FindProperty("m_ZoneMusic").objectReferenceValue as AudioClip;
            Assert.IsNotNull(music);
            Assert.AreEqual(music.length, game.ZoneDuration, 1e-4f);
            Assert.Greater(game.ZoneDuration, 30f);
        }
    }

    public class LocomotionTests
    {
        static readonly Rect k_Room = Rect.MinMaxRect(-4.65f, -2.65f, 4.65f, 2.2f);
        static readonly Rect[] k_Rack = { Rect.MinMaxRect(-0.95f, 0.15f, 0.95f, 0.85f) };

        [Test]
        public void Deadzone_IgnoresDriftAndRescales()
        {
            Assert.AreEqual(Vector2.zero, LocomotionMath.ApplyDeadzone(new Vector2(0.1f, 0.05f), 0.15f));
            Assert.That(LocomotionMath.ApplyDeadzone(Vector2.up, 0.15f).magnitude, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(LocomotionMath.ApplyDeadzone(Vector2.up * 0.575f, 0.15f).magnitude, Is.EqualTo(0.5f).Within(1e-3f));
        }

        [Test]
        public void StickForward_FollowsWhereTheHeadLooks()
        {
            var straight = LocomotionMath.HeadRelative(Vector2.up, 0f);
            Assert.That(Vector2.Distance(straight, new Vector2(0f, 1f)), Is.LessThan(1e-4f));
            var lookingRight = LocomotionMath.HeadRelative(Vector2.up, 90f);
            Assert.That(Vector2.Distance(lookingRight, new Vector2(1f, 0f)), Is.LessThan(1e-4f));
            var strafeRight = LocomotionMath.HeadRelative(Vector2.right, 0f);
            Assert.That(Vector2.Distance(strafeRight, new Vector2(1f, 0f)), Is.LessThan(1e-4f));
        }

        [Test]
        public void Walls_StopThePlayer_AndSlideAlong()
        {
            var to = LocomotionMath.Constrain(new Vector2(4.6f, 0f), new Vector2(0.2f, -0.1f), k_Room, k_Rack);
            Assert.AreEqual(4.65f, to.x, 1e-4f);
            Assert.AreEqual(-0.1f, to.y, 1e-4f, "slides along the wall");

            var back = LocomotionMath.Constrain(new Vector2(0f, -2.6f), new Vector2(0f, -0.3f), k_Room, k_Rack);
            Assert.AreEqual(-2.65f, back.y, 1e-4f);
        }

        [Test]
        public void CannotWalkUnderTheHoopOrThroughTheRack()
        {
            var hoop = LocomotionMath.Constrain(new Vector2(2f, 2.1f), new Vector2(0f, 0.5f), k_Room, k_Rack);
            Assert.LessOrEqual(hoop.y, 2.2f + 1e-4f);

            var rack = LocomotionMath.Constrain(new Vector2(0f, 0.1f), new Vector2(0f, 0.2f), k_Room, k_Rack);
            Assert.IsFalse(k_Rack[0].Contains(rack), $"walked into the rack: {rack}");

            var slide = LocomotionMath.Constrain(new Vector2(-0.5f, 0.1f), new Vector2(0.3f, 0.2f), k_Room, k_Rack);
            Assert.AreEqual(-0.2f, slide.x, 1e-4f, "slides sideways along the rack");
            Assert.AreEqual(0.1f, slide.y, 1e-4f);
        }

        [Test]
        public void LeaningIntoTheRack_IsNotPushedOut()
        {
            var inside = new Vector2(0f, 0.3f);
            var to = LocomotionMath.Constrain(inside, Vector2.zero, k_Room, k_Rack);
            Assert.AreEqual(inside, to);
        }

        [Test]
        public void ThreePointLine_IsReachable()
        {
            // The 3-point line is 3.5 m from the rim centre (z 2.615): z -0.885 straight back is inside the room.
            var p = new Vector2(0f, 0f);
            for (var i = 0; i < 200; i++)
                p = LocomotionMath.Constrain(p, new Vector2(0f, -0.02f), k_Room, k_Rack);
            Assert.Less(p.y, 2.615f - 3.5f - 1f);
        }

        [Test]
        public void SnapTurn_OncePerFlick_HorizontalOnly()
        {
            var armed = true;
            Assert.AreEqual(1, LocomotionMath.SnapTurn(new Vector2(0.9f, 0f), 0.75f, ref armed));
            Assert.AreEqual(0, LocomotionMath.SnapTurn(new Vector2(0.95f, 0f), 0.75f, ref armed), "held: no repeat");
            Assert.AreEqual(0, LocomotionMath.SnapTurn(new Vector2(0.1f, 0f), 0.75f, ref armed));
            Assert.AreEqual(-1, LocomotionMath.SnapTurn(new Vector2(-0.9f, 0.1f), 0.75f, ref armed));
            LocomotionMath.SnapTurn(Vector2.zero, 0.75f, ref armed);
            Assert.AreEqual(0, LocomotionMath.SnapTurn(new Vector2(0.3f, 0.95f), 0.75f, ref armed), "up is throw sensitivity");
            Assert.AreEqual(0, LocomotionMath.SnapTurn(new Vector2(0.8f, 0.8f), 0.75f, ref armed), "diagonal does nothing");
        }
    }

    public class LanguageTests
    {
        [Test]
        public void EveryText_HasEnglishAndJapanese()
        {
            foreach (var key in Loc.Keys)
            {
                var en = Loc.Get(key, Language.English);
                var ja = Loc.Get(key, Language.Japanese);
                Assert.IsFalse(string.IsNullOrEmpty(en), key);
                Assert.IsFalse(string.IsNullOrEmpty(ja), key);
                Assert.AreNotEqual(en, ja, $"{key} is not translated");
                Assert.IsTrue(ja.Any(c => c >= 0x3040 && c <= 0x9FFF), $"{key} has no Japanese characters");
                Assert.IsFalse(en.Any(c => c >= 0x3040 && c <= 0x9FFF), $"{key}: English text has Japanese characters (no glyphs in the default font)");
            }
        }

        [Test]
        public void KeyTexts_AreTranslated()
        {
            Assert.AreEqual("ボールをつかめ！", Loc.Get("msg.grab", Language.Japanese));
            Assert.AreEqual("スタート！", Loc.Get("msg.go", Language.Japanese));
            Assert.AreEqual("タイムアップ！", Loc.Get("msg.timeUp", Language.Japanese));
            Assert.AreEqual("新記録！", Loc.Get("msg.newBest", Language.Japanese));
            Assert.AreEqual("ゴールが動くぞ！", Loc.Get("msg.hoopMoving", Language.Japanese));
            Assert.AreEqual("かんたん", Loc.Get("assist.easy", Language.Japanese));
            Assert.AreEqual("GRAB A BALL!", Loc.Get("msg.grab", Language.English));
            Assert.AreEqual("missing.key", Loc.Get("missing.key", Language.Japanese));
        }

        [Test]
        public void FormattedTexts_KeepTheirNumbers()
        {
            Assert.AreEqual("ON FIRE x3!", string.Format(Loc.Get("msg.onFire", Language.English), 3));
            Assert.AreEqual("ファイヤー！ x3", string.Format(Loc.Get("msg.onFire", Language.Japanese), 3));
            Assert.AreEqual("ランク S", string.Format(Loc.Get("msg.grade", Language.Japanese), "S"));
        }

        [Test]
        public void JapaneseFont_IsNotoInTheProject_AndHasEveryGlyph()
        {
            var font = Resources.Load<TMPro.TMP_FontAsset>(JapaneseFont.ResourcePath);
            Assert.IsNotNull(font, "Resources/Fonts/JapaneseFont is missing");
            Assert.AreEqual("NotoSansJP-Bold", font.sourceFontFile != null ? font.sourceFontFile.name : null);
            Assert.AreEqual(TMPro.AtlasPopulationMode.Dynamic, font.atlasPopulationMode);
            foreach (var key in Loc.Keys)
            {
                var text = Loc.Get(key, Language.Japanese).Replace("\n", "").Replace("{0}", "");
                text = System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", "");
                Assert.IsTrue(font.HasCharacters(text, out var missing, true, true),
                    $"{key}: missing glyphs {string.Join(" ", System.Linq.Enumerable.Select(missing ?? new uint[0], c => char.ConvertFromUtf32((int)c)))}");
            }
        }
    }
}
