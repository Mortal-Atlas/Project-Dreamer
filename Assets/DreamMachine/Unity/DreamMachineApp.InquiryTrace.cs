using System;
using System.Text;
using DreamMachine.Util;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        enum InquiryGate
        {
            Observation, MissingRetina, ClosedEyes, Track, RetainedTrack, ReappearedTrack, NoTracks,
            MissingLearner, ResearchStation, Held, CareNeed, Sleeping, Paused, Busy, Cooldown,
            Crawling, Unsupported, NoExploration, OtherGoal, Exploration, MissingFrame, StaleFrame, HeadMoved,
            LostTrack, UncertainTrack, ProvisionalTrack, RayOutsideRange, Occluded, RayOverflow, DuplicateSide, Candidate,
            Admission, NoUsableBody, NoGripAvailable, BeyondReach, OutsideArmEnvelope, Reachable,
            Memory, NoMemory, Alternatives, Selection, Started, Interrupted, Outcome, Reflection,
            WorkshopOutOfRange, WorkshopInRange, WorkshopOutsideView, WorkshopOccluded,
            WorkshopInView, WorkshopUntracked, WorkshopNotFixated, WorkshopFixated, WorkshopEncoded,
            WorkshopReachNotReady, WorkshopReachRejected, WorkshopReachStarted, WorkshopReachFinished,
            WorkshopConsequence, WorkshopOutcomeAdmitted, WorkshopInterrupted, WorkshopApproachSelected,
            WorkshopFloorCare, WorkshopOpportunityHeld, WorkshopOpportunityNeed,
            WorkshopOpportunityUnsupported, WorkshopOpportunityFloor, WorkshopOpportunityAsleep,
            WorkshopBlockedReach, WorkshopPalmContact, CareAssigned, CareReleased,
            WorkshopWeakTrack, WorkshopCompetingGaze, WorkshopFixationRun, TactileOrientation,
            WorkshopForecast, WorkshopEffectRevision
        }

        const int InquiryTraceCapacity = 8192;
        readonly int[] _lastInquirySample = { -1, -1 };
        readonly int[] _lastWorkshopOpportunity = { -1, -1 };
        readonly int[,] _inquiryGateCounts = new int[2, Enum.GetValues(typeof(InquiryGate)).Length];
        readonly (int Tick, int Seat, InquiryGate Gate, int Track, string Details)[] _inquiryTrace =
            new (int, int, InquiryGate, int, string)[InquiryTraceCapacity];
        bool _traceInquiry;
        long _inquiryTraceCount;

        public void SetHouseholdInquiryTracing(bool enabled)
        {
            _traceInquiry = enabled;
            if (!enabled) return;
            _inquiryTraceCount = 0;
            _lastInquirySample[0] = _lastInquirySample[1] = -1;
            _lastWorkshopOpportunity[0] = _lastWorkshopOpportunity[1] = -1;
            Array.Clear(_inquiryGateCounts, 0, _inquiryGateCounts.Length);
        }

        bool SampleInquiry(int seat)
        {
            if (!_traceInquiry || _lastInquirySample[seat - 2] == _sim.TickCount) return false;
            _lastInquirySample[seat - 2] = _sim.TickCount;
            return true;
        }

        void TraceInquiry(int seat, InquiryGate gate, int track = 0, string details = "")
        {
            if (!_traceInquiry || seat < 2 || seat > 3) return;
            _inquiryGateCounts[seat - 2, (int)gate]++;
            _inquiryTrace[_inquiryTraceCount % InquiryTraceCapacity] = (_sim.TickCount, seat, gate, track, details);
            _inquiryTraceCount++;
        }

        public string HouseholdInquiryTraceCsv(bool totals = false)
        {
            var csv = new StringBuilder(totals ? "learner,gate,count\n" : "tick,learner,gate,track,details\n");
            if (_sim?.Home == null) return csv.ToString();
            if (totals)
                for (int seat = 2; seat <= 3; seat++)
                    foreach (InquiryGate gate in Enum.GetValues(typeof(InquiryGate)))
                        csv.AppendLine($"{_sim.Home.PersonId(seat)},{gate},{_inquiryGateCounts[seat - 2, (int)gate]}");
            else
                for (long i = Math.Max(0, _inquiryTraceCount - InquiryTraceCapacity); i < _inquiryTraceCount; i++)
                {
                    var entry = _inquiryTrace[i % InquiryTraceCapacity];
                    csv.AppendLine($"{entry.Tick},{_sim.Home.PersonId(entry.Seat)},{entry.Gate},{entry.Track},{CsvTable.Escape(entry.Details)}");
                }
            return csv.ToString();
        }
    }
}
