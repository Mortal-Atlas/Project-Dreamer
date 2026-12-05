using System;

namespace DreamMachine.Audio
{
    /// <summary>
    /// Public-domain melodies sung by our own voice, not a recording.
    /// Song 31 is New Year: the traditional tune Auld Lang Syne (public domain).
    /// Other holiday ids stay silent until a melody is written for them.
    /// </summary>
    public static class HolidayMelody
    {
        public const int NewYear = 31;
        const float Eighth = 0.22f;

        // "Should auld acquaintance be forgot..." in C. Durations are eighth notes.
        static readonly byte[] Midi =
        {
            72, 72, 65, 67, 69, 69, 67,
            65, 65, 67, 69, 67, 65,
            72, 72, 74, 76, 77, 77, 76,
            74, 74, 76, 77, 76, 74, 72
        };
        static readonly byte[] Eighths =
        {
            2, 2, 2, 2, 2, 2, 4,
            2, 2, 2, 2, 2, 4,
            2, 2, 2, 2, 2, 2, 4,
            2, 2, 2, 2, 2, 2, 4
        };

        public static bool Apply(int songId, double seconds, ref VoiceParams voice)
        {
            if (!TryPitch(songId, seconds, out float hz)) return false;
            voice.PitchHz = hz;
            voice.Glottal = 0.9f;
            voice.Oscillator = 0.8f;
            voice.Noise = 0.03f;
            voice.Loudness = 0.9f;
            voice.Tenseness = 0.72f;
            voice.Wave = 0;
            if (voice.Jaw < 0.72f) voice.Jaw = 0.72f;
            if (voice.LipOpening < 0.62f) voice.LipOpening = 0.62f;
            if (voice.TongueDiameter < 0.62f) voice.TongueDiameter = 0.62f;
            voice.TonguePosition = 0.42f;
            voice.Velum = 0.02f;
            return true;
        }

        public static bool TryPitch(int songId, double seconds, out float hz)
        {
            hz = 0f;
            if (songId != NewYear) return false;
            float loop = 0f;
            for (int i = 0; i < Eighths.Length; i++) loop += Eighths[i] * Eighth;
            if (loop <= 0f) return false;
            double t = seconds;
            if (t < 0d) t = 0d;
            t %= loop;
            float at = 0f;
            for (int i = 0; i < Midi.Length; i++)
            {
                float dur = Eighths[i] * Eighth;
                if (t < at + dur)
                {
                    hz = 440f * MathF.Pow(2f, (Midi[i] - 69) / 12f);
                    return true;
                }
                at += dur;
            }
            hz = 440f * MathF.Pow(2f, (Midi[0] - 69) / 12f);
            return true;
        }
    }
}
