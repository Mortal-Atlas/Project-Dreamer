using System;
using System.Collections.Generic;
using DreamMachine.Development;
using DreamMachine.Elements;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Sim;
using DreamMachine.Wetware;

namespace DreamMachine.Social
{
    public enum HouseholdOutingPhase : byte
    {
        Home = 0,
        Deciding = 1,
        Preparing = 2,
        Delayed = 3,
        Leaving = 4,
        Traveling = 5,
        AtLocation = 6,
        Returning = 7
    }

    /// <summary>
    /// Ordinary household outing. The town schedule in <see cref="FamilyTravel"/> is the route.
    /// Parents accept, delay, or (after a cap) take that route from needs, curiosity, weather, and what the last trip felt like.
    /// Caregiving can postpone departure. It cannot postpone it forever.
    /// </summary>
    public sealed class HouseholdOutingDirector
    {
        public const int MaxConsecutiveCancels = 2;
        public const float MaxDelaySeconds = 4f;
        public const float LearnedStayThreshold = 0.30f;
        public const int LogCapacity = 24;

        public HouseholdOutingPhase Phase = HouseholdOutingPhase.Home;
        public string Destination = "home";
        public string Activity = "at home";
        public string Reason = "At home.";
        public int ConsecutiveCancels;
        public float DelaySeconds;
        public float LearnedOutingValue = 0.55f;
        public int CompletedOutings;
        public float SuppressUntilSimSeconds = -1f;
        public readonly List<string> Log = new List<string>(LogCapacity);
        public string TracePerceive = "";
        public string TraceCanvas = "";
        public string TraceCallosum = "";
        public string TraceLibraryI = "";
        public string TraceLibraryII = "";
        public string TraceLibraryIII = "";
        public string TraceDream = "";
        public string TraceWake = "";
        public string TraceControl = "";
        public float ExperimentalDecoderDelta;
        public float ControlDecoderDelta;
        public float ExperimentalProbeScore = float.NaN;
        public float ControlProbeScore = float.NaN;
        public int ExperimentalPlasticity;
        public int ControlPlasticity;
        public float MentorAssist = 1f;
        public bool ReciprocalVisitEnabled;
        public bool DreamConsolidationEnabled = true;
        public bool PlasticityEnabled = true;
        public bool NativeFloorPlayPending;
        public const float MaxFloorPlayDelaySeconds = 8f;

        bool _force;
        bool _staleHoldExpired;
        bool _mindLoopDone;
        bool _probeAfterWake;
        AgentPersistentState _controlMind;
        string _loggedPlace = "home";

        public void RequestForce()
        {
            _force = true;
            SuppressUntilSimSeconds = -1f;
        }

        public void RequestCancel(float simSeconds)
        {
            _force = false;
            float dayStart = (float)Math.Floor(simSeconds / WorldSimulation.DayLength) * WorldSimulation.DayLength;
            float homeAgain = dayStart + 30f;
            if (simSeconds >= homeAgain) homeAgain = dayStart + WorldSimulation.DayLength + 30f;
            SuppressUntilSimSeconds = homeAgain;
        }

        public void WriteCheckpoint(System.IO.BinaryWriter writer)
        {
            writer.Write(LearnedOutingValue);
            writer.Write(_loggedPlace ?? "home");
            writer.Write(_staleHoldExpired);
            writer.Write(_mindLoopDone);
            writer.Write(_probeAfterWake);
            writer.Write(MentorAssist);
            writer.Write(ReciprocalVisitEnabled);
            writer.Write(DreamConsolidationEnabled);
            writer.Write(PlasticityEnabled);
            writer.Write(SuppressUntilSimSeconds);
            writer.Write(ConsecutiveCancels);
            writer.Write((byte)Phase);
        }

        public void ReadCheckpoint(System.IO.BinaryReader reader)
        {
            LearnedOutingValue = reader.ReadSingle();
            _loggedPlace = reader.ReadString();
            _staleHoldExpired = reader.ReadBoolean();
            _mindLoopDone = reader.ReadBoolean();
            _probeAfterWake = reader.ReadBoolean();
            MentorAssist = reader.ReadSingle();
            ReciprocalVisitEnabled = reader.ReadBoolean();
            DreamConsolidationEnabled = reader.ReadBoolean();
            PlasticityEnabled = reader.ReadBoolean();
            SuppressUntilSimSeconds = reader.ReadSingle();
            ConsecutiveCancels = reader.ReadInt32();
            Phase = (HouseholdOutingPhase)reader.ReadByte();
            if (string.IsNullOrEmpty(_loggedPlace)) _loggedPlace = "home";
        }

