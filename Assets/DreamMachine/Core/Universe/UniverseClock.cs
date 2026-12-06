using System;
using System.Collections.Generic;
using System.Globalization;
using DreamMachine.Util;

namespace DreamMachine.Universe
{
    public enum TemporalDomainKind : byte
    {
        WallTime = 0,
        CoordinateTime = 1,
        LocalProperTime = 2,
        BiologicalAge = 3,
        SubjectiveDuration = 4,
        RememberedOrAnticipated = 5
    }

    /// <summary>
    /// Lifetime-safe 64-bit reference clock supporting multi-decade simulation,
    /// partial tick credit retention, and counterfactual timeline branching.
    /// </summary>
    public sealed class UniverseClock
    {
        public const int CurrentSchemaVersion = 1;
        public const double DefaultFixedStepSeconds = 0.05;
        public const long DaysPerYear = 365L;
        public const long SecondsPerDay = 86400L;

        public long TickIndex { get; private set; }
        public long CoordinateMilliseconds { get; private set; }
        public double FixedStepSeconds { get; }
        public double PartialTickCreditSeconds { get; private set; }
        public double WallElapsedSeconds { get; private set; }
        public string BranchId { get; }
        public string ParentBranchId { get; }
        public long ForkedAtTick { get; }

        public double CoordinateSeconds => CoordinateMilliseconds / 1000.0;
        public double CoordinateYears => CoordinateMilliseconds / (1000.0 * SecondsPerDay * DaysPerYear);

        public UniverseClock(
            string branchId = "main-timeline",
            double fixedStepSeconds = DefaultFixedStepSeconds,
            string parentBranchId = "",
            long forkedAtTick = -1L)
        {
            if (string.IsNullOrWhiteSpace(branchId))
                throw new ArgumentException("Branch id is required.", nameof(branchId));
            if (double.IsNaN(fixedStepSeconds) || double.IsInfinity(fixedStepSeconds) || fixedStepSeconds <= 0.0)
                throw new ArgumentOutOfRangeException(nameof(fixedStepSeconds));

            BranchId = branchId;
            FixedStepSeconds = fixedStepSeconds;
            ParentBranchId = parentBranchId ?? "";
            ForkedAtTick = forkedAtTick;
        }

        public int Advance(double dtSeconds, double wallDeltaSeconds = 0.0)
        {
            if (double.IsNaN(dtSeconds) || double.IsInfinity(dtSeconds) || dtSeconds < 0.0)
                throw new ArgumentOutOfRangeException(nameof(dtSeconds));
            if (double.IsNaN(wallDeltaSeconds) || double.IsInfinity(wallDeltaSeconds) || wallDeltaSeconds < 0.0)
                throw new ArgumentOutOfRangeException(nameof(wallDeltaSeconds));

            WallElapsedSeconds += wallDeltaSeconds;
            PartialTickCreditSeconds += dtSeconds;
            long fixedStepMs = (long)Math.Round(FixedStepSeconds * 1000.0);
            int executed = 0;

            while (PartialTickCreditSeconds + 1e-12 >= FixedStepSeconds)
            {
                PartialTickCreditSeconds = Math.Max(0.0, PartialTickCreditSeconds - FixedStepSeconds);
                TickIndex = checked(TickIndex + 1L);
                CoordinateMilliseconds = checked(CoordinateMilliseconds + fixedStepMs);
                executed++;
            }
            return executed;
        }

        /// <summary>Advance fast by an integer number of fixed steps without accumulating floating error.</summary>
        public void AdvanceSteps(long steps, double wallDeltaSeconds = 0.0)
        {
            if (steps < 0) throw new ArgumentOutOfRangeException(nameof(steps));
            if (wallDeltaSeconds > 0.0) WallElapsedSeconds += wallDeltaSeconds;
            long fixedStepMs = (long)Math.Round(FixedStepSeconds * 1000.0);
            TickIndex = checked(TickIndex + steps);
            CoordinateMilliseconds = checked(CoordinateMilliseconds + checked(steps * fixedStepMs));
        }

