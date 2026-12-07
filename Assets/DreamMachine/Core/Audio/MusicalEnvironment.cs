using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Util;
using DreamMachine.Wetware;

namespace DreamMachine.Audio
{
    public enum MusicCohortCondition : byte
    {
        A_OrdinaryAmbient = 0,
        B_RepetitiveSimple = 1,
        C_ClassicalStructuredVariation = 2,
        D_TemporallyShuffledClassical = 3,
        E_DiverseGenres = 4,
        F_ActiveParticipationEnsemble = 5
    }

    public readonly struct MusicNoteEvent
    {
        public readonly int MidiNote;
        public readonly float DurationBeats;
        public readonly float Velocity;
        public readonly string Timbre;
        public readonly int VoiceIndex;

        public MusicNoteEvent(int midiNote, float durationBeats, float velocity, string timbre, int voiceIndex = 0)
        {
            MidiNote = midiNote;
            DurationBeats = durationBeats;
            Velocity = velocity;
            Timbre = timbre ?? "piano";
            VoiceIndex = voiceIndex;
        }
    }

    public sealed class MusicalScore
    {
        public string WorkId = "";
        public string Composer = "";
        public string Title = "";
        public string CompositionRights = "Public Domain";
        public string RecordingRights = "Local Symbolic Synthesis (CC0 Generated Performance)";
        public string Attribution = "";
        public float TempoBpm = 100f;
        public List<MusicNoteEvent> Notes = new List<MusicNoteEvent>();

        public MusicalScore CreateTemporallyShuffledCopy(int seed)
        {
            var copy = new MusicalScore
            {
                WorkId = WorkId + "_shuffled",
                Composer = Composer,
                Title = Title + " (Temporally Shuffled Control)",
                CompositionRights = CompositionRights,
                RecordingRights = RecordingRights,
                Attribution = Attribution,
                TempoBpm = TempoBpm,
                Notes = new List<MusicNoteEvent>(Notes)
            };
            var rng = new SeededRandom(seed);
            for (int i = copy.Notes.Count - 1; i > 0; i--)
            {
                int j = rng.NextInt(i + 1);
                MusicNoteEvent tmp = copy.Notes[i];
                copy.Notes[i] = copy.Notes[j];
                copy.Notes[j] = tmp;
            }
            return copy;
        }
    }

    public static class ClassicalRepertoire
    {
        public static IReadOnlyList<MusicalScore> BuildInitialClassicalCatalog()
        {
            return new List<MusicalScore>
            {
                new MusicalScore
                {
                    WorkId = "bach_goldberg",
                    Composer = "J.S. Bach",
                    Title = "Goldberg Variations (BWV 988 Aria Motif)",
                    Attribution = "Public Domain composition (1741); locally synthesized symbolic score",
                    TempoBpm = 68f,
                    Notes = Seq("harpsichord", 67, 67, 69, 71, 74, 72, 71, 69, 67, 66, 67, 69, 62, 67, 66, 67)
                },
                new MusicalScore
                {
                    WorkId = "bach_wtc",
                    Composer = "J.S. Bach",
                    Title = "The Well-Tempered Clavier (BWV 846 Prelude Motif)",
                    Attribution = "Public Domain composition (1722); locally synthesized symbolic score",
                    TempoBpm = 84f,
                    Notes = Seq("piano", 60, 64, 67, 72, 76, 67, 72, 76, 60, 62, 69, 74, 77, 69, 74, 77)
                },
                new MusicalScore
                {
                    WorkId = "vivaldi_four_seasons",
                    Composer = "A. Vivaldi",
                    Title = "The Four Seasons (Spring RV 269 Motif)",
                    Attribution = "Public Domain composition (1725); locally synthesized symbolic score",
                    TempoBpm = 112f,
                    Notes = Seq("strings", 64, 68, 68, 68, 66, 64, 71, 71, 69, 68, 68, 68, 66, 64, 71, 69)
                },
                new MusicalScore
                {
                    WorkId = "mozart_sonatas",
                    Composer = "W.A. Mozart",
                    Title = "Piano Sonata No. 16 in C (K. 545 Opening Motif)",
                    Attribution = "Public Domain composition (1788); locally synthesized symbolic score",
                    TempoBpm = 116f,
                    Notes = Seq("piano", 72, 76, 79, 71, 72, 74, 72, 69, 67, 72, 77, 76, 74, 72, 71, 72)
                },
                new MusicalScore
                {
                    WorkId = "beethoven_symphony_5",
                    Composer = "L. van Beethoven",
                    Title = "Symphony No. 5 (Op. 67 Opening Rhythmic Motif)",
                    Attribution = "Public Domain composition (1808); locally synthesized symbolic score",
                    TempoBpm = 108f,
                    Notes = Seq("ensemble", 67, 67, 67, 63, 65, 65, 65, 62, 67, 67, 67, 63, 68, 68, 68, 67)
                },
                new MusicalScore
                {
                    WorkId = "debussy_clair_de_lune",
                    Composer = "C. Debussy",
                    Title = "Clair de Lune (Suite Bergamasque Motif)",
                    Attribution = "Public Domain composition (1905); locally synthesized symbolic score",
                    TempoBpm = 62f,
                    Notes = Seq("piano", 69, 65, 68, 65, 63, 65, 63, 61, 63, 61, 60, 61, 60, 58, 60, 56)
                },
                new MusicalScore
                {
                    WorkId = "saint_saens_carnival",
                    Composer = "C. Saint-Saens",
                    Title = "The Carnival of the Animals (Aquarium/Swan Motif)",
                    Attribution = "Public Domain composition (1886); locally synthesized symbolic score",
                    TempoBpm = 76f,
                    Notes = Seq("flute", 72, 71, 69, 67, 65, 64, 67, 72, 71, 69, 67, 64, 60, 64, 67, 72)
                }
            };
        }

