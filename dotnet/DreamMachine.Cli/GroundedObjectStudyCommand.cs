using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Util;
using DreamMachine.Wetware;

namespace DreamMachine.Cli
{
    static class GroundedObjectStudyCommand
    {
        enum Treatment { Multimodal, VisualOnly, AuditoryOnly, PhysicalOnly, MentorGuided, DividedAttention,
            ExperienceDisabled, OutcomeLearningDisabled, MemoryMasked, FrozenWetware, PlasticWetware }

        const int Seat = FamilySeats.Son;
        const int Opportunities = 18;

        public static int Run(string output)
        {
            Directory.CreateDirectory(output);
            var attempts = new List<IList<string>>();
            var probes = new List<IList<string>>();
            for (int seed = 5410; seed < 5422; seed++)
            foreach (var treatment in Enum.GetValues<Treatment>()) RunPair(seed, treatment, attempts, probes);
            CsvTable.Write(Path.Combine(output, "training.csv"), new[] { "seed", "condition", "trial", "channels", "encoded",
                "outcome_recorded", "actual_retained", "predicted", "squared_error", "assistance" }, attempts);
            CsvTable.Write(Path.Combine(output, "held-out.csv"), new[] { "seed", "condition", "checkpoint", "probe",
                "elapsed_ticks", "actual_age_days", "attention_encodings", "observed_outcomes", "correct_index", "choice",
                "max_forecast", "margin", "target_brier", "foil_brier", "reciprocal_updates", "outcome" }, probes);
            return 0;
        }

        static void RunPair(int seed, Treatment treatment, List<IList<string>> attempts, List<IList<string>> probes)
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, seed);
            if (!world.EnableHouseholdLife()) throw new InvalidOperationException("Object study expects the founding family.");
            world.EnableLifetimeDevelopment();
            var agent = world.Find("son").State;
            if (treatment == Treatment.FrozenWetware || treatment == Treatment.PlasticWetware)
                agent.EnableHybridWetware(treatment == Treatment.PlasticWetware ? WetwareBridgeMode.ReciprocalPlastic : WetwareBridgeMode.FrozenWetware, 32);
            ObjectSenses senses = treatment switch
            {
                Treatment.VisualOnly => ObjectSenses.Visual,
                Treatment.AuditoryOnly => ObjectSenses.Sound,
                Treatment.PhysicalOnly => ObjectSenses.Touch,
                Treatment.MentorGuided => ObjectSenses.Visual | ObjectSenses.Sound,
                _ => ObjectSenses.Visual | ObjectSenses.Sound | ObjectSenses.Touch
            };
            byte[] before = world.CaptureCheckpoint();

