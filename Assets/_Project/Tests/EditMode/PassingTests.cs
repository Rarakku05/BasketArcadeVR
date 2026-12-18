using System.Collections.Generic;
using BasketArcade.Match;
using BasketArcade.UI;
using NUnit.Framework;
using UnityEngine;

namespace BasketArcade.Tests.EditMode
{
    public class PassingTests
    {
        static readonly Vector3 k_Player = new Vector3(0f, 0f, 2f);

        [Test]
        public void ThrowWithin25Degrees_IsHelpedToThatTeammate_ButNotWider()
        {
            var mates = new List<Vector3> { new Vector3(5f, 0f, 2f), new Vector3(-4f, 0f, 6f) };
            // 20° off the first teammate: helped to them.
            var dir = Quaternion.AngleAxis(20f, Vector3.up) * Vector3.right;
            Assert.AreEqual(0, MatchPassing.PickInCone(k_Player, dir, mates, MatchPassing.AssistCone));
            // 35° off: just a throw.
            dir = Quaternion.AngleAxis(35f, Vector3.up) * Vector3.right;
            Assert.AreEqual(-1, MatchPassing.PickInCone(k_Player, dir, mates, MatchPassing.AssistCone));
            // Straight at the second teammate.
            Assert.AreEqual(1, MatchPassing.PickInCone(k_Player, mates[1] - k_Player, mates, MatchPassing.AssistCone));
        }

        [Test]
        public void PassTargeting_SkipsTeammatesTooCloseOrTooFar_AndPrefersTheNearerInLine()
        {
            var mates = new List<Vector3> { k_Player + Vector3.forward * 0.6f, k_Player + Vector3.forward * 20f };
            Assert.AreEqual(-1, MatchPassing.PickInCone(k_Player, Vector3.forward, mates, MatchPassing.LookCone));
            mates = new List<Vector3> { k_Player + Vector3.forward * 9f, k_Player + Vector3.forward * 4f + Vector3.right * 0.1f };
            Assert.AreEqual(1, MatchPassing.PickInCone(k_Player, Vector3.forward, mates, MatchPassing.LookCone));
        }

        [Test]
        public void PassVelocity_LandsInTheTeammatesHands()
        {
            var from = new Vector3(0f, 1.3f, 0f);
            foreach (var target in new[] { new Vector3(3f, 1.25f, 1f), new Vector3(-8f, 1.25f, 9f), new Vector3(0f, 1.6f, 13f) })
            {
                var v = MatchPassing.Velocity(from, target, Physics.gravity, out var time);
                Assert.That(time, Is.InRange(0.3f, 1.25f));
                // Step the flight like the physics does.
                var p = from;
                const float dt = 1f / 500f;
                for (var t = 0f; t < time - dt * 0.5f; t += dt)
                {
                    v += Physics.gravity * dt;
                    p += v * dt;
                }
                Assert.Less((p - target).magnitude, 0.12f, $"to {target}");
            }
        }

        [Test]
        public void SlowDrops_AreNotPasses()
        {
            Assert.IsFalse(MatchPassing.IsPassSpeed(new Vector3(0.4f, -2f, 0.3f)));
            Assert.IsTrue(MatchPassing.IsPassSpeed(new Vector3(4f, 1f, 0f)));
        }

        [Test]
        public void Lane_IsBlockedOnlyByADefenderInBetween()
        {
            var from = Vector3.zero;
            var to = new Vector3(0f, 0f, 8f);
            Assert.IsTrue(MatchPassing.LaneOpen(from, to, new List<Vector3> { new Vector3(3f, 0f, 4f) }), "off to the side");
            Assert.IsFalse(MatchPassing.LaneOpen(from, to, new List<Vector3> { new Vector3(0.4f, 0f, 4f) }), "in the lane");
            Assert.IsTrue(MatchPassing.LaneOpen(from, to, new List<Vector3> { new Vector3(0f, 0f, -2f) }), "behind the passer");
            Assert.IsTrue(MatchPassing.LaneOpen(from, to, new List<Vector3> { new Vector3(0f, 0f, 10f) }), "behind the receiver");
        }

        [Test]
        public void CallForTheBall_GetsAPass_UnlessBlockedOrALayup()
        {
            Assert.IsTrue(MatchPassing.ShouldPassToCaller(true, 6f, 5f, true));
            Assert.IsFalse(MatchPassing.ShouldPassToCaller(false, 6f, 5f, true), "no call");
            Assert.IsFalse(MatchPassing.ShouldPassToCaller(true, 6f, 5f, false), "defender in the lane");
            Assert.IsFalse(MatchPassing.ShouldPassToCaller(true, 1f, 5f, true), "takes the layup");
            Assert.IsFalse(MatchPassing.ShouldPassToCaller(true, 6f, 0.5f, true), "right next to you");
        }

        [Test]
        public void OpenTeammates_Call_CoveredOnesDont()
        {
            Assert.IsTrue(MatchPassing.IsOpen(3f));
            Assert.IsFalse(MatchPassing.IsOpen(1f));
        }

        [Test]
        public void TheCall_IsHere_InEnglish_AndKocchi_InJapanese()
        {
            Assert.AreEqual("HERE!", Loc.Get("match.here", Language.English));
            Assert.AreEqual("こっち！", Loc.Get("match.here", Language.Japanese));
        }

        [Test]
        public void PassAndCall_AreOnX_AndDontClashWithTheOtherMatchButtons()
        {
            var source = System.IO.File.ReadAllText("Assets/_Project/Scripts/Match/MatchDirector.cs");
            StringAssert.Contains("\"<XRController>{LeftHand}/{PrimaryButton}\"", source);
            // A jump, B rematch, stick clicks ZONE / language, Menu: none of them is X.
            foreach (var other in new[] { "Scripts/XR/PlayerJump.cs", "Scripts/Game/ZoneSkill.cs" })
                StringAssert.DoesNotContain("{LeftHand}/{PrimaryButton}", System.IO.File.ReadAllText("Assets/_Project/" + other));
        }

        [Test]
        public void BotCallLabel_SaysHere_AboveTheHead()
        {
            var bot = MatchBot.Create(null, Team.Home, 7, new PlayerStats(), Color.red, null);
            try
            {
                bot.CallingForBall = true;
                bot.Target = bot.Position;
                bot.Move(0.02f, Vector3.zero);
                var call = System.Array.Find(bot.GetComponentsInChildren<TMPro.TextMeshPro>(true), t => t.name.StartsWith("Call"));
                Assert.IsNotNull(call);
                Assert.IsTrue(call.enabled);
                Assert.Greater(call.transform.position.y, MatchBot.Height);
                bot.CallingForBall = false;
                bot.Move(0.02f, Vector3.zero);
                Assert.IsFalse(call.enabled);
            }
            finally
            {
                Object.DestroyImmediate(bot.gameObject);
            }
        }
    }
}