        public void BeforeTravel(WorldSimulation world)
        {
            if (world?.Skeleton == null) return;
            FamilyTravel travel = world.Skeleton.Travel;
            if (_force)
            {
                _force = false;
                if (GenuineCare(world, out string blocked))
                {
                    travel.HoldDepartureFromHome = true;
                    travel.ForceDepart = false;
                    Phase = HouseholdOutingPhase.Delayed;
                    Reason = blocked + " Forced departure refused.";
                    Push(Reason);
                    return;
                }
                SuppressUntilSimSeconds = -1f;
                ConsecutiveCancels = 0;
                travel.HoldDepartureFromHome = false;
                travel.ReturnHomeNow = false;
                if (travel.Place == "home") travel.ForceDepart = true;
                Reason = "Researcher forced the outing.";
                Push(Reason);
                return;
            }

            if (SuppressUntilSimSeconds >= 0f && world.SimSeconds < SuppressUntilSimSeconds)
            {
                travel.ForceDepart = false;
                travel.HoldDepartureFromHome = true;
                travel.ReturnHomeNow = travel.Place != "home";
                Phase = travel.Place == "home" ? HouseholdOutingPhase.Home : HouseholdOutingPhase.Returning;
                Reason = "Researcher cancelled the outing until the scheduled return home.";
                return;
            }

            travel.ReturnHomeNow = false;
            if (travel.Place == "home" && GenuineCare(world, out string careWhy))
            {
                travel.HoldDepartureFromHome = true;
                Phase = HouseholdOutingPhase.Delayed;
                DelaySeconds = travel.HeldSeconds;
                Reason = careWhy;
                return;
            }

            if (travel.Place == "home" && NativeFloorPlayPending && travel.HeldSeconds < MaxFloorPlayDelaySeconds)
            {
                travel.HoldDepartureFromHome = true;
                Phase = HouseholdOutingPhase.Delayed;
                DelaySeconds = travel.HeldSeconds;
                Reason = "Waiting for a supervised floor-play opportunity before an optional outing.";
                return;
            }

            bool stale = travel.Place == "home" && !_staleHoldExpired && LearnedOutingValue < LearnedStayThreshold;
            if (stale)
            {
                travel.HoldDepartureFromHome = true;
                Phase = HouseholdOutingPhase.Delayed;
                DelaySeconds = travel.HeldSeconds;
                Reason = "Stale preference hold, not a caregiving need.";
                if (travel.HeldSeconds < MaxDelaySeconds) return;
                _staleHoldExpired = true;
                travel.HoldDepartureFromHome = false;
                travel.HeldSeconds = 0f;
                Reason = "Stale hold expired. Departure is no longer blocked.";
                Push(Reason);
                return;
            }

            travel.HoldDepartureFromHome = false;
            if (Phase == HouseholdOutingPhase.Delayed) DelaySeconds = 0f;
        }

