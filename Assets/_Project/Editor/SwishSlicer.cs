using System.IO;
using UnityEditor;
using UnityEngine;

namespace BasketArcade.EditorTools
{
    /// <summary>
    /// Cuts the cleanest net swish out of Ace's recording (Audio/SFX/Source/Net_Swish_Full.mp3): the loudest hit, from
    /// just before it to ~0.9 s later, with a fade-out and normalised like the other sounds. Saved as SFX_Swish_Net.wav
    /// and used for every normal basket. Does nothing when the recording is not in the project.
    /// </summary>
    public static class SwishSlicer
    {
        public const string SourcePath = "Assets/_Project/Audio/SFX/Source/Net_Swish_Full.mp3";
        public const string OutputPath = "Assets/_Project/Audio/SFX/SFX_Swish_Net.wav";
        const float PreRoll = 0.05f;
        const float Length = 0.9f;
        const float FadeOut = 0.3f;
        const float Peak = 0.89f; // -1 dB

        public static AudioClip Clip() => AssetDatabase.LoadAssetAtPath<AudioClip>(OutputPath);

        /// <summary>The GUI click (generated for the menus), cut to its first crisp hit.</summary>
        public const string ClickSourcePath = "Assets/_Project/Audio/SFX/Source/UIClick_Full.mp3";
        public const string ClickOutputPath = "Assets/_Project/Audio/SFX/SFX_UIClick_Anime.wav";

        public static AudioClip ClickClip() => AssetDatabase.LoadAssetAtPath<AudioClip>(ClickOutputPath);

        /// <summary>Ace's dribble recording: three single bounces cut from it (start times in seconds).</summary>
        public const string BounceSourcePath = "Assets/_Project/Audio/SFX/Source/Ball_Bounce_Full.mp3";
        public static readonly float[] BounceStarts = { 6.99f, 7.80f, 9.43f };
        public static string BouncePath(int i) => $"Assets/_Project/Audio/SFX/SFX_Bounce_{i + 1}.wav";

        /// <summary>The single court bounces (SFX_Bounce_1..3), or an empty array when they are not there.</summary>
        public static AudioClip[] BounceClips()
        {
            var clips = new System.Collections.Generic.List<AudioClip>();
            for (var i = 0; i < BounceStarts.Length; i++)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(BouncePath(i));
                if (clip != null)
                    clips.Add(clip);
            }
            return clips.ToArray();
        }

        public static void Ensure()
        {
            EnsureFixedCut(SourcePath, OutputPath, 4.97f, 0.9f, 0.7f, 0.2f); // the loud net burst at ~5.05-5.35 s
            EnsureCut(ClickSourcePath, ClickOutputPath, 0.005f, 0.22f, 0.08f);
            EnsureBounces();
            EnsureBuzzer();
            EnsureFixedCut(StartHornSourcePath, StartHornPath, 0f, 2.0f, 1.7f, 0.3f);
        }

        /// <summary>Ace's "Official NBA Horn" for the start of play: the first 2 s, faded out, raised to -1 dB.</summary>
        public const string StartHornSourcePath = "Assets/_Project/Audio/SFX/Source/StartHorn_Full.mp3";
        public const string StartHornPath = "Assets/_Project/Audio/SFX/SFX_StartHorn.wav";
        public static AudioClip StartHornClip() => AssetDatabase.LoadAssetAtPath<AudioClip>(StartHornPath);

        /// <summary>Ace's buzzer (freesound "buzzer sportif"): leading silence trimmed, raised to -1 dB.</summary>
        public const string BuzzerSourcePath = "Assets/_Project/Audio/SFX/Source/Buzzer_Full.mp3";
        public const string BuzzerPath = "Assets/_Project/Audio/SFX/SFX_Buzzer_Ace.wav";
        public static AudioClip BuzzerClip() => AssetDatabase.LoadAssetAtPath<AudioClip>(BuzzerPath);

        static void EnsureBuzzer()
        {
            if (!File.Exists(BuzzerSourcePath) || File.Exists(BuzzerPath))
                return;
            if (!TryRead(BuzzerSourcePath, out var data, out var channels, out var frequency))
                return;
            var start = Mathf.Max(0f, OnsetSeconds(data, channels, frequency, 0.05f) - 0.01f);
            var length = Mathf.Min(2.0f, data.Length / (float)channels / frequency - start);
            CrowdCountdownSlicer.WriteWav(BuzzerPath, CutAt(data, channels, frequency, start, length, length - 0.25f, 0.25f, Peak), channels, frequency);
            AssetDatabase.Refresh();
        }

        /// <summary>First time (s) the level passes <paramref name="threshold"/> of the loudest sample. Public for tests.</summary>
        public static float OnsetSeconds(float[] data, int channels, int frequency, float threshold)
        {
            var max = 0f;
            foreach (var s in data)
                max = Mathf.Max(max, Mathf.Abs(s));
            if (max <= 1e-5f)
                return 0f;
            for (var i = 0; i < data.Length; i++)
                if (Mathf.Abs(data[i]) >= max * threshold)
                    return i / channels / (float)frequency;
            return 0f;
        }

        static void EnsureFixedCut(string source, string output, float start, float length, float fadeStart, float fadeLength)
        {
            if (!File.Exists(source) || File.Exists(output))
                return;
            if (!TryRead(source, out var data, out var channels, out var frequency))
                return;
            CrowdCountdownSlicer.WriteWav(output, CutAt(data, channels, frequency, start, length, fadeStart, fadeLength, Peak), channels, frequency);
            AssetDatabase.Refresh();
        }