        public static MusicalScore BuildRepetitiveSimpleScore()
        {
            return new MusicalScore
            {
                WorkId = "simple_repetitive_pulse",
                Composer = "Synthetic Control",
                Title = "Repetitive Two-Note Pulse Control",
                Attribution = "Synthetic low-variation benchmark stimulus",
                TempoBpm = 90f,
                Notes = Seq("tone", 60, 64, 60, 64, 60, 64, 60, 64, 60, 64, 60, 64, 60, 64, 60, 64)
            };
        }

        public static MusicalScore BuildDiverseGenreScore()
        {
            return new MusicalScore
            {
                WorkId = "diverse_folk_jazz_motif",
                Composer = "Synthetic Diverse Corpus",
                Title = "Syncopated & Pentatonic Contrast Motif",
                Attribution = "Synthetic multi-genre benchmark stimulus",
                TempoBpm = 104f,
                Notes = Seq("ensemble", 60, 63, 65, 66, 67, 70, 72, 70, 67, 66, 65, 63, 60, 67, 70, 72)
            };
        }

        static List<MusicNoteEvent> Seq(string timbre, params int[] midi)
        {
            var list = new List<MusicNoteEvent>(midi.Length);
            for (int i = 0; i < midi.Length; i++)
                list.Add(new MusicNoteEvent(midi[i], 0.5f, 0.72f, timbre));
            return list;
        }