        public UniverseClock Fork(string newBranchId)
        {
            if (string.IsNullOrWhiteSpace(newBranchId) || string.Equals(newBranchId, BranchId, StringComparison.Ordinal))
                throw new ArgumentException("Fork requires a distinct branch id.", nameof(newBranchId));
            return new UniverseClock(newBranchId, FixedStepSeconds, BranchId, TickIndex)
            {
                TickIndex = TickIndex,
                CoordinateMilliseconds = CoordinateMilliseconds,
                PartialTickCreditSeconds = PartialTickCreditSeconds,
                WallElapsedSeconds = WallElapsedSeconds
            };
        }

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "schemaVersion", CurrentSchemaVersion },
            { "tickIndex", TickIndex },
            { "coordinateMs", CoordinateMilliseconds },
            { "fixedStepSeconds", FixedStepSeconds },
            { "partialCreditSeconds", PartialTickCreditSeconds },
            { "wallElapsedSeconds", WallElapsedSeconds },
            { "branchId", BranchId },
            { "parentBranchId", ParentBranchId },
            { "forkedAtTick", ForkedAtTick }
        };

        public static UniverseClock FromData(Dictionary<string, object> data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            string branch = data.TryGetValue("branchId", out object brObj) ? MiniJson.AsString(brObj) : "main-timeline";
            double step = data.TryGetValue("fixedStepSeconds", out object fsObj)
                ? Convert.ToDouble(fsObj, CultureInfo.InvariantCulture)
                : DefaultFixedStepSeconds;
            string parent = data.TryGetValue("parentBranchId", out object pbObj) ? MiniJson.AsString(pbObj) : "";
            long forkedAt = data.TryGetValue("forkedAtTick", out object fkObj)
                ? Convert.ToInt64(fkObj, CultureInfo.InvariantCulture)
                : -1L;

            return new UniverseClock(branch, step, parent, forkedAt)
            {
                TickIndex = data.TryGetValue("tickIndex", out object tObj)
                    ? Convert.ToInt64(tObj, CultureInfo.InvariantCulture)
                    : 0L,
                CoordinateMilliseconds = data.TryGetValue("coordinateMs", out object cmObj)
                    ? Convert.ToInt64(cmObj, CultureInfo.InvariantCulture)
                    : 0L,
                PartialTickCreditSeconds = data.TryGetValue("partialCreditSeconds", out object pcObj)
                    ? Convert.ToDouble(pcObj, CultureInfo.InvariantCulture)
                    : 0.0,
                WallElapsedSeconds = data.TryGetValue("wallElapsedSeconds", out object wObj)
                    ? Convert.ToDouble(wObj, CultureInfo.InvariantCulture)
                    : 0.0
            };
        }
    }

    public sealed class IndividualTimeDomains
    {
        public string EntityId = "";
        public long BirthCoordinateMs;
        public long LocalProperMilliseconds;
        public double BiologicalAgeYears;
        public double SubjectiveDurationScale = 1.0;

        public double AccumulatedSubjectiveMilliseconds => LocalProperMilliseconds * SubjectiveDurationScale;

        public void AdvanceLocal(long deltaMs, double secondsPerBioYear = 52.0 * 30.0)
        {
            if (deltaMs < 0) throw new ArgumentOutOfRangeException(nameof(deltaMs));
            LocalProperMilliseconds = checked(LocalProperMilliseconds + deltaMs);
            if (secondsPerBioYear > 0.01)
                BiologicalAgeYears += (deltaMs / 1000.0) / secondsPerBioYear;
        }

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "entityId", EntityId ?? "" },
            { "birthCoordinateMs", BirthCoordinateMs },
            { "localProperMs", LocalProperMilliseconds },
            { "bioAgeYears", BiologicalAgeYears },
            { "subjectiveScale", SubjectiveDurationScale }
        };

        public static IndividualTimeDomains FromData(Dictionary<string, object> data) => new IndividualTimeDomains
        {
            EntityId = data.TryGetValue("entityId", out object idObj) ? MiniJson.AsString(idObj) : "",
            BirthCoordinateMs = data.TryGetValue("birthCoordinateMs", out object bObj) ? Convert.ToInt64(bObj, CultureInfo.InvariantCulture) : 0L,
            LocalProperMilliseconds = data.TryGetValue("localProperMs", out object lpObj) ? Convert.ToInt64(lpObj, CultureInfo.InvariantCulture) : 0L,
            BiologicalAgeYears = data.TryGetValue("bioAgeYears", out object baObj) ? Convert.ToDouble(baObj, CultureInfo.InvariantCulture) : 0.0,
            SubjectiveDurationScale = data.TryGetValue("subjectiveScale", out object ssObj) ? Convert.ToDouble(ssObj, CultureInfo.InvariantCulture) : 1.0
        };
    }

    public sealed class SubsystemScheduleContract
    {
        public string SubsystemId = "";
        public TemporalDomainKind TemporalDomain = TemporalDomainKind.CoordinateTime;
        public double StepResolutionSeconds = UniverseClock.DefaultFixedStepSeconds;
        public double MaxErrorTolerance = 1e-4;
        public bool AllowAdaptiveMultirate;
        public bool PreservesCausalEvents = true;

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "subsystemId", SubsystemId ?? "" },
            { "temporalDomain", (int)TemporalDomain },
            { "stepResolutionSeconds", StepResolutionSeconds },
            { "maxErrorTolerance", MaxErrorTolerance },
            { "allowAdaptiveMultirate", AllowAdaptiveMultirate },
            { "preservesCausalEvents", PreservesCausalEvents }
        };

        public static SubsystemScheduleContract FromData(Dictionary<string, object> data) => new SubsystemScheduleContract
        {
            SubsystemId = data.TryGetValue("subsystemId", out object idObj) ? MiniJson.AsString(idObj) : "",
            TemporalDomain = data.TryGetValue("temporalDomain", out object tdObj) ? (TemporalDomainKind)MiniJson.AsInt(tdObj) : TemporalDomainKind.CoordinateTime,
            StepResolutionSeconds = data.TryGetValue("stepResolutionSeconds", out object srObj) ? Convert.ToDouble(srObj, CultureInfo.InvariantCulture) : UniverseClock.DefaultFixedStepSeconds,
            MaxErrorTolerance = data.TryGetValue("maxErrorTolerance", out object meObj) ? Convert.ToDouble(meObj, CultureInfo.InvariantCulture) : 1e-4,
            AllowAdaptiveMultirate = data.TryGetValue("allowAdaptiveMultirate", out object amObj) && Convert.ToBoolean(amObj, CultureInfo.InvariantCulture),
            PreservesCausalEvents = !data.TryGetValue("preservesCausalEvents", out object pcObj) || Convert.ToBoolean(pcObj, CultureInfo.InvariantCulture)
        };
    }
}
