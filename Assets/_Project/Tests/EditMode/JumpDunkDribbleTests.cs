using BasketArcade.Game;
using BasketArcade.XR;
using NUnit.Framework;
using UnityEngine;

namespace BasketArcade.Tests.EditMode
{
    public class JumpTests
    {
        static (float peak, float airtime) Simulate(JumpArc arc, float dt)
        {
            var offset = 0f;
            var velocity = arc.TakeOffSpeed;
            var peak = 0f;
            var time = 0f;
            while (time < 5f)
            {
                time += dt;
                var landed = arc.Step(ref offset, ref velocity, dt);
                peak = Mathf.Max(peak, offset);
                if (landed)
                    break;
            }
            return (peak, time);
        }

        [Test]
        public void Jump_ReachesAboutOnePointOneMetres_WithAShortHang()
        {
            var arc = JumpArc.Default;
            var (peak, airtime) = Simulate(arc, 1f / 90f);
            Assert.AreEqual(1.1f, peak, 0.04f, "high enough to reach over the rim");
            Assert.That(airtime, Is.InRange(0.75f, 1.05f), "snappy, with a little hang");
            var noHang = arc;
            noHang.hangGravity = 1f;
            Assert.Greater(airtime, Simulate(noHang, 1f / 90f).airtime, "the hang adds air time");
        }

        [Test]
        public void Jump_LandsExactlyOnTheFloor()
        {
            var arc = JumpArc.Default;
            var offset = 0f;
            var velocity = arc.TakeOffSpeed;
            for (var i = 0; i < 1000 && !arc.Step(ref offset, ref velocity, 1f / 72f); i++) { }
            Assert.AreEqual(0f, offset);
            Assert.AreEqual(0f, velocity);
        }
        [Test]
        public void AfterADunk_ThePlayerHangsOnTheRim_ThenDrops()
        {
            var rig = new GameObject("Rig");
            try
            {
                var origin = rig.AddComponent<Unity.XR.CoreUtils.XROrigin>();
                var jump = rig.AddComponent<PlayerJump>();
                var so = new UnityEditor.SerializedObject(jump);
                so.FindProperty("m_Origin").objectReferenceValue = origin;
                so.ApplyModifiedPropertiesWithoutUndo();
                Assert.IsTrue(jump.TryJump());
                for (var i = 0; i < 30; i++)
                    jump.Tick(1f / 90f);
                var height = rig.transform.position.y;
                jump.HangOnRim(0.5f);
                for (var i = 0; i < 40; i++)
                    jump.Tick(1f / 90f);
                Assert.IsTrue(jump.IsHanging);
                Assert.AreEqual(height, rig.transform.position.y, 1e-4f, "hangs where the slam was");
                for (var i = 0; i < 400 && jump.IsAirborne; i++)
                    jump.Tick(1f / 90f);
                Assert.IsFalse(jump.IsAirborne, "drops back to the floor");
                Assert.AreEqual(0f, rig.transform.position.y, 1e-4f);
            }
            finally
            {
                Object.DestroyImmediate(rig);
            }
        }

        [Test]
        public void AnimeStickers_MatchThePlay()
        {
            Assert.AreEqual(QuickPlayVfx.Sticker.Doon, QuickPlayGame.StickerFor(true, false, 2, false));
            Assert.AreEqual(QuickPlayVfx.Sticker.Swish, QuickPlayGame.StickerFor(false, true, 2, false));
            Assert.AreEqual(QuickPlayVfx.Sticker.Boom, QuickPlayGame.StickerFor(false, false, 3, false));
            Assert.AreEqual(QuickPlayVfx.Sticker.Spa, QuickPlayGame.StickerFor(false, false, 2, false));
        }