        /// <summary>
        /// Multi-voice polyphonic extended public-domain scores with authentic bass/harmony + melody voices
        /// and dynamic variation (while BuildInitialClassicalCatalog remains preserved as experimental control).
        /// </summary>
        public static IReadOnlyList<MusicalScore> BuildExtendedPolyphonicCatalog()
        {
            return new List<MusicalScore>
            {
                BuildPolyWork("bach_goldberg_poly", "J.S. Bach", "Goldberg Variations (BWV 988 Polyphonic Aria)", 68f, "harpsichord",
                    new[] { 67, 67, 69, 71, 74, 72, 71, 69, 67, 66, 67, 69, 62, 67, 66, 67, 71, 74, 76, 74, 72, 71, 69, 67 },
                    new[] { 43, 43, 42, 42, 40, 40, 38, 38, 36, 36, 35, 35, 38, 38, 38, 43, 47, 43, 48, 47, 45, 43, 42, 43 }),
                BuildPolyWork("bach_wtc_poly", "J.S. Bach", "Well-Tempered Clavier (BWV 846 Polyphonic Prelude)", 84f, "piano",
                    new[] { 60, 64, 67, 72, 76, 67, 72, 76, 60, 62, 69, 74, 77, 69, 74, 77, 59, 62, 67, 74, 77, 67, 74, 77 },
                    new[] { 48, 48, 48, 48, 48, 48, 48, 48, 48, 48, 48, 48, 48, 48, 48, 48, 47, 47, 47, 47, 47, 47, 47, 47 }),
                BuildPolyWork("vivaldi_seasons_poly", "A. Vivaldi", "The Four Seasons (Spring RV 269 Polyphonic Strings)", 112f, "strings",
                    new[] { 64, 68, 68, 68, 66, 64, 71, 71, 69, 68, 68, 68, 66, 64, 71, 69, 68, 69, 71, 69, 68, 66, 64, 64 },
                    new[] { 40, 52, 52, 52, 47, 40, 47, 47, 45, 40, 52, 52, 47, 40, 47, 47, 40, 45, 47, 45, 44, 47, 40, 40 }),
                BuildPolyWork("mozart_k545_poly", "W.A. Mozart", "Piano Sonata K. 545 (Polyphonic Alberti)", 116f, "piano",
                    new[] { 72, 76, 79, 71, 72, 74, 72, 69, 67, 72, 77, 76, 74, 72, 71, 72, 69, 71, 72, 74, 76, 74, 72, 71 },
                    new[] { 48, 55, 52, 55, 48, 55, 52, 55, 47, 55, 53, 55, 48, 55, 52, 55, 45, 52, 48, 55, 52, 55, 43, 55 }),
                BuildPolyWork("beethoven_fifth_poly", "L. van Beethoven", "Symphony No. 5 Op. 67 (Polyphonic Ensemble)", 108f, "ensemble",
                    new[] { 67, 67, 67, 63, 65, 65, 65, 62, 67, 67, 67, 63, 68, 68, 68, 67, 75, 75, 75, 72, 74, 74, 74, 71 },
                    new[] { 43, 43, 43, 39, 41, 41, 41, 38, 43, 43, 43, 39, 44, 44, 44, 43, 48, 48, 48, 44, 46, 46, 46, 43 }),
                BuildPolyWork("debussy_clair_poly", "C. Debussy", "Clair de Lune (Polyphonic Voicing)", 62f, "piano",
                    new[] { 69, 65, 68, 65, 63, 65, 63, 61, 63, 61, 60, 61, 60, 58, 60, 56, 61, 63, 65, 68, 65, 63, 61, 56 },
                    new[] { 49, 49, 44, 44, 42, 42, 41, 41, 39, 39, 37, 37, 36, 36, 37, 32, 37, 39, 41, 44, 42, 39, 37, 32 }),
                BuildPolyWork("saint_saens_carnival_poly", "C. Saint-Saens", "Carnival of the Animals (Polyphonic Flute & Piano)", 76f, "flute",
                    new[] { 72, 71, 69, 67, 65, 64, 67, 72, 71, 69, 67, 64, 60, 64, 67, 72, 76, 74, 72, 71, 69, 67, 64, 60 },
                    new[] { 48, 52, 55, 52, 45, 52, 55, 52, 41, 48, 52, 48, 43, 47, 50, 47, 48, 52, 55, 52, 41, 45, 47, 48 })
            };
        }

        static MusicalScore BuildPolyWork(string id, string composer, string title, float bpm, string timbre, int[] melody, int[] bass)
        {
            var notes = new List<MusicNoteEvent>(melody.Length * 2);
            for (int i = 0; i < melody.Length; i++)
            {
                float dyn = 0.62f + 0.24f * (0.5f + 0.5f * MathF.Sin(i * 0.45f));
                notes.Add(new MusicNoteEvent(melody[i], 0.5f, dyn, timbre, voiceIndex: 0));
                notes.Add(new MusicNoteEvent(bass[i % bass.Length], 0.5f, dyn * 0.82f, "cello", voiceIndex: 1));
            }
            return new MusicalScore
            {
                WorkId = id,
                Composer = composer,
                Title = title,
                CompositionRights = "Public Domain",
                RecordingRights = "Local Symbolic Synthesis (CC0 Polyphonic Performance)",
                Attribution = $"Public Domain composition by {composer}; polyphonic local symbolic score",
                TempoBpm = bpm,
                Notes = notes
            };
        }
    }

