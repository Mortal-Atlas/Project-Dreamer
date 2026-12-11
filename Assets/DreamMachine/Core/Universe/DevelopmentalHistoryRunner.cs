using System;
using System.Collections.Generic;
using System.Globalization;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Social;

namespace DreamMachine.Universe
{
    public sealed class PriorLifeRunReport
    {
        public string AgentId = "";
        public int SimulatedEpisodesExecuted;
        public int AttributedBackgroundEpisodes;
        public int ExecutedActionCount;
        public double FinalAgeYears;
        public HistoryOrigin ProvenanceOrigin = HistoryOrigin.AcceleratedSimulated;
        public string QualificationNote = "";
        // Independent retention and transfer assessments are required before awarding these.
        public readonly List<string> EarnedCompetencyIds = new List<string>();
    }

    /// <summary>
    /// Executable developmental prior-life runner extending <see cref="DevelopmentalFoundation"/>.
    /// Executes genuine bounded training/discovery interactions and preserves strict separation
    /// between executed simulated learning and attributed non-lived background records.
    /// </summary>
    public static class DevelopmentalHistoryRunner
    {
        public static PriorLifeRunReport RunAcceleratedHistory(
            AgentPersistentState squire,
            DevelopmentalFoundation foundation,
            FunctionalUniverseEngine trainingEnv,
            int stepsPerEpisode = 2)
        {
            if (squire == null) throw new ArgumentNullException(nameof(squire));
            if (foundation == null) throw new ArgumentNullException(nameof(foundation));
            if (trainingEnv == null) throw new ArgumentNullException(nameof(trainingEnv));
            if (stepsPerEpisode < 1) throw new ArgumentOutOfRangeException(nameof(stepsPerEpisode));

            var orderedEpisodes = new List<FoundationEpisode>(foundation.Episodes);
            orderedEpisodes.Sort((a, b) => a.AgeYears.CompareTo(b.AgeYears));

            var report = new PriorLifeRunReport
            {
                AgentId = squire.AgentId,
                ProvenanceOrigin = HistoryOrigin.AcceleratedSimulated
            };

            double currentAgeYears = squire.Physiology.AgeDays / 365.0;
            for (int i = 0; i < orderedEpisodes.Count; i++)
            {
                FoundationEpisode ep = orderedEpisodes[i];
                if (ep.AgeYears > currentAgeYears)
                {
                    double deltaYears = ep.AgeYears - currentAgeYears;
                    squire.Physiology.AgeDays += (float)(deltaYears * 365.0);
                    squire.Day = (int)Math.Round(squire.Physiology.AgeDays);
                    currentAgeYears = ep.AgeYears;
                }

                trainingEnv.AdvanceFixedStep(0.05);
                if (ep.Source == FoundationSource.Lived)
                {
                    var actionEvidence = new List<string>();
                    for (int s = 0; s < stepsPerEpisode; s++)
                    {
                        trainingEnv.AdvanceFixedStep(0.05);
                        ActionExecutionResult result = UniverseCognitiveRunner.StepSquireDecision(
                            squire, trainingEnv, ep.Event, "developmental-history");
                        if (result.ActionId <= 0) continue;
                        report.ExecutedActionCount++;
                        actionEvidence.Add(string.Format(
                            CultureInfo.InvariantCulture, "action={0},status={1}", result.ActionId, result.Status));
                    }

                    if (actionEvidence.Count == 0) continue;

                    squire.Library.AppendExperience(
                        "prior:lived:" + ep.Id,
                        "Practiced " + ep.Event,
                        "accelerated-simulated;ageYears=" + ep.AgeYears.ToString("0.00", CultureInfo.InvariantCulture)
                            + ";src=" + ep.SourceRecord + ";" + string.Join(";", actionEvidence),
                        0.72f,
                        (int)Math.Min(int.MaxValue, trainingEnv.State.Clock.TickIndex),
                        "accelerated-history:" + ep.SourceRecord,
                        ExperienceOrigin.Lived,
                        "accelerated-simulated|" + ep.Id);
                    report.SimulatedEpisodesExecuted++;
                }
                else
                {
                    ExperienceOrigin nonLivedOrigin = ep.Source == FoundationSource.Observed ? ExperienceOrigin.Observed
                        : ep.Source == FoundationSource.Inherited ? ExperienceOrigin.Inherited
                        : ep.Source == FoundationSource.Told ? ExperienceOrigin.ExternalCommunicated
                        : ep.Source == FoundationSource.Dreamt ? ExperienceOrigin.Dreamed
                        : ExperienceOrigin.Reconstructed;

                    squire.Library.AppendExperience(
                        "prior:attr:" + ep.Id,
                        ep.Event,
                        "non-lived-origin=" + ep.Source + ";src=" + ep.SourceRecord,
                        0.55f,
                        (int)Math.Min(int.MaxValue, trainingEnv.State.Clock.TickIndex),
                        ep.Source + ":" + ep.SourceRecord,
                        nonLivedOrigin,
                        "attributed-background|" + ep.Id);

                    squire.EnsureHumanExpression().RegisterExpression(new ExpressionKnowledgeItem
                    {
                        Id = "expr:prior:" + ep.Id,
                        Topic = "developmental-history",
                        ClaimKind = MediaClaim.EstablishedKnowledge,
                        Attribution = ep.Source + ":" + ep.SourceRecord,
                        Provenance = ExpressionProvenance.ExternalTestimony,
                        PriorProbability = 0.60f,
                        Statement = ep.Event,
                        Confidence = 0.55f,
                        LearnerVerified = false
                    });
                    report.AttributedBackgroundEpisodes++;
                }
            }

            if (foundation.AgeYears > currentAgeYears)
            {
                squire.Physiology.AgeDays = (float)(foundation.AgeYears * 365.0);
                squire.Day = (int)Math.Round(squire.Physiology.AgeDays);
            }

            report.FinalAgeYears = squire.Physiology.AgeDays / 365.0;
            report.QualificationNote = string.Format(
                CultureInfo.InvariantCulture,
                "Accelerated commissioning at age {0:0.0}y with {1} executed episodes and {2} attributed background episodes. Competence assessment pending.",
                report.FinalAgeYears, report.SimulatedEpisodesExecuted, report.AttributedBackgroundEpisodes);

            trainingEnv.State.AppendEvent(
                trainingEnv.GetActorLocation(squire.AgentId),
                squire.AgentId,
                squire.AgentId,
                "prior-history-completed",
                WorldEventProvenance.AcceleratedHistory,
                report.QualificationNote);

            return report;
        }