        public void AfterTravel(WorldSimulation world)
        {
            if (world?.Skeleton == null) return;
            FamilyTravel travel = world.Skeleton.Travel;
            string place = travel.Place ?? "home";
            Destination = place;
            float day = DayClock(world.SimSeconds);

            if (place == "home")
            {
                if (_loggedPlace != "home")
                {
                    Phase = HouseholdOutingPhase.Returning;
                    Activity = "returning";
                    RememberReturn(world);
                    CompletedOutings++;
                    ConsecutiveCancels = 0;
                    _staleHoldExpired = false;
                    Reason = "Returned home. Learned outing value " + LearnedOutingValue.ToString("0.00") + ".";
                    Push(Reason);
                }
                if (world.SimSeconds < SuppressUntilSimSeconds)
                {
                    Phase = HouseholdOutingPhase.Home;
                    Activity = "at home";
                    Destination = "home";
                    Reason = "Researcher cancelled the outing until the scheduled return home.";
                    _loggedPlace = "home";
                    return;
                }
                if (_loggedPlace == "home" && Phase != HouseholdOutingPhase.Delayed)
                {
                    if (day >= 4f && day < 6f)
                    {
                        Phase = HouseholdOutingPhase.Preparing;
                        bool baby = YoungerStage(world) < TownContract.WalkStage;
                        Activity = baby ? "dress children, check care, stroller" : "dress children, check care, walk together";
                        Reason = DecideText(world, "street");
                    }
                    else if (day >= 1f)
                    {
                        Phase = HouseholdOutingPhase.Deciding;
                        Activity = "weighing a trip";
                        Reason = DecideText(world, "street");
                    }
                    else
                    {
                        Phase = HouseholdOutingPhase.Home;
                        Activity = "at home";
                        Reason = "At home.";
                    }
                }
                _loggedPlace = "home";
                if (_probeAfterWake)
                {
                    _probeAfterWake = false;
                    RunUnfamiliarProbe(world);
                }
                return;
            }

            bool arrived = place != _loggedPlace;
            Phase = arrived ? HouseholdOutingPhase.Leaving : HouseholdOutingPhase.AtLocation;
            Activity = ActivityFor(place, travel);
            if (arrived)
            {
                Reason = DecideText(world, place);
                Push(place + ": " + Reason);
                RememberArrival(world, place);
                AskAboutPlace(world, place);
                Phase = HouseholdOutingPhase.Traveling;
            }
            if (Phase == HouseholdOutingPhase.Traveling && !arrived)
                Phase = HouseholdOutingPhase.AtLocation;
            _loggedPlace = place;
        }

        public static string MemoryId(string place, int day) => "outing:" + place + ":day" + day;

        public static bool HasDayMemory(LibraryThree library, int day)
        {
            if (library == null) return false;
            return library.GetOrNull(MemoryId("street", day)) != null
                || library.GetOrNull(MemoryId("store", day)) != null
                || library.GetOrNull(MemoryId("playground", day)) != null
                || library.GetOrNull(MemoryId("return", day)) != null;
        }

        static bool GenuineCare(WorldSimulation world, out string why)
        {
            why = "";
            for (int i = 0; i < world.Children.Count; i++)
            {
                SimChild child = world.Children[i];
                if (child == null) continue;
                string name = child.Spec?.DisplayName ?? child.Spec?.Id ?? "child";
                var body = child.Body;
                var infant = child.State?.Infant;
                if (infant != null && (infant.BeingHeld || infant.CarePhase is not
                    (CaregivingPhase.Idle or CaregivingPhase.PlayingDemonstrating or CaregivingPhase.TeachingMovement)))
                {
                    why = $"Caregiving delay: {name} is being tended ({infant.CarePhase}, {infant.PrimaryNeed}).";
                    return true;
                }
                if (infant != null && infant.NeedsCaregiverAttention)
                {
                    why = "Caregiving delay: " + name + " distress. No separate hygiene signal exists.";
                    return true;
                }
                if (body != null && body.Hunger >= 0.82f)
                {
                    why = "Caregiving delay: " + name + " hunger " + body.Hunger.ToString("0.00") + ".";
                    return true;
                }
                if (body != null && body.Energy <= 0.20f)
                {
                    why = "Caregiving delay: " + name + " energy " + body.Energy.ToString("0.00") + ".";
                    return true;
                }
                if (body != null && body.MeanFatigue >= 0.75f)
                {
                    why = "Caregiving delay: " + name + " fatigue " + body.MeanFatigue.ToString("0.00") + ".";
                    return true;
                }
                if (body != null && body.Pain >= 0.35f)
                {
                    why = "Caregiving delay: " + name + " pain " + body.Pain.ToString("0.00") + ".";
                    return true;
                }
                if (body != null && body.Melatonin >= 0.7f)
                {
                    why = "Caregiving delay: " + name + " sleep pressure " + body.Melatonin.ToString("0.00") + ".";
                    return true;
                }
                if (world.Home != null && child.Spec != null)
                {
                    int seat = child.Spec.Id == "daughter" ? FamilySeats.Daughter : FamilySeats.Son;
                    float thirst = world.Home.ReadPerson(seat).Thirst;
                    if (thirst >= 0.75f)
                    {
                        why = "Caregiving delay: " + name + " thirst " + thirst.ToString("0.00") + ".";
                        return true;
                    }
                }
            }
            return false;
        }