        [Test]
        public void QuickPlay_UsesEveryAnimeVfxSheet()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(EditorTools.QuickPlaySceneBuilder.ScenePath, UnityEditor.SceneManagement.OpenSceneMode.Single);
            var vfx = Object.FindFirstObjectByType<QuickPlayVfx>();
            var so = new UnityEditor.SerializedObject(vfx);
            foreach (var (field, file) in new[] { ("m_ImpactBurst", "VFX_ImpactBurst"), ("m_SpeedLines", "VFX_SpeedLines"), ("m_FireSheet", "VFX_FireSheet4x4"), ("m_Sparkle", "VFX_Sparkle"), ("m_Onomatopoeia", "VFX_Onomatopoeia") })
            {
                var texture = so.FindProperty(field).objectReferenceValue;
                Assert.IsNotNull(texture, field);
                Assert.AreEqual(file, texture.name);
            }
        }    }

    public class DunkRulesTests
    {
        static readonly Vector3 k_Rim = new Vector3(0f, 3.048f, 12.725f);

        [Test]
        public void HeldBall_PushedDownThroughTheRing_IsASlam()
        {
            var above = k_Rim + new Vector3(0.05f, 0.25f, -0.05f);
            var below = k_Rim + new Vector3(0.05f, 0.02f, -0.05f);
            Assert.IsTrue(DunkRules.IsHeldSlam(above, below, k_Rim, 0.235f));
            Assert.IsFalse(DunkRules.IsHeldSlam(below, above, k_Rim, 0.235f), "going up is not a dunk");
            var wide = new Vector3(0.6f, 0f, 0f);
            Assert.IsFalse(DunkRules.IsHeldSlam(above + wide, below + wide, k_Rim, 0.235f), "beside the rim");
        }

        [Test]
        public void Release_JustAboveTheRing_IsADunk_ButAShotFromAfarIsNot()
        {
            Assert.IsTrue(DunkRules.IsDunkRelease(k_Rim + new Vector3(0f, 0.3f, -0.1f), new Vector3(0f, -2f, 0.5f), k_Rim, 0.235f));
            Assert.IsFalse(DunkRules.IsDunkRelease(k_Rim + new Vector3(0f, 0.3f, -0.1f), new Vector3(0f, 3f, 0.5f), k_Rim, 0.235f), "thrown up");
            Assert.IsFalse(DunkRules.IsDunkRelease(new Vector3(0f, 2f, 8f), new Vector3(0f, -1f, 4f), k_Rim, 0.235f), "a jump shot");
        }
    }

    public class DribbleTests
    {
        [Test]
        public void Dribble_GoesFromTheHandToTheFloorAndBack()
        {
            const float hand = 1.0f, floor = 0f, radius = 0.12f;
            Assert.AreEqual(hand, DribbleMath.Height(0f, hand, floor, radius), 1e-4f);
            Assert.AreEqual(floor + radius, DribbleMath.Height(0.5f, hand, floor, radius), 1e-4f);
            Assert.AreEqual(hand, DribbleMath.Height(1f, hand, floor, radius), 1e-4f);
            for (var p = 0f; p <= 1f; p += 0.01f)
                Assert.GreaterOrEqual(DribbleMath.Height(p, hand, floor, radius), floor + radius - 1e-4f, "never under the floor");
        }

        [Test]
        public void Dribble_RhythmFollowsSpeed_AndOnlyWhenWalkingLow()
        {
            Assert.Less(DribbleMath.Frequency(0.5f), DribbleMath.Frequency(3f));
            Assert.That(DribbleMath.Frequency(10f), Is.LessThanOrEqualTo(2.2f));
            Assert.IsTrue(DribbleMath.ShouldDribble(true, true, 1f, 1.0f, 1.6f));
            Assert.IsFalse(DribbleMath.ShouldDribble(true, true, 0.1f, 1.0f, 1.6f), "standing still");
            Assert.IsFalse(DribbleMath.ShouldDribble(true, true, 1f, 1.5f, 1.6f), "hand raised to shoot");
            Assert.IsFalse(DribbleMath.ShouldDribble(true, false, 1f, 1.0f, 1.6f), "two hands");
            Assert.IsFalse(DribbleMath.ShouldDribble(false, true, 1f, 1.0f, 1.6f), "turned off");
        }

        [Test]
        public void Dribble_LeadsAheadOfTheRun()
        {
            var lead = DribbleMath.Lead(new Vector3(0.3f, 1f, 0f), new Vector3(0f, 0f, 2f), Vector3.right);
            Assert.Greater(lead.z, 0.1f, "ahead");
            Assert.Greater(lead.x, 0.3f, "a little outside");
        }
    }
}