    public sealed class MusicalSoundSource
    {
        public string SourceId = "";
        public Vector3 Position;
        public MusicalScore ActiveScore;
        public bool IsPlayableInstrument;
        public bool IsMentorDemonstration;
        public float BaseLoudness = 0.85f;
        public int CurrentNoteIndex;
        public bool Active = true;
    }

    public readonly struct PerceivedMusicalEvent
    {
        public readonly string SourceId;
        public readonly string WorkId;
        public readonly int MidiNote;
        public readonly float AttenuatedLoudness;
        public readonly float TempoBpm;
        public readonly float Transmission;
        public readonly string Timbre;

        public PerceivedMusicalEvent(
            string sourceId, string workId, int midiNote,
            float attenuatedLoudness, float tempoBpm, float transmission, string timbre)
        {
            SourceId = sourceId;
            WorkId = workId;
            MidiNote = midiNote;
            AttenuatedLoudness = attenuatedLoudness;
            TempoBpm = tempoBpm;
            Transmission = transmission;
            Timbre = timbre;
        }
    }

    /// <summary>
    /// Spatial functional musical environment supporting multiple physical sources,
    /// wall occlusion, distance attenuation, and complete separation from observer mute state.
    /// </summary>
    public sealed class MusicalEnvironment
    {
        public List<MusicalSoundSource> Sources { get; } = new List<MusicalSoundSource>();
        public bool ObserverMuted { get; set; }
        public float ObserverVolume { get; set; } = 1.0f;

        public List<PerceivedMusicalEvent> StepAndPerceiveAtEar(
            Vector3 listenerHead,
            ISoundOcclusion occlusion = null,
            float hearingThreshold = 0.04f)
        {
            List<PerceivedMusicalEvent> perceived = PerceiveCurrentAtEar(listenerHead, occlusion, hearingThreshold);
            AdvanceNoteIndices();
            return perceived;
        }

        public void AdvanceNoteIndices()
        {
            for (int i = 0; i < Sources.Count; i++)
            {
                MusicalSoundSource src = Sources[i];
                if (!src.Active || src.ActiveScore == null || src.ActiveScore.Notes.Count == 0)
                    continue;
                src.CurrentNoteIndex++;
            }
        }

        public List<PerceivedMusicalEvent> PerceiveCurrentAtEar(
            Vector3 listenerHead,
            ISoundOcclusion occlusion = null,
            float hearingThreshold = 0.04f)
        {
            // ObserverMuted and ObserverVolume NEVER gate or attenuate what learners hear!
            var perceived = new List<PerceivedMusicalEvent>();
            for (int i = 0; i < Sources.Count; i++)
            {
                MusicalSoundSource src = Sources[i];
                if (!src.Active || src.ActiveScore == null || src.ActiveScore.Notes.Count == 0)
                    continue;

                MusicNoteEvent note = src.ActiveScore.Notes[src.CurrentNoteIndex % src.ActiveScore.Notes.Count];
                float dist = Vector3.Distance(src.Position, listenerHead);
                float distFactor = 1f / (1f + 0.18f * dist * dist);
                float transmission = occlusion == null ? 1f : Math.Clamp(occlusion.Transmission(src.Position, listenerHead), 0f, 1f);
                float earLoudness = src.BaseLoudness * note.Velocity * distFactor * transmission;

                if (earLoudness >= hearingThreshold)
                {
                    perceived.Add(new PerceivedMusicalEvent(
                        src.SourceId, src.ActiveScore.WorkId, note.MidiNote,
                        earLoudness, src.ActiveScore.TempoBpm, transmission, note.Timbre));
                }
            }
            return perceived;
        }
    }