        string DecideText(WorldSimulation world, string toward)
        {
            float day = DayClock(world.SimSeconds);
            float temp = WeatherC(world);
            string weather = temp < 0f || temp > 40f ? "harsh" : "mild";
            bool baby = YoungerStage(world) < TownContract.WalkStage;
            string carry = baby ? "stroller" : "walking together";
            return "Parents choose " + toward
                + " from the town schedule at " + day.ToString("0.0") + "s"
                + ", curiosity " + Curiosity(world).ToString("0.00")
                + ", learned " + LearnedOutingValue.ToString("0.00")
                + ", weather " + weather
                + ", " + carry + ".";
        }

        void RememberArrival(WorldSimulation world, string place)
        {
            string id = MemoryId(place, world.DayIndex);
            string evidence = "place=" + place
                + "; stroller=" + world.Skeleton.Travel.Stroller
                + "; parent=" + world.Skeleton.Travel.ParentPresent
                + "; " + Reason;
            for (int i = 0; i < world.Children.Count; i++)
            {
                SimChild child = world.Children[i];
                if (child?.State?.Library == null) continue;
                if (child.State.Library.GetOrNull(id) != null) continue;
                child.State.Library.AppendExperience(id,
                    "Family outing reached " + place + ". " + Reason,
                    evidence + "; canvas=outing:" + place, 0.55f, world.TickCount, "household-outing");
                if (child.State.Infant != null)
                    child.State.Infant.AttentionTargetLabel = place;
            }
            if (place == "street" && ReciprocalVisitEnabled && !_mindLoopDone)
            {
                _mindLoopDone = true;
                SimChild live = world.Find("son") ?? (world.Children.Count > 0 ? world.Children[0] : null);
                if (live != null) RunVisitLoop(world, live, place);
            }
        }

        void RememberReturn(WorldSimulation world)
        {
            float curiosity = Curiosity(world);
            float hunger = MeanHunger(world);
            float signal = 0.45f + (curiosity - 0.5f) * 0.5f - hunger * 0.25f;
            if (signal < 0f) signal = 0f;
            if (signal > 1f) signal = 1f;
            LearnedOutingValue = LearnedOutingValue * 0.7f + signal * 0.3f;
            string id = MemoryId("return", world.DayIndex);
            string statement = "Came home from " + _loggedPlace + ". Later trips weigh this at " + LearnedOutingValue.ToString("0.00") + ".";
            for (int i = 0; i < world.Children.Count; i++)
            {
                SimChild child = world.Children[i];
                if (child?.State?.Library == null) continue;
                if (child.State.Library.GetOrNull(id) != null) continue;
                child.State.Library.AppendExperience(id, statement,
                    "from=" + _loggedPlace + "; learned=" + LearnedOutingValue.ToString("0.00"),
                    0.6f, world.TickCount, "household-outing");
            }
        }

        void AskAboutPlace(WorldSimulation world, string place)
        {
            if (world.Skeleton.Dialogue == null) return;
            if (ReciprocalVisitEnabled)
            {
                float shown = 1f;
                int n = 0;
                for (int i = 0; i < world.Children.Count; i++)
                {
                    if (world.Children[i]?.State == null) continue;
                    n++;
                    if (world.Children[i].State.BeliefAccuracy < shown)
                        shown = world.Children[i].State.BeliefAccuracy;
                }
                MentorAssist = n == 0 ? 1f : shown < 0.35f ? 1f : shown < 0.7f ? 0.55f : 0.2f;
                if (MentorAssist < 0.45f)
                {
                    world.Skeleton.LastLine = "Your turn.";
                    return;
                }
            }
            string prompt = "What should we look at at the " + place + "?";
            string spoken = world.Skeleton.Dialogue.Ask(
                world.Skeleton.Director, FamilySeats.Mother, world.TickCount, prompt, false, 1, false);
            if (!string.IsNullOrEmpty(spoken)) world.Skeleton.LastLine = spoken;
        }

        void RunVisitLoop(WorldSimulation world, SimChild live, string place)
        {
            _controlMind = AgentPersistentState.CreateNew(live.Spec);
            VisitPass(world, _controlMind, live.Spec.BirthSeed, place, adapt: false, recordTrace: false);
            VisitPass(world, live.State, live.Spec.BirthSeed, place, adapt: true, recordTrace: true);
            _probeAfterWake = false;
        }

