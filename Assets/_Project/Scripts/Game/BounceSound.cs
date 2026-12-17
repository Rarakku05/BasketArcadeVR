using UnityEngine;

namespace BasketArcade.Game
{
    /// <summary>
    /// One ball-on-court bounce: a random pick of the single bounces cut from Ace's dribble recording, ±5% pitch so
    /// repeats don't sound identical, at the bounce point. Used by floor hits, auto dribbles and jump landings.
    /// </summary>
    public static class BounceSound
    {
        /// <summary>The clip to play: a random one of <paramref name="clips"/>, else <paramref name="fallback"/>.</summary>
        public static AudioClip Pick(AudioClip[] clips, AudioClip fallback)
        {
            if (clips == null || clips.Length == 0)
                return fallback;
            var clip = clips[Random.Range(0, clips.Length)];
            return clip != null ? clip : fallback;
        }

        public static void Play(AudioClip[] clips, AudioClip fallback, Vector3 position, float volume, float spatial = 0.8f)
        {
            var clip = Pick(clips, fallback);
            if (clip == null || volume <= 0f)
                return;
            var go = new GameObject("Bounce Sound");
            go.transform.position = position;
            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.volume = Mathf.Clamp01(volume);
            source.pitch = Random.Range(0.95f, 1.05f);
            source.spatialBlend = spatial;
            source.minDistance = 3f;
            source.playOnAwake = false;
            source.Play();
            Object.Destroy(go, clip.length / source.pitch + 0.1f);
        }
    }
}
