using System.Linq;
using BasketArcade.EditorTools;
using BasketArcade.Game;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasketArcade.Tests.EditMode
{
    public class ZoneShockwaveTests
    {
        [Test]
        public void Emit_SpawnsOneFlatRingOnTheFloor()
        {
            var go = new GameObject("Shockwave Test");
            try
            {
                var shockwave = go.AddComponent<ZoneShockwave>();
                var ring = shockwave.Emit(new Vector3(1f, 1.6f, 2f));
                Assert.AreEqual(1, shockwave.Emitted);
                Assert.AreEqual(1, go.transform.childCount, "one ring");
                Assert.AreEqual(2f, ring.transform.position.z, 1e-4f);
                Assert.Less(ring.transform.position.y, 0.1f, "on the floor, not in the player's eyes");
                Assert.Greater(Vector3.Dot(ring.transform.forward, Vector3.down), 0.99f, "lying flat");
                Assert.IsNull(ring.GetComponent<Collider>(), "visual only");
                Assert.GreaterOrEqual(shockwave.Radius, 25f, "spreads across the arena");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void QuickPlay_HasAShockwaveWiredToTheGame()
        {
            EditorSceneManager.OpenScene(QuickPlaySceneBuilder.ScenePath, OpenSceneMode.Single);
            var shockwave = Object.FindFirstObjectByType<ZoneShockwave>();
            Assert.IsNotNull(shockwave);
            var so = new UnityEditor.SerializedObject(shockwave);
            Assert.IsNotNull(so.FindProperty("m_Game").objectReferenceValue);
            Assert.IsNotNull(so.FindProperty("m_Material").objectReferenceValue);
            var whoomp = so.FindProperty("m_Whoomp").objectReferenceValue as AudioClip;
            Assert.IsNotNull(whoomp);
            Assert.AreEqual("Zone_Activate", whoomp.name, "Ace's activation sound");

            var game = Object.FindFirstObjectByType<QuickPlayGame>();
            var zoneMusic = new UnityEditor.SerializedObject(game).FindProperty("m_ZoneMusic").objectReferenceValue as AudioClip;
            Assert.IsNotNull(zoneMusic);
            Assert.AreEqual("BGM_Zone", zoneMusic.name);
            var zoneSwish = new UnityEditor.SerializedObject(game).FindProperty("m_ZoneSwishClip").objectReferenceValue as AudioClip;
            Assert.IsNotNull(zoneSwish);
            Assert.AreEqual("Zone_Swish", zoneSwish.name);
        }

        [Test]
        public void NormalSwish_IsCutFromAcesNetRecording()
        {
            EditorSceneManager.OpenScene(QuickPlaySceneBuilder.ScenePath, OpenSceneMode.Single);
            var game = Object.FindFirstObjectByType<QuickPlayGame>();
            var swish = new UnityEditor.SerializedObject(game).FindProperty("m_SwishClip").objectReferenceValue as AudioClip;
            Assert.IsNotNull(swish);
            Assert.AreEqual("SFX_Swish_Net", swish.name);
            Assert.That(swish.length, Is.InRange(0.5f, 1.05f));
        }

        [Test]
        public void BackboardHit_IsAcesSlamSound()
        {
            EditorSceneManager.OpenScene(QuickPlaySceneBuilder.ScenePath, OpenSceneMode.Single);
            var game = Object.FindFirstObjectByType<QuickPlayGame>();
            var board = new UnityEditor.SerializedObject(game).FindProperty("m_BoardClip").objectReferenceValue as AudioClip;
            Assert.IsNotNull(board);
            Assert.AreEqual("SFX_Backboard_Slam", board.name);
        }

        static float PeakOf(AudioClip clip)
        {
            Assert.IsTrue(clip.LoadAudioData());
            var data = new float[clip.samples * clip.channels];
            Assert.IsTrue(clip.GetData(data, 0));
            return data.Max(Mathf.Abs);
        }

        [Test]
        public void FloorBounce_IsThreeSingleBouncesFromAcesRecording_AndAudible()
        {
            EditorSceneManager.OpenScene(QuickPlaySceneBuilder.ScenePath, OpenSceneMode.Single);
            var game = Object.FindFirstObjectByType<QuickPlayGame>();
            var clips = new UnityEditor.SerializedObject(game).FindProperty("m_BounceClips");
            Assert.AreEqual(3, clips.arraySize);
            for (var i = 0; i < 3; i++)
            {
                var clip = clips.GetArrayElementAtIndex(i).objectReferenceValue as AudioClip;
                Assert.IsNotNull(clip);
                Assert.AreEqual($"SFX_Bounce_{i + 1}", clip.name);
                Assert.That(clip.length, Is.InRange(0.3f, 0.4f), "one bounce only");
                Assert.Greater(PeakOf(clip), 0.5f, "not silent");
            }
        }

        [Test]
        public void Buzzer_IsAcesBuzzer_Everywhere_AndAudible()
        {
            EditorSceneManager.OpenScene(QuickPlaySceneBuilder.ScenePath, OpenSceneMode.Single);
            var game = Object.FindFirstObjectByType<QuickPlayGame>();
            var buzzer = new UnityEditor.SerializedObject(game).FindProperty("m_BuzzerClip").objectReferenceValue as AudioClip;
            Assert.IsNotNull(buzzer);
            Assert.AreEqual("SFX_Buzzer_Ace", buzzer.name);
            Assert.Greater(PeakOf(buzzer), 0.8f, "raised to about -1 dB");
            var match = Object.FindFirstObjectByType<BasketArcade.Match.MatchDirector>();
            Assert.AreEqual(buzzer, new UnityEditor.SerializedObject(match).FindProperty("m_Buzzer").objectReferenceValue);
        }

        [Test]
        public void NormalSwish_AndClick_AreAudible()
        {
            Assert.Greater(PeakOf(SwishSlicer.Clip()), 0.8f);
            Assert.Greater(PeakOf(SwishSlicer.ClickClip()), 0.5f);
        }

        [Test]
        public void SwishCut_StartsJustBeforeTheLoudestHit_AndIsNormalised()
        {
            const int rate = 1000;
            var data = new float[rate * 3];
            for (var i = 2000; i < 2020; i++)
                data[i] = 0.3f;
            var cut = SwishSlicer.Cut(data, 1, rate);
            Assert.AreEqual(900, cut.Length, "0.9 s");
            var peakAt = System.Array.IndexOf(cut, cut.Max());
            Assert.That(peakAt, Is.InRange(40, 80), "the hit sits right after a short pre-roll");
            Assert.AreEqual(0.9f, cut.Max(), 0.01f);
        }

        [Test]
        public void AudioOnset_SkipsLeadingSilence()
        {
            var samples = new float[44100];
            for (var i = 22050; i < samples.Length; i++)
                samples[i] = 0.5f;
            var clip = AudioClip.Create("Onset", samples.Length, 1, 44100, false);
            clip.SetData(samples, 0);
            Assert.AreEqual(0.49f, QuickPlayGame.AudioOnset(clip), 0.01f);
            Assert.AreEqual(0f, QuickPlayGame.AudioOnset(null));
        }

        [Test]
        public void QuickPlay_HasAMatchDirectorWired()
        {
            EditorSceneManager.OpenScene(QuickPlaySceneBuilder.ScenePath, OpenSceneMode.Single);
            var director = Object.FindFirstObjectByType<BasketArcade.Match.MatchDirector>();
            Assert.IsNotNull(director);
            var so = new UnityEditor.SerializedObject(director);
            foreach (var field in new[] { "m_Game", "m_Pool", "m_HomeHoop", "m_AwayHoop", "m_Origin", "m_Recall" })
                Assert.IsNotNull(so.FindProperty(field).objectReferenceValue, field);
            Assert.AreNotSame(so.FindProperty("m_HomeHoop").objectReferenceValue, so.FindProperty("m_AwayHoop").objectReferenceValue);
            Assert.Greater(so.FindProperty("m_CourtHalf").vector2Value.y, 10f, "full court");
        }

        [Test]
        public void MusicOverride_CrossfadesToTheZoneTrack_AndBack()
        {
            var go = new GameObject("Music Test");
            try
            {
                var music = go.AddComponent<MusicPlayer>();
                var clip = AudioClip.Create("Zone", 4410, 1, 44100, false);
                music.SetOverride(clip, 0.5f);
                Assert.AreSame(clip, music.OverrideClip);
                music.ClearOverride();
                Assert.IsNull(music.OverrideClip);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