        void VisitPass(WorldSimulation world, AgentPersistentState state, int birthSeed, string place, bool adapt, bool recordTrace)
        {
            if (state == null) return;
            float hunger = 0.2f;
            SimChild body = null;
            for (int i = 0; i < world.Children.Count; i++)
                if (world.Children[i].State == state) body = world.Children[i];
            if (body?.Body != null) hunger = body.Body.Hunger;
            var payload = new SensoryCanvasPayload();
            if (body?.Pose != null)
            {
                for (int i = 0; i < payload.ProprioceptivePose.Length && i < body.Pose.Length; i++)
                    payload.ProprioceptivePose[i] = body.Pose[i];
            }
            if (body?.Body != null)
            {
                payload.SemanticSignature[0] = body.Body.Energy;
                payload.SemanticSignature[1] = body.Body.Hunger;
                payload.SemanticSignature[2] = body.Body.Pain;
                payload.TactileForces[0] = body.Body.Pain;
            }
            if (body?.State?.Emotions != null)
                payload.SemanticSignature[3] = body.State.Emotions.Valence;
            payload.SpatialOccupancy[0] = body == null ? 0f : Math.Clamp(body.X * 0.1f, -1f, 1f);
            payload.SpatialOccupancy[2] = body == null ? 0f : Math.Clamp(body.Z * 0.1f, -1f, 1f);
            SharedMentalCanvas canvas = state.EnsureMentalCanvas();
            string canvasId = "outing:" + place;
            canvas.ObserveMultimodalReality(canvasId, place, "outing", body?.X ?? 0f, 0f, body?.Z ?? 0f,
                0.7f, 0.35f, 0f, world.CoordinateMilliseconds, payload, canvasId);

            HumanExpressionLibrary libraryOne = state.EnsureHumanExpression();
            var retrieved = libraryOne.Retrieve(world.TickCount, place, "household", false, 2);
            string externalId = "outing:" + place + ":external:day" + world.DayIndex;
            if (state.Library.GetOrNull(externalId) == null && retrieved.Count > 0)
            {
                state.Library.AppendExperience(externalId,
                    "External material, not an autobiographical event: " + retrieved[0].Statement,
                    "attribution=" + retrieved[0].Attribution + "; id=" + retrieved[0].Id,
                    retrieved[0].PriorProbability, world.TickCount, "library-I-external",
                    ExperienceOrigin.ExternalCommunicated, "external-narrative", "");
            }

            if (state.HybridWetware == null)
                state.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
            state.EnableCallosum();
            ArtificialCorpusCallosum callosum = state.Callosum;
            float before = callosum.DecoderAbsSum();
            int plasticBefore = state.HybridWetware.TotalPlasticityUpdates;
            float[] silicon = canvas.EncodeToCallosumVector(callosum.Dim);
            string rep = canvasId;
            long ms = world.CoordinateMilliseconds;
            callosum.StepBidirectional(state.HybridWetware, ms, silicon, WorldSimulation.Dt, rep);
            float[] back = callosum.ReadActiveWetwareToSiliconCopy();
            for (int i = 0; i < silicon.Length && i < back.Length; i++)
                silicon[i] = (float)Math.Tanh(silicon[i] * 0.5f + back[i] * 0.5f);
            canvas.ApplyWetwareCallosumFeedback(back, rep, callosum.LastWetwareCompleteness, ms);
            if (adapt && PlasticityEnabled && callosum.IsPlastic && callosum.LastWetwareCompleteness > 0f)
                callosum.TrainStep(silicon, 0.08f, callosum.ActiveW2SRepresentationId);
            float decoderDelta = callosum.DecoderAbsSum() - before;

            var context = new PreDecisionContext
            {
                Tick = world.TickCount,
                LocalTimeSeconds = world.SimSeconds,
                Goal = "notice " + place,
                Question = "what happened at " + place,
                Domain = "outing",
                Hunger = hunger,
                Curiosity = 0.55f,
                Uncertainty = 0.4f,
                WetwareSignal = state.HybridWetware.LastReadout
            };
            if (retrieved.Count > 0) context.RetrievedLibraryOneSources.Add(retrieved[0].Id);
            context.RetrievedLibraryThreeIds.Add(MemoryId(place, world.DayIndex));
            context.Affordances.Add(new AffordanceCue(1, 2, place, 1.1f, 1, 0, 0, false, false, 0.4f, 0.3f, 1f));
            context.Affordances.Add(new AffordanceCue(2, 3, "look-farther", 3.4f, 0, 0, 0, false, false, 0.4f, 0f, 0f));
            NavigationDecisionTrace trace = state.EnsureNavigation(0).RecordDecision(context, 4);
            float predicted = trace.PredictedSuccessChance;
            bool parentThere = world.Skeleton.Travel.ParentPresent;
            bool matched = parentThere == (predicted >= 0.5f);
            string consequenceId = "outing:" + place + ":consequence:day" + world.DayIndex;
            if (state.Library.GetOrNull(consequenceId) == null)
            {
                state.Library.AppendExperience(consequenceId,
                    "Consequence at " + place + ": parentPresent=" + parentThere + " prediction=" + predicted.ToString("0.00") + " matched=" + matched,
                    "canvas=" + canvasId + "; lived-consequence",
                    Math.Abs(predicted - (parentThere ? 1f : 0f)), world.TickCount, "household-outing-consequence");
            }
            if (adapt && PlasticityEnabled && state.HybridWetware.Mode == WetwareBridgeMode.ReciprocalPlastic)
                state.HybridWetware.ApplyExperiencedOutcome(trace.ExecutedActionId, consequenceId, matched, predicted);
            int plasticDelta = state.HybridWetware.TotalPlasticityUpdates - plasticBefore;

            string alt = trace.AlternativeCandidate != null
                ? trace.AlternativeCandidate.Statement + " score=" + trace.AlternativeCandidate.RelevanceScore.ToString("0.00")
                : "no alternative";
            string selected = trace.SelectedCandidate != null
                ? trace.SelectedCandidate.Statement + " score=" + trace.SelectedCandidate.RelevanceScore.ToString("0.00")
                : "none";

            if (!recordTrace)
            {
                ControlDecoderDelta = decoderDelta;
                ControlPlasticity = plasticDelta;
                TraceControl = "control perceive canvas=" + canvasId
                    + " | callosum packets=" + callosum.TotalPacketsSent
                    + " w2s=" + callosum.LastWetwareCompleteness.ToString("0.00")
                    + " decoderDelta=" + decoderDelta.ToString("0.000")
                    + " plasticity=" + plasticDelta
                    + " | L2 " + selected + " alt " + alt
                    + " | no dream, no weight training";
                return;
            }

            ExperimentalDecoderDelta = decoderDelta;
            ExperimentalPlasticity = plasticDelta;
            TracePerceive = "perceive " + place + " hunger=" + hunger.ToString("0.00") + " parent=" + parentThere;
            TraceCanvas = "canvas " + canvasId + " entities=" + canvas.CaptureReadOnlySnapshot().EntityCount;
            TraceCallosum = "callosum packets=" + callosum.TotalPacketsSent
                + " s2wComp=" + callosum.LastSiliconCompleteness.ToString("0.00")
                + " w2sComp=" + callosum.LastWetwareCompleteness.ToString("0.00")
                + " decoderDelta=" + decoderDelta.ToString("0.000")
                + (Math.Abs(decoderDelta) < 1e-5f ? " (null weight change)" : "")
                + " plasticity=" + plasticDelta;
            TraceLibraryI = retrieved.Count == 0
                ? "library-I retrieved nothing"
                : "library-I " + retrieved[0].Id + " attribution=" + retrieved[0].Attribution;
            TraceLibraryII = "library-II selected " + selected + " | alt " + alt;
            var lived = state.Library.GetOrNull(MemoryId(place, world.DayIndex));
            var ext = state.Library.GetOrNull(externalId);
            TraceLibraryIII = "library-III lived origin=" + (lived != null ? lived.Origin.ToString() : "missing")
                + " | external origin=" + (ext != null ? ext.Origin.ToString() : "missing")
                + " | consequence " + consequenceId;
            TraceDream = "dream pending until night; canvas " + canvasId;
            state.Library.NoteIdea("hyp:outing:" + place + ":day" + world.DayIndex,
                "Possibility still open: " + alt, 0.3f, world.TickCount, "library-II-evaluated");
        }