            for (int index = 0; index < Opportunities; index++)
            {
                int track = 100 + index;
                var apparatus = Apparatus.Create(seed, index, (seed + index) % 2 == 0, heldOut: false, decoy: false);
                var percept = apparatus.Observe(senses);
                bool admitted = false;
                for (int sample = 0; sample < 4; sample++)
                {
                    world.Tick();
                    if (treatment == Treatment.ExperienceDisabled) continue;
                    int fixation = treatment == Treatment.DividedAttention && sample % 2 != 0 ? track + 90 : track;
                    admitted |= world.ObserveObjectAttention(Seat, fixation, percept, .83f);
                }
                var forecast = world.ForecastObjectEffect(Seat, ObjectTrial.KeepDroppedItem, percept);
                var result = apparatus.Execute();
                bool observed = result.Perceive(senses);
                world.Tick();
                bool learned = treatment != Treatment.OutcomeLearningDisabled && world.ObserveObjectEffect(Seat, track,
                    ObjectTrial.KeepDroppedItem, percept, observed, .86f, forecast, assisted: treatment == Treatment.MentorGuided);
                attempts.Add(new[] { N(seed), treatment.ToString(), N(index), senses.ToString(), B(admitted), B(learned),
                    B(result.Retained), F(forecast.Forecast), F(Error(forecast.Forecast, result.Retained)),
                    treatment == Treatment.MentorGuided ? "mentor" : "none" });
                world.RunTicks(13);
            }
            for (int i = 0; i < 20 && world.DayIndex == 0; i++) world.AdvanceLifetime(1, 128, 1000);
            if (world.DayIndex != 1) throw new InvalidOperationException("Could not reach the reserved post-sleep probe.");
            byte[] after = world.CaptureCheckpoint();
            Probe(WorldSimulation.RestoreCheckpoint(before), "early", seed, treatment, senses, probes);
            Probe(WorldSimulation.RestoreCheckpoint(after), "after-sleep", seed, treatment, senses, probes);
        }

        static void Probe(WorldSimulation world, string checkpoint, int seed, Treatment treatment, ObjectSenses senses,
            List<IList<string>> probes)
        {
            var agent = world.Find("son").State;
            if (treatment == Treatment.MemoryMasked) agent.LibraryMasks |= LibraryAblationMask.MaskLibraryThree;
            for (int probe = 0; probe < 6; probe++)
            {
                var target = Apparatus.Create(seed * 11, 30 + probe, true, true, false);
                // Two probes have a deep-looking foil that loses its cargo at a tilt.
                var foil = Apparatus.Create(seed * 17, 42 + probe, false, true, probe >= 4);
                int correct = (seed + probe) % 2;
                var targetPercept = target.Observe(senses);
                var foilPercept = foil.Observe(senses);
                var candidates = correct == 0 ? new[] { targetPercept, foilPercept } : new[] { foilPercept, targetPercept };
                // The scorer executes the fixtures after the learner has committed its selection.
                int selected = world.ChooseObjectForAction(Seat, ObjectTrial.KeepDroppedItem, candidates, out float best, out float margin);
                bool targetEffect = target.Execute().Retained, foilEffect = foil.Execute().Retained;
                int scoredTarget = targetEffect == foilEffect ? -1 : targetEffect ? correct : 1 - correct;
                float pTarget = world.ForecastObjectEffect(Seat, ObjectTrial.KeepDroppedItem, targetPercept).Forecast;
                float pFoil = world.ForecastObjectEffect(Seat, ObjectTrial.KeepDroppedItem, foilPercept).Forecast;
                probes.Add(new[] { N(seed), treatment.ToString(), checkpoint, N(probe), N(world.TickCount), F(agent.Physiology.AgeDays),
                    N(agent.ObjectAttention.Encoded), N(agent.ObjectAttention.ObservedOutcomes), N(scoredTarget), N(selected),
                    F(best), F(margin), F(Error(pTarget, targetEffect)), F(Error(pFoil, foilEffect)),
                    N(agent.HybridWetware?.TotalPlasticityUpdates ?? 0),
                    selected < 0 ? "abstained" : selected == scoredTarget ? "correct" : "incorrect" });
            }
        }

        readonly struct BeadResult
        {
            readonly float _lastX, _rim;
            readonly bool _contactInCollector;
            readonly float _collectorImpact;

            public BeadResult(float lastX, float rim, bool contactInCollector, float collectorImpact)
            {
                _lastX = lastX;
                _rim = rim;
                _contactInCollector = contactInCollector;
                _collectorImpact = collectorImpact;
            }

            public bool Retained => !_contactInCollector && MathF.Abs(_lastX) < _rim;

            // Final sight locates the bead, a tactile sweep can locate it in the collector,
            // and a second impact below the fixture is audible. Each is an observation of the result.
            public bool Perceive(ObjectSenses senses)
            {
                if ((senses & ObjectSenses.Visual) != 0) return MathF.Abs(_lastX) < _rim;
                if ((senses & ObjectSenses.Touch) != 0) return !_contactInCollector;
                return _collectorImpact < .30f;
            }
        }

        readonly struct Apparatus
        {
            readonly float _radius, _depth, _sideOpening, _tilt, _tapDecay, _color, _roundness, _dropOffset;

            Apparatus(float radius, float depth, float sideOpening, float tilt, float tapDecay, float color, float roundness, float dropOffset)
            {
                _radius = radius; _depth = depth; _sideOpening = sideOpening; _tilt = tilt;
                _tapDecay = tapDecay; _color = color; _roundness = roundness; _dropOffset = dropOffset;
            }

            public static Apparatus Create(int seed, int exemplar, bool deep, bool heldOut, bool decoy)
            {
                var rng = new SeededRandom(seed + exemplar * 53);
                return new Apparatus(rng.Range(.08f, .12f), deep || decoy ? rng.Range(.060f, .090f) : rng.Range(.004f, .018f),
                    decoy ? .022f : 0f, heldOut ? rng.Range(2.5f, 3.5f) : rng.Range(2f, 3f), rng.Range(3f, 5f),
                    heldOut ? rng.Range(.10f, .44f) : rng.Range(.60f, .95f), rng.Range(.15f, .9f), rng.Range(-.015f, .015f));
            }

            public ObjectPercept Observe(ObjectSenses channels)
            {
                // Two sight depths, a spring probe's travel before contact, and a decaying tap envelope.
                float rim = SurfaceHeight(_radius), center = SurfaceHeight(0f);
                float travel = 0f;
                while (travel < .10f && rim - travel > center) travel += .005f;
                float ring = 0f;
                for (int sample = 0; sample < 10; sample++)
                    ring += MathF.Abs(MathF.Sin(sample * 1.15f)) * MathF.Exp(-_tapDecay * sample * .05f) / 5f;
                var visual = new SensoryFeatureCue(_color, .35f, 1f - _color, _radius * 5f, _roundness);
                return new ObjectPercept(channels, visual, (rim - center) * 10f, travel * 10f, ring);
            }

            float SurfaceHeight(float x) => MathF.Abs(x) >= _radius ? 0f : -_depth;

            public BeadResult Execute()
            {
                const float dt = .005f, bead = .012f;
                float y = .10f, x = _dropOffset, vy = 0f, vx = 0f;
                for (int step = 0; step < 176; step++)
                {
                    vy -= 9.81f * dt;
                    y += vy * dt;
                    float bottom = SurfaceHeight(x) + bead;
                    if (y < bottom && MathF.Abs(x) < _radius)
                    {
                        y = bottom;
                        vy = -vy * .18f;
                        vx += _tilt * dt;
                    }
                    x += vx * dt;
                    if (MathF.Abs(x) < _radius - bead) continue;
                    // Low rims and breaks do not stop the rolling bead.
                    if (y - bead >= -.021f || _sideOpening >= bead)
                    {
                        // After escaping, the bead falls to the lower collector.
                        float impact = MathF.Sqrt(vy * vy + 2f * 9.81f * MathF.Max(.01f, y + .13f));
                        return new BeadResult(MathF.CopySign(_radius + bead, x), _radius, true, impact);
                    }
                    x = MathF.CopySign(_radius - bead - .0001f, x);
                    vx *= -.23f;
                }
                return new BeadResult(x, _radius, false, 0f);
            }
        }

        static float Error(float p, bool correct) { float e = p - (correct ? 1f : 0f); return e * e; }
        static string F(float value) => CsvTable.Format(value);
        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
        static string B(bool value) => value ? "1" : "0";
    }
}