    /// <summary>
    /// Per-individual musical perception & preference tracker (never prescribes favorites).
    /// Connects beat/anticipation learning into PersonalLinguisticAtlas and LibraryThree.
    /// </summary>
    public sealed class MusicalPerceptionState
    {
        public int BirthSeed { get; }
        public Dictionary<string, float> EmergentWorkPreference { get; } = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> MotifRecognitionCount { get; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public int PredictionAttempts { get; private set; }
        public int AccurateAnticipations { get; private set; }
        public float LastEstimatedTempoBpm { get; private set; }
        public int ActiveParticipationCount { get; private set; }

        int _lastMidiNote = -1;
        int _lastInterval = 0;

        public float AnticipationAccuracy => PredictionAttempts == 0 ? 0f : (float)AccurateAnticipations / PredictionAttempts;

        public MusicalPerceptionState(int birthSeed)
        {
            BirthSeed = birthSeed;
        }

        public void ObserveMusicalEvent(
            in PerceivedMusicalEvent evt,
            PersonalLinguisticAtlas optionalAtlas = null,
            LibraryThree optionalLibrary = null,
            long timestampMs = 0L,
            bool activeParticipation = false)
        {
            LastEstimatedTempoBpm = evt.TempoBpm;
            if (activeParticipation) ActiveParticipationCount++;

            MotifRecognitionCount.TryGetValue(evt.WorkId, out int seenCount);
            MotifRecognitionCount[evt.WorkId] = seenCount + 1;

            bool predictedWell = false;
            if (_lastMidiNote >= 0)
            {
                PredictionAttempts++;
                int interval = evt.MidiNote - _lastMidiNote;
                // Melodic anticipation checks directional continuity or familiar interval step (within +-2 semitones).
                if (Math.Abs(interval - _lastInterval) <= 2 || Math.Abs(interval) <= 4)
                {
                    AccurateAnticipations++;
                    predictedWell = true;
                }
                _lastInterval = interval;
            }
            _lastMidiNote = evt.MidiNote;

            // Emergent preference evolves strictly from experienced exposure + seed affinity + predictability balance.
            EmergentWorkPreference.TryGetValue(evt.WorkId, out float pref);
            if (seenCount == 0) pref = 0.5f;
            float seedAffinity = (((BirthSeed * 31 + evt.WorkId.GetHashCode()) & 255) / 255f - 0.5f) * 0.04f;
            float delta = (predictedWell ? 0.025f : -0.01f) + seedAffinity + (activeParticipation ? 0.015f : 0f);
            EmergentWorkPreference[evt.WorkId] = Math.Clamp(pref + delta, 0.05f, 0.98f);

            if (optionalAtlas != null)
            {
                optionalAtlas.ObserveWordOrUnit(
                    unitId: "music:" + evt.WorkId,
                    label: evt.WorkId,
                    kind: LinguisticUnitKind.Phrase,
                    contextTag: evt.Timbre,
                    meaningKey: activeParticipation ? "ensemble-participation" : "musical-phrase",
                    multimodalCueSummary: $"midi={evt.MidiNote}; bpm={evt.TempoBpm:F0}; loudness={evt.AttenuatedLoudness:F2}",
                    verifiedGroundedOutcome: predictedWell || activeParticipation,
                    emotionalValence: EmergentWorkPreference[evt.WorkId] - 0.5f,
                    provenance: activeParticipation ? ExperienceOrigin.Lived : ExperienceOrigin.Observed,
                    timestampMs: timestampMs);
            }

            if (optionalLibrary != null && seenCount % 4 == 0)
            {
                optionalLibrary.AppendExperience(
                    id: "music:" + evt.WorkId + ":" + seenCount,
                    statement: $"Perceived musical pattern from {evt.WorkId} ({evt.Timbre})",
                    evidence: $"midi={evt.MidiNote}; loud={evt.AttenuatedLoudness:F2}; bpm={evt.TempoBpm:F0}",
                    confidence: predictedWell ? 0.72f : 0.45f,
                    timestamp: (int)(timestampMs / 50L),
                    source: activeParticipation ? "musical-participation" : "musical-audition",
                    origin: activeParticipation ? ExperienceOrigin.Lived : ExperienceOrigin.Observed);
            }
        }
    }
}