        public void RunUnfamiliarProbe(WorldSimulation world)
        {
            SimChild live = world.Find("son") ?? (world.Children.Count > 0 ? world.Children[0] : null);
            if (live == null) return;
            ExperimentalProbeScore = ProbeScore(live.State, world, "unfamiliar-dusk-stall");
            ControlProbeScore = _controlMind == null ? float.NaN : ProbeScore(_controlMind, world, "unfamiliar-dusk-stall");
            string note = float.IsNaN(ExperimentalProbeScore) || float.IsNaN(ControlProbeScore)
                ? "probe incomplete"
                : "exp " + ExperimentalProbeScore.ToString("0.00") + " control " + ControlProbeScore.ToString("0.00")
                    + " delta " + (ExperimentalProbeScore - ControlProbeScore).ToString("0.00");
            if (!float.IsNaN(ExperimentalProbeScore) && !float.IsNaN(ControlProbeScore)
                && Math.Abs(ExperimentalProbeScore - ControlProbeScore) < 0.02f)
                note += " (null transfer)";
            TraceWake = "unfamiliar dusk-stall | " + note
                + " | mentorAssist=" + MentorAssist.ToString("0.00");
        }

        static float ProbeScore(AgentPersistentState state, WorldSimulation world, string situation)
        {
            if (state == null) return float.NaN;
            var context = new PreDecisionContext
            {
                Tick = world.TickCount + 1,
                LocalTimeSeconds = world.SimSeconds,
                Goal = "face " + situation,
                Question = situation,
                Domain = "unfamiliar",
                Curiosity = 0.5f,
                Uncertainty = 0.7f,
                VariationNonce = 9,
                WetwareSignal = state.HybridWetware != null ? state.HybridWetware.LastReadout : default
            };
            context.RetrievedLibraryThreeIds.Add("outing:street:day" + world.DayIndex);
            context.Affordances.Add(new AffordanceCue(7, 4, situation, 2.8f, 0, 0, 0, false, false, 0.2f, 0f, 0f));
            context.Affordances.Add(new AffordanceCue(1, 2, "street", 1.1f, 1, 0, 0, false, true, 0.4f, 0.3f, 1f));
            NavigationDecisionTrace trace = state.EnsureNavigation(0).RecordDecision(context, 4);
            return trace.SelectedCandidate != null ? trace.SelectedCandidate.RelevanceScore : float.NaN;
        }