        public static void TransferCastToEnvironment(
            IReadOnlyDictionary<string, AgentPersistentState> cast,
            FunctionalUniverseEngine targetEnv,
            string arrivalLocationId)
        {
            if (cast == null) throw new ArgumentNullException(nameof(cast));
            if (targetEnv == null) throw new ArgumentNullException(nameof(targetEnv));

            string loc = !string.IsNullOrEmpty(arrivalLocationId)
                ? arrivalLocationId
                : (targetEnv.State.Locations.Count > 0 ? targetEnv.State.Locations[0].Id : "");

            foreach (var pair in cast)
            {
                AgentPersistentState st = pair.Value;
                targetEnv.SetActorLocation(st.AgentId, loc);
                if (!targetEnv.State.TimeDomains.Exists(td => string.Equals(td.EntityId, st.AgentId, StringComparison.Ordinal)))
                {
                    targetEnv.State.TimeDomains.Add(new IndividualTimeDomains
                    {
                        EntityId = st.AgentId,
                        BirthCoordinateMs = 0L,
                        BiologicalAgeYears = st.Physiology.AgeDays / 365.0
                    });
                }
                targetEnv.State.AppendEvent(
                    loc,
                    st.AgentId,
                    loc,
                    "environment-transfer",
                    WorldEventProvenance.NaturalExecution,
                    st.DisplayName + " arrived preserving identity and persistent memory.");
            }
        }
    }
}
