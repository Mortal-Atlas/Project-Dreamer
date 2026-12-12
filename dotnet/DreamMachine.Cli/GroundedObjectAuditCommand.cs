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
            foreach (var path in Directory.EnumerateFiles(source, "day-*.checkpoint", SearchOption.AllDirectories)
                .Where(path => Path.GetFileName(Path.GetDirectoryName(path)) == "reference")
                .OrderBy(path => path, StringComparer.Ordinal))
            {
                var world = WorldSimulation.LoadPrimaryCheckpoint(path);
                string seed = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(path)));
                foreach (var person in world.Children)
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
            if (rows.Count == 0) throw new InvalidDataException("No grounded forms were found in the reference checkpoints.");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destination)));
            CsvTable.Write(destination, new[] { "seed", "day", "agent", "term", "signature", "cooccurrences", "evidence_weight",
                "specificity", "distractors", "last_exposure_tick", "lesson_records", "assessment_records", "acquired", "verified_after_sleep",
                "independent_native_attempts", "witness_opportunities", "grounded_lessons", "education_windows", "reciprocal_updates" }, rows);
            return 0;
        }
        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