        public void NoteDreamReplay(string canvasId, string alternative)
        {
            TraceDream = "dream reconstructed canvas " + canvasId + " reconsidered " + alternative;
            _probeAfterWake = true;
        }

        static string ActivityFor(string place, FamilyTravel travel)
        {
            if (place == "street") return travel.Stroller ? "stroller along the street" : "walking the street";
            if (place == "store") return "store visit";
            if (place == "playground") return "playground";
            return place;
        }

        static int YoungerStage(WorldSimulation world)
        {
            if (world.Skeleton == null) return 0;
            int younger = (int)world.Skeleton.Motors[FamilySeats.Son].Stage;
            int daughter = (int)world.Skeleton.Motors[FamilySeats.Daughter].Stage;
            return daughter < younger ? daughter : younger;
        }

        static float Curiosity(WorldSimulation world)
        {
            float sum = 0f;
            int n = 0;
            for (int i = 0; i < world.Children.Count; i++)
            {
                InfantState infant = world.Children[i]?.State?.Infant;
                if (infant == null) continue;
                sum += infant.PersistentCuriosity;
                n++;
            }
            return n == 0 ? 0.5f : sum / n;
        }

        static float MeanHunger(WorldSimulation world)
        {
            float sum = 0f;
            int n = 0;
            for (int i = 0; i < world.Children.Count; i++)
            {
                if (world.Children[i]?.Body == null) continue;
                sum += world.Children[i].Body.Hunger;
                n++;
            }
            return n == 0 ? 0f : sum / n;
        }

        static float WeatherC(WorldSimulation world)
        {
            if (world.Elements == null || world.Children.Count == 0) return 20f;
            SimChild child = world.Children[0];
            world.Elements.CellAt(child.X, child.Z, WorldSimulation.HalfExtent, out int cx, out int cy);
            int index = world.Elements.Index(cx, cy);
            if (index < 0 || index >= world.Elements.Temperature.Length) return 20f;
            return world.Elements.Temperature[index];
        }

        static float DayClock(float simSeconds)
        {
            float span = WorldSimulation.DayLength;
            float day = span <= 0f ? 0f : simSeconds % span;
            return day < 0f ? day + span : day;
        }

        void Push(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            if (Log.Count >= LogCapacity) Log.RemoveAt(0);
            Log.Add(line);
        }
    }
}