        static void EnsureBounces()
        {
            if (!File.Exists(BounceSourcePath) || File.Exists(BouncePath(BounceStarts.Length - 1)))
                return;
            if (!TryRead(BounceSourcePath, out var data, out var channels, out var frequency))
                return;
            for (var i = 0; i < BounceStarts.Length; i++)
            {
                var slice = CutAt(data, channels, frequency, BounceStarts[i], 0.35f, 0.22f, 0.13f, 0.8f);
                CrowdCountdownSlicer.WriteWav(BouncePath(i), slice, channels, frequency);
            }
            AssetDatabase.Refresh();
        }

        static bool TryRead(string path, out float[] data, out int channels, out int frequency)
        {
            data = null;
            channels = frequency = 0;
            if (AssetImporter.GetAtPath(path) is AudioImporter importer)
            {
                var settings = importer.defaultSampleSettings;
                if (settings.loadType != AudioClipLoadType.DecompressOnLoad)
                {
                    settings.loadType = AudioClipLoadType.DecompressOnLoad;
                    importer.defaultSampleSettings = settings;
                    importer.SaveAndReimport();
                }
            }
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null || !clip.LoadAudioData())
                return false;
            channels = clip.channels;
            frequency = clip.frequency;
            data = new float[clip.samples * channels];
            return clip.GetData(data, 0);
        }

        /// <summary>A fixed-time cut: <paramref name="length"/> s from <paramref name="start"/>, faded out, peak-normalised. Public for tests.</summary>
        public static float[] CutAt(float[] data, int channels, int frequency, float start, float length, float fadeStart, float fadeLength, float peak)
        {
            var frames = data.Length / channels;
            var from = Mathf.Clamp(Mathf.RoundToInt(start * frequency), 0, frames);
            var count = Mathf.Min(frames - from, Mathf.RoundToInt(length * frequency));
            var slice = new float[count * channels];
            System.Array.Copy(data, from * channels, slice, 0, slice.Length);
            var max = 0f;
            foreach (var s in slice)
                max = Mathf.Max(max, Mathf.Abs(s));
            var gain = max > 1e-4f ? peak / max : 1f;
            var fadeIn = Mathf.Min(count, Mathf.RoundToInt(0.003f * frequency));
            var fadeFrom = Mathf.RoundToInt(fadeStart * frequency);
            var fadeFrames = Mathf.Max(1, Mathf.RoundToInt(fadeLength * frequency));
            for (var f = 0; f < count; f++)
            {
                var g = gain;
                if (f < fadeIn) g *= f / (float)fadeIn;
                if (f >= fadeFrom) g *= Mathf.Clamp01(1f - (f - fadeFrom) / (float)fadeFrames);
                for (var c = 0; c < channels; c++)
                    slice[f * channels + c] *= g;
            }
            return slice;
        }

        static void EnsureCut(string sourcePath, string outputPath, float preRoll, float length, float fadeOut)
        {
            if (!File.Exists(sourcePath) || File.Exists(outputPath))
                return;
            if (AssetImporter.GetAtPath(sourcePath) is AudioImporter importer)
            {
                var settings = importer.defaultSampleSettings;
                if (settings.loadType != AudioClipLoadType.DecompressOnLoad)
                {
                    settings.loadType = AudioClipLoadType.DecompressOnLoad;
                    importer.defaultSampleSettings = settings;
                    importer.SaveAndReimport();
                }
            }
            var full = AssetDatabase.LoadAssetAtPath<AudioClip>(sourcePath);
            if (full == null || !full.LoadAudioData())
                return;
            var channels = full.channels;
            var data = new float[full.samples * channels];
            if (!full.GetData(data, 0))
                return;
            var slice = Cut(data, channels, full.frequency, preRoll, length, fadeOut);
            CrowdCountdownSlicer.WriteWav(outputPath, slice, channels, full.frequency);
            AssetDatabase.Refresh();
        }

        /// <summary>The loudest 10 ms window's hit, cut, faded and normalised. Public for tests.</summary>
        public static float[] Cut(float[] data, int channels, int frequency) => Cut(data, channels, frequency, PreRoll, Length, FadeOut);

        public static float[] Cut(float[] data, int channels, int frequency, float preRoll, float length, float fadeOutSeconds)
        {
            var frames = data.Length / channels;
            var window = Mathf.Max(1, frequency / 100);
            var bestFrame = 0;
            var bestEnergy = -1f;
            for (var start = 0; start + window <= frames; start += window / 2)
            {
                var energy = 0f;
                for (var f = start; f < start + window; f++)
                {
                    for (var c = 0; c < channels; c++)
                    {
                        var s = data[f * channels + c];
                        energy += s * s;
                    }
                }
                if (energy > bestEnergy)
                {
                    bestEnergy = energy;
                    bestFrame = start;
                }
            }
            var from = Mathf.Max(0, bestFrame - Mathf.RoundToInt(preRoll * frequency));
            var count = Mathf.Min(frames - from, Mathf.RoundToInt(length * frequency));
            var slice = new float[count * channels];
            System.Array.Copy(data, from * channels, slice, 0, slice.Length);

            var max = 0f;
            foreach (var s in slice)
                max = Mathf.Max(max, Mathf.Abs(s));
            var gain = max > 1e-4f ? Peak / max : 1f;
            var fadeIn = Mathf.Min(count, Mathf.RoundToInt(0.005f * frequency));
            var fadeOut = Mathf.Min(count, Mathf.RoundToInt(fadeOutSeconds * frequency));
            for (var f = 0; f < count; f++)
            {
                var g = gain;
                if (f < fadeIn) g *= f / (float)fadeIn;
                if (f >= count - fadeOut) g *= (count - 1 - f) / (float)fadeOut;
                for (var c = 0; c < channels; c++)
                    slice[f * channels + c] *= g;
            }
            return slice;
        }
    }
}
