using System;
using System.Collections.Generic;
using DreamMachine.Development;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class DevelopmentalFoundationTests
    {
        [Test]
        public void ReconstructionKeepsCausalEdgesAndNeverGrantsDonorCompetency()
        {
            var source = new DevelopmentalFoundation("engineering-squire", 18,
                new[] { Episode("damage", 10), Episode("repair", 11, "damage") },
                new[] { new FoundationCompetency("repair-technique", FoundationDomain.Motor, "fixture-v1", "repair") });
            var mapped = new Dictionary<string, FoundationEpisode>
            {
                ["damage"] = Episode("cracked-music-stand", 13),
                ["repair"] = Episode("reported-damage", 14)
            };

            var recipient = source.Recontextualize("music-squire", 18, mapped);

            Assert.That(recipient.Stage, Is.EqualTo(FoundationStage.YoungAdulthood));
            Assert.That(recipient.Episodes[1].Requires, Is.EqualTo(new[] { "cracked-music-stand" }));
            Assert.That(recipient.Episodes[1].Source, Is.EqualTo(FoundationSource.Reconstructed));
            Assert.That(recipient.Episodes[1].SourceRecord, Is.EqualTo("engineering-squire/repair"));
            Assert.That(recipient.Competencies, Is.Empty);
            Assert.That(source.EvidenceSource(source.Competencies[0]), Is.EqualTo(FoundationSource.Authored));
            Assert.That(source.Episodes[1].Requires, Is.EqualTo(new[] { "damage" }));
        }

        [Test]
        public void ReconstructionRejectsReversedCauseAndEffect()
        {
            var source = new DevelopmentalFoundation("donor", 18,
                new[] { Episode("promise", 10), Episode("kept", 11, "promise") },
                Array.Empty<FoundationCompetency>());
            var mapped = new Dictionary<string, FoundationEpisode>
            {
                ["promise"] = Episode("new-promise", 12),
                ["kept"] = Episode("new-kept", 11)
            };
            Assert.Throws<ArgumentException>(() => source.Recontextualize("recipient", 18, mapped));
        }

        [Test]
        public void CorpusRejectsCompetenceWithoutEvidenceAndHistoryPastStartingAge()
        {
            Assert.Throws<ArgumentException>(() => new DevelopmentalFoundation("child", 8,
                Array.Empty<FoundationEpisode>(),
                new[] { new FoundationCompetency("repair", FoundationDomain.Motor, "v1", "no-episode") }));
            Assert.Throws<ArgumentException>(() => new DevelopmentalFoundation("child", 8,
                new[] { Episode("future-event", 9) }, Array.Empty<FoundationCompetency>()));
        }

        [Test]
        public void ManifestRoundTripsProvenanceAndRejectsUnknownVersion()
        {
            var original = new DevelopmentalFoundation("squire", 18,
                new[] { Episode("promise", 11), Episode("forgot", 12, "promise") },
                new[] { new FoundationCompetency("planning", FoundationDomain.LearningStrategy, "v1", "forgot") });
            string json = DevelopmentalFoundationManifest.Write(original);
            var restored = DevelopmentalFoundationManifest.Read(json);

            Assert.That(restored.EvidenceSource(restored.Competencies[0]), Is.EqualTo(FoundationSource.Authored));
            Assert.That(restored.Episodes[1].Requires, Is.EqualTo(new[] { "promise" }));
            Assert.That(DevelopmentalFoundationManifest.Write(restored), Is.EqualTo(json));
            Assert.Throws<FormatException>(() =>
                DevelopmentalFoundationManifest.Read(json.Replace("\"version\":1", "\"version\":2")));
        }

        static FoundationEpisode Episode(string id, double age, params string[] requires)
            => new FoundationEpisode(id, age, FoundationSource.Authored, "fixture/" + id, id, null, requires);
    }
}
