using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasketArcade.EditorTools
{
    /// <summary>
    /// The crowd countdown: one voiced WAV per number (Audio/SFX/CrowdCountdown/Count_10 .. Count_01), each starting
    /// on the word, so the arena plays Count_N on the second the clock shows N. Also holds the WAV writer the other
    /// audio cutters use.
    /// </summary>
    public static class CrowdCountdownSlicer
    {
        public const string Folder = "Assets/_Project/Audio/SFX/CrowdCountdown";

        public static string ClipPath(int number) => $"{Folder}/Count_{number:00}.wav";

        /// <summary>The clips ONE .. TEN (index 0 = ONE), or an empty array when they are not there.</summary>
        public static Object[] Clips()
        {
            var clips = Enumerable.Range(1, 10).Select(n => AssetDatabase.LoadAssetAtPath<AudioClip>(ClipPath(n))).ToArray();
            return clips.All(c => c != null) ? clips.Cast<Object>().ToArray() : new Object[0];
        }

        public static void WriteWav(string path, float[] samples, int channels, int frequency)
        {
            using (var stream = new FileStream(path, FileMode.Create))
            using (var writer = new BinaryWriter(stream))
            {
                var bytes = samples.Length * 2;
                writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + bytes);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)channels);
                writer.Write(frequency);
                writer.Write(frequency * channels * 2);
                writer.Write((short)(channels * 2));
                writer.Write((short)16);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                writer.Write(bytes);
                foreach (var s in samples)
                    writer.Write((short)Mathf.Clamp(Mathf.RoundToInt(s * 32767f), short.MinValue, short.MaxValue));
            }
        }
    }
}
