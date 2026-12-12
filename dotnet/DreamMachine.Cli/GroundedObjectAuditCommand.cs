using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DreamMachine.Development;
using DreamMachine.Sim;
using DreamMachine.Util;

namespace DreamMachine.Cli
{
    static class GroundedObjectAuditCommand
    {
        public static int Run(string source, string destination)
        {
            var rows = new List<IList<string>>();
            var probes = new List<IList<string>>();
            foreach (var path in Directory.EnumerateFiles(source, "day-*.checkpoint", SearchOption.AllDirectories)
                .Where(path => Path.GetFileName(Path.GetDirectoryName(path)) == "reference")
                .OrderBy(path => path, StringComparer.Ordinal))
            {
                var world = WorldSimulation.LoadPrimaryCheckpoint(path);
                string seed = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(path)));
                foreach (var person in world.Children)
                {
                    AppendProbeRows(probes, world.DayIndex, seed, person.Spec.Id, person.State.Lexicon);
                    foreach (var entry in person.State.Lexicon.Entries)
                    {
                        string signature = entry.PhonemeSignature.ToString(CultureInfo.InvariantCulture);
                        string term = new[] { "card", "ball", "block", "box" }.FirstOrDefault(word =>
                            PhonemeWordCodec.ComputeWordSignature(word) == entry.PhonemeSignature) ?? "";
                        var history = person.State.Library.GetOrNull("lifetime:lesson:" + term);
                        var assessment = person.State.Library.GetOrNull("lifetime:assessment:" + term);
                        rows.Add(new[] { seed, N(world.DayIndex), person.Spec.Id, term, signature, N(entry.CoOccurrences),
                            CsvTable.Format(entry.EvidenceWeight), CsvTable.Format(entry.Specificity), N(entry.DistractorExposures),
                            N(entry.LastSeenTick), N(history?.Appendices.Count ?? 0), N(assessment?.Appendices.Count ?? 0),
                            entry.Acquired ? "1" : "0", entry.VerifiedPostSleep ? "1" : "0",
                            N(person.State.Competence.IndependentAttempts), N(world.Lifetime.WitnessedOpportunities),
                            N(world.Lifetime.GroundedLessons), N(world.Lifetime.EducationWindows),
                            N(person.State.HybridWetware?.TotalPlasticityUpdates ?? 0) });
                    }
                }
            }
            if (rows.Count == 0) throw new InvalidDataException("No grounded forms were found in the reference checkpoints.");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destination)));
            CsvTable.Write(destination, new[] { "seed", "day", "agent", "term", "signature", "cooccurrences", "evidence_weight",
                "specificity", "distractors", "last_exposure_tick", "lesson_records", "assessment_records", "acquired", "verified_after_sleep",
                "independent_native_attempts", "witness_opportunities", "grounded_lessons", "education_windows", "reciprocal_updates" }, rows);
            CsvTable.Write(Path.ChangeExtension(destination, ".probes.csv"), new[] { "seed", "day", "learner", "term",
                "probe", "correct", "choice", "expected" }, probes);
            return 0;
        }

        static void AppendProbeRows(List<IList<string>> probes, int day, string seed, string learner,
            GroundedLexicon lexicon)
        {
            var words = new string[4];
            var familiar = new SensoryFeatureCue[4];
            var novel = new SensoryFeatureCue[4];
            for (int item = 0; item < words.Length; item++)
            {
                LifetimeDevelopment.TryConcept(item, out words[item], out familiar[item]);
                var cue = familiar[item];
                novel[item] = new SensoryFeatureCue(cue.ColorR * .93f, cue.ColorG * .87f, cue.ColorB,
                    cue.SizeBucket + .06f, cue.Roundness);
            }
            for (int item = 0; item < words.Length; item++)
            {
                uint[] spoken = { PhonemeWordCodec.ComputeWordSignature(words[item]) };
                Add("familiar", familiar);
                Add("perturbed-features", novel);
                void Add(string probe, SensoryFeatureCue[] candidates)
                {
                    bool selected = lexicon.TryChooseSpokenReferent(spoken, candidates, out int choice, out _, out _);
                    probes.Add(new[] { seed, N(day), learner, words[item], probe,
                        selected && choice == item ? "1" : "0", N(selected ? choice : -1), N(item) });
                }
            }
        }
        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
