using System.Collections.Generic;
using BasketArcade.EditorTools;
using BasketArcade.Match;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasketArcade.Tests.EditMode
{
    /// <summary>Ace's bot models (rig, toon materials, team colours, faces), their procedural animation and the bots' basketball sense.</summary>
    public sealed class BotTests
    {
        static readonly Vector3 Rim = new Vector3(0f, 3.05f, 12.8f);
        static readonly Vector3 ToCentre = Vector3.back;

        GameObject[] m_PreviousModels;
        GameObject m_PreviousModel;
        System.Func<float> m_PreviousClock;
        float m_Now;
        readonly List<GameObject> m_Made = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            m_PreviousModels = MatchBot.Models;
            m_PreviousModel = MatchBot.Model;
            m_PreviousClock = MatchBot.Clock;
            m_Now = 50f;
            MatchBot.Clock = () => m_Now;
        }

        [TearDown]
        public void TearDown()
        {
            MatchBot.Models = m_PreviousModels;
            MatchBot.Model = m_PreviousModel;
            MatchBot.Clock = m_PreviousClock;
            foreach (var go in m_Made)
                if (go != null) Object.DestroyImmediate(go);
            m_Made.Clear();
        }

        MatchBot ModelBot(Team team, int number, Color colour)
        {
            MatchBot.Models = BotModelSetup.Ensure();
            Assert.AreEqual(3, MatchBot.Models.Length, "Player_Bot_A/B/C prefabs");
            var bot = MatchBot.Create(null, team, number, new PlayerStats { team = team }, colour, null);
            m_Made.Add(bot.gameObject);
            return bot;
        }

        void Step(MatchBot bot, int frames)
        {
            const float dt = 1f / 60f;
            for (var i = 0; i < frames; i++)
            {
                m_Now += dt;
                bot.Move(dt, Vector3.zero);
                bot.Poser.Pose(dt);
            }
        }

        // ---------- The models ----------

        [Test]
        public void Prefabs_AreHumanoid_WithEveryBoneOfTheRig()
        {
            var prefabs = BotModelSetup.Ensure();
            Assert.AreEqual(3, prefabs.Length);
            foreach (var prefab in prefabs)
            {
                var animator = prefab.GetComponent<Animator>();
                Assert.IsNotNull(animator, prefab.name);
                Assert.IsNotNull(animator.avatar, prefab.name);
                Assert.IsTrue(animator.avatar.isHuman, prefab.name + " imports as Humanoid");
                foreach (var bone in BotModelSetup.Bones)
                    Assert.IsNotNull(BotPoser.FindBone(prefab.transform, bone, animator), $"{prefab.name}: {bone}");
                var size = new Bounds();
                var first = true;
                foreach (var r in prefab.GetComponentsInChildren<Renderer>())
                {
                    if (first) { size = r.bounds; first = false; } else size.Encapsulate(r.bounds);
                }
                Assert.That(size.size.y, Is.InRange(1.8f, 2.1f), prefab.name + " is about 1.95 m tall");
                foreach (var foot in new[] { "Foot.L", "Foot.R" })
                    Assert.That(BotPoser.FindBone(prefab.transform, foot, animator).position.y, Is.InRange(0f, 0.2f), prefab.name + " stands on the floor");
            }
        }

        [Test]
        public void Materials_AreToon_BodyUsesTheTintMask_FacesAreSet()
        {
            foreach (var prefab in BotModelSetup.Ensure())
            {
                var body = 0;
                foreach (var r in prefab.GetComponentsInChildren<Renderer>())
                {
                    foreach (var m in r.sharedMaterials)
                    {
                        Assert.IsNotNull(m, prefab.name);
                        Assert.AreEqual(BotModelSetup.ShaderName, m.shader.name, m.name);
                        if (BotLooks.UsesTintMask(m))
                        {
                            body++;
                            Assert.IsNotNull(m.GetTexture("_TintMask"), m.name);
                            Assert.IsNotNull(m.GetTexture("_BaseMap"), m.name);
                        }
                    }
                }
                Assert.AreEqual(1, body, prefab.name + ": one jersey material");
                var looks = prefab.GetComponent<BotLooks>();
                Assert.IsNotNull(looks, prefab.name);
                Assert.AreEqual(4, looks.Faces.Length);
                foreach (var face in looks.Faces)
                    Assert.IsNotNull(face, prefab.name + " faces");
            }
            var mask = (TextureImporter)AssetImporter.GetAtPath(BotModelSetup.Folder + "/Textures/body_tintmask.png");
            Assert.IsFalse(mask.sRGBTexture, "the tint mask is data");
        }

        [Test]
        public void Bots_WearTheTeamColour_AndTheModelsAreMixed()
        {
            var red = new Color(0.9f, 0.2f, 0.1f);
            var blue = new Color(0.1f, 0.3f, 0.9f);
            var a = ModelBot(Team.Home, 2, red);
            var b = ModelBot(Team.Home, 5, red);
            var c = ModelBot(Team.Home, 8, red);
            var away = ModelBot(Team.Away, 3, blue);
            Assert.AreEqual(3, new HashSet<int> { a.Variant, b.Variant, c.Variant }.Count, "a team has A, B and C");

            Material Jersey(MatchBot bot)
            {
                foreach (var r in bot.GetComponentsInChildren<Renderer>())
                    foreach (var m in r.sharedMaterials)
                        if (BotLooks.UsesTintMask(m)) return m;
                return null;
            }
            Assert.Less(((Vector4)red - (Vector4)Jersey(a).GetColor("_TeamColor")).magnitude, 1e-3f);
            Assert.Less(((Vector4)blue - (Vector4)Jersey(away).GetColor("_TeamColor")).magnitude, 1e-3f);
            Assert.AreNotEqual(Jersey(a), Jersey(away));
            // The capsule is hidden, the number rides the chest bone.
            Assert.IsFalse(a.transform.Find("Body").GetComponent<Renderer>().enabled);
            var number = System.Array.Find(a.GetComponentsInChildren<TMPro.TextMeshPro>(true), t => t.name == "Number (back)");
            Assert.AreEqual(a.Poser.Chest, number.transform.parent);
            Assert.AreEqual("2", number.text);
        }

        [Test]
        public void VariantFor_MixesEachTeam()
        {
            Assert.AreEqual(3, new HashSet<int> { MatchBot.VariantFor(Team.Home, 2, 3), MatchBot.VariantFor(Team.Home, 5, 3), MatchBot.VariantFor(Team.Home, 8, 3) }.Count);
            Assert.AreEqual(3, new HashSet<int> { MatchBot.VariantFor(Team.Away, 3, 3), MatchBot.VariantFor(Team.Away, 7, 3), MatchBot.VariantFor(Team.Away, 11, 3) }.Count);
            Assert.AreEqual(-1, MatchBot.VariantFor(Team.Home, 2, 0));
        }

        // ---------- Animation ----------

        [Test]
        public void Poser_Contest_HandsGoAboveTheHead()
        {
            var bot = ModelBot(Team.Away, 3, Color.blue);
            Assert.IsNotNull(bot.Poser, "the poser knows Ace's rig");
            bot.Contesting = true;
            Step(bot, 40);
            var head = bot.Poser.HeadBone.position.y;
            Assert.Greater(bot.Poser.HandBone(0).position.y, head + 0.2f);
            Assert.Greater(bot.Poser.HandBone(1).position.y, head + 0.2f);
        }

        [Test]
        public void Poser_IdleHandsHangAtTheSides_FeetOnTheFloor()
        {
            var bot = ModelBot(Team.Home, 2, Color.red);
            Step(bot, 40);
            var shoulder = BotPoser.FindBone(bot.transform, "UpperArm.R").position.y;
            Assert.Less(bot.Poser.HandBone(1).position.y, shoulder - 0.4f, "arms down, not in a T-pose");
            for (var s = 0; s < 2; s++)
                Assert.That(bot.Poser.FootBone(s).position.y, Is.InRange(-0.02f, 0.2f));
        }

        [Test]
        public void Poser_DefensiveStance_IsLowerAndWider()
        {
            var bot = ModelBot(Team.Away, 3, Color.blue);
            Step(bot, 40);
            var hips = BotPoser.FindBone(bot.transform, "Hips").position.y;
            var width = (bot.Poser.FootBone(0).position - bot.Poser.FootBone(1).position).magnitude;
            bot.Defending = true;
            Step(bot, 60);
            Assert.Less(BotPoser.FindBone(bot.transform, "Hips").position.y, hips - 0.08f);
            Assert.Greater((bot.Poser.FootBone(0).position - bot.Poser.FootBone(1).position).magnitude, width + 0.15f);
            Assert.AreEqual(BotLooks.Expression.Focus, bot.Looks.Current);
        }

        [Test]
        public void Poser_Running_FeetTakeTurns()
        {
            var bot = ModelBot(Team.Home, 2, Color.red);
            bot.Target = new Vector3(0f, 0f, 40f);
            bot.LookAt = bot.Target;
            Step(bot, 30);
            var lifted = 0;
            for (var i = 0; i < 40; i++)
            {
                Step(bot, 1);
                var l = bot.Poser.FootBone(0).position.y;
                var r = bot.Poser.FootBone(1).position.y;
                if (Mathf.Abs(l - r) > 0.03f)
                    lifted++;
            }
            Assert.Greater(lifted, 10, "one foot swings while the other is planted");
            Assert.Greater(bot.Position.z, 1f);
        }

        [Test]
        public void Dunk_HangsOnTheRim_HandsOnIt_ThenDrops()
        {
            var bot = ModelBot(Team.Away, 7, Color.blue);
            bot.transform.position = new Vector3(0f, 0f, 12.3f);
            bot.BeginAction(MatchBot.BotAction.Dunk);
            var rimPoint = Rim + ToCentre * 0.24f;
            bot.Hang(rimPoint, 0.5f);
            Step(bot, 10);
            Assert.IsTrue(bot.HangPoint.HasValue);
            Assert.Greater(bot.transform.position.y, 0.3f);
            Assert.Less((bot.Poser.HandBone(1).position - rimPoint).magnitude, 0.45f, "hands on the rim");
            Step(bot, 60);
            Assert.IsFalse(bot.HangPoint.HasValue);
            Assert.Less(bot.transform.position.y, 0.05f);
        }

        [Test]
        public void Celebrate_Grins()
        {
            var bot = ModelBot(Team.Home, 5, Color.red);
            bot.BeginAction(MatchBot.BotAction.Celebrate);
            Step(bot, 5);
            Assert.AreEqual(BotLooks.Expression.Grin, bot.Looks.Current);
            Assert.AreEqual(bot.Looks.Faces[(int)BotLooks.Expression.Grin], bot.Looks.FaceMaterial.GetTexture("_BaseMap"));
        }

        [Test]
        public void TwoBoneIk_ReachesTheTarget_KeepsLengths_BendsTowardThePole()
        {
            var start = new Vector3(0f, 1.5f, 0f);
            var target = new Vector3(0.2f, 1.2f, 0.25f);
            var pole = start + new Vector3(0f, -0.5f, -1f);
            BotPoser.Solve(start, target, pole, 0.3f, 0.28f, out var joint, out var tip);
            Assert.Less((tip - target).magnitude, 1e-3f);
            Assert.AreEqual(0.3f, (joint - start).magnitude, 1e-3f);
            Assert.AreEqual(0.28f, (tip - joint).magnitude, 1e-3f);
            Assert.Less(joint.z, (start.z + target.z) * 0.5f, "the elbow points back, toward the pole");
            // Out of reach: straight toward it.
            BotPoser.Solve(start, start + Vector3.forward * 2f, pole, 0.3f, 0.28f, out joint, out tip);
            Assert.AreEqual(0.58f, (tip - start).magnitude, 1e-3f);
        }

        // ---------- Basketball sense ----------

        [Test]
        public void Spots_AreOutsideTheArc_AndTheHandlersSpotStaysFree()
        {
            for (var s = 0; s < 5; s++)
                Assert.Greater((BotBrain.Spot(s, Rim, ToCentre) - new Vector3(Rim.x, 0f, Rim.z)).magnitude, MatchDirector.ThreePointRadius);
            var handler = BotBrain.Spot(1, Rim, ToCentre);
            var slots = BotBrain.AssignSlots(4, handler, Rim, ToCentre);
            CollectionAssert.DoesNotContain(slots, 1);
            Assert.AreEqual(4, new HashSet<int>(slots).Count, "no two players in one spot");
        }

        [Test]
        public void Finishes_DunkAtTheRim_LayupClose_JumpShotOut()
        {
            Assert.AreEqual(BotBrain.Finish.Dunk, BotBrain.ChooseFinish(1f, 0.8f, false, 0f));
            Assert.AreEqual(BotBrain.Finish.Dunk, BotBrain.ChooseFinish(1f, 0.3f, true, 0.5f), "anyone dunks on a break");
            Assert.AreEqual(BotBrain.Finish.Layup, BotBrain.ChooseFinish(1f, 0.3f, false, 0.5f));
            Assert.AreEqual(BotBrain.Finish.Layup, BotBrain.ChooseFinish(2.5f, 0.9f, false, 0f));
            Assert.AreEqual(BotBrain.Finish.JumpShot, BotBrain.ChooseFinish(6f, 0.9f, true, 0f));
            Assert.Greater(BotBrain.ShotChance(0.5f, 1f, 3f, BotBrain.Finish.Dunk), BotBrain.ShotChance(0.5f, 6f, 3f, BotBrain.Finish.JumpShot));
            Assert.Greater(BotBrain.ShotChance(0.5f, 6f, 3f, BotBrain.Finish.JumpShot), BotBrain.ShotChance(0.5f, 6f, 0.8f, BotBrain.Finish.JumpShot), "a contest hurts");
        }

        [Test]
        public void ShotSelection_OpenInRange_NotContested_UnlessTheClockSaysSo()
        {
            Assert.IsTrue(BotBrain.ShouldShoot(6f, 3f, 0.7f, 0.6f, false), "open in range");
            Assert.IsFalse(BotBrain.ShouldShoot(6f, 3f, 0.7f, 0.1f, false), "gather first");
            Assert.IsFalse(BotBrain.ShouldShoot(6f, 0.7f, 0.7f, 1f, false), "contested: move the ball");
            Assert.IsFalse(BotBrain.ShouldShoot(9f, 3f, 0.3f, 1f, false), "out of range");
            Assert.IsTrue(BotBrain.ShouldShoot(9f, 0.5f, 0.3f, 0.1f, true), "clock running out");
            Assert.Greater(BotBrain.Range(0.9f), BotBrain.Range(0.3f));
        }

        [Test]
        public void DriveAndKick_PassesWhenTheHelpComes()
        {
            Assert.IsTrue(BotBrain.ShouldKickOut(3f, 0.8f, true, 3f));
            Assert.IsFalse(BotBrain.ShouldKickOut(3f, 0.8f, true, 1f), "nobody open");
            Assert.IsFalse(BotBrain.ShouldKickOut(3f, 2.5f, true, 3f), "lane still open: finish");
            Assert.IsFalse(BotBrain.ShouldKickOut(3f, 0.8f, false, 3f), "not driving");
        }

        [Test]
        public void BallProtection_DribblesAwayFromTheDefender()
        {
            Assert.AreEqual(-1, BotBrain.BallSide(Vector3.right, new Vector3(1f, 0f, 0.5f), 1));
            Assert.AreEqual(1, BotBrain.BallSide(Vector3.right, new Vector3(-1f, 0f, 0.5f), -1));
            Assert.AreEqual(-1, BotBrain.BallSide(Vector3.right, new Vector3(0.1f, 0f, 1f), -1), "straight ahead: keep the hand");
        }

        [Test]
        public void Defence_ManBetweenRim_TightOnBall_HelpAndBoxOut()
        {
            var man = new Vector3(3f, 0f, 6f);
            var flatRim = new Vector3(Rim.x, 0f, Rim.z);
            var onBall = BotBrain.GuardSpot(man, Rim, man, true);
            var offBall = BotBrain.GuardSpot(man, Rim, new Vector3(-4f, 0f, 4f), false);
            Assert.Less((onBall - flatRim).magnitude, (man - flatRim).magnitude, "between the man and the rim");
            Assert.Less((onBall - man).magnitude, (offBall - man).magnitude, "tight on the ball, sagging off it");
            Assert.Less((BotBrain.BoxOutSpot(man, Rim) - flatRim).magnitude, (man - flatRim).magnitude);
            Assert.IsTrue(BotBrain.ShouldHelp(3f, 1.8f, 3f));
            Assert.IsFalse(BotBrain.ShouldHelp(3f, 0.6f, 3f), "the man is still in front");
            Assert.IsFalse(BotBrain.ShouldHelp(7f, 1.8f, 3f), "far from the rim");
            Assert.Greater(BotBrain.CloseOutSpeed(5f, 4f), 4f, "sprint");
            Assert.Less(BotBrain.CloseOutSpeed(1f, 4f), 4f, "chop steps");
            Assert.Greater(BotBrain.ReactionTime(0f, 0.5f), BotBrain.ReactionTime(1f, 0.5f), "slower on Easy");
            Assert.IsTrue(BotBrain.GoForRebound(2.8f, -2f, 1f));
            Assert.IsFalse(BotBrain.GoForRebound(4.5f, 3f, 1f), "still going up");
        }

        [Test]
        public void Cuts_ScreensAndBreaks_GoTheRightWay()
        {
            Assert.IsTrue(BotBrain.ShouldCut(0.8f, 1.5f, 0.9f), "backdoor when overplayed");
            Assert.IsFalse(BotBrain.ShouldCut(2.5f, 1.5f, 0.1f));
            var flatRim = new Vector3(Rim.x, 0f, Rim.z);
            Assert.Less((BotBrain.CutSpot(new Vector3(5f, 0f, 6f), Rim, ToCentre) - flatRim).magnitude, 2f);
            var handler = new Vector3(4f, 0f, 5f);
            var defender = new Vector3(3.6f, 0f, 5.6f);
            var screen = BotBrain.ScreenSpot(handler, defender, Rim);
            Assert.Less((screen - defender).magnitude, 0.8f, "right next to the defender");
            Assert.Less(screen.x, defender.x, "on the middle side");
            for (var lane = 0; lane < 3; lane++)
                Assert.Less((BotBrain.FastBreakSpot(lane, Rim, ToCentre) - flatRim).magnitude, 6.5f);
        }
    }
}
