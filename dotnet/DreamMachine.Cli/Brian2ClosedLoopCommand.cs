using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using DreamMachine.Libraries;
using DreamMachine.Util;
using DreamMachine.Wetware;

namespace DreamMachine.Cli
{
    static class Brian2ClosedLoopCommand
    {
        enum Condition { Baseline, Frozen, Plastic, Disconnected, Shuffled }
        const string Question = "course-correction";

        sealed class ProcessSubstrate : IBatchedNeuralSubstrateBackend, IDisposable
        {
            readonly Process _process;
            readonly float[] _rates = new float[4];
            public int Neurons => 4;
            public int Connections => 0;
            public long ElapsedMilliseconds { get; private set; }
            public int SpikesLastStep { get; private set; }
            public bool Plastic { get; private set; }
            public long PeakMemory => (long)MiniJson.AsDouble(Send(new Dictionary<string, object> { ["op"] = "memory" })["bytes"]);

            public ProcessSubstrate(string python, string script)
            {
                var info = new ProcessStartInfo(python)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                info.ArgumentList.Add("-u");
                info.ArgumentList.Add(script);
                _process = Process.Start(info) ?? throw new InvalidOperationException("The Brian2 worker did not start.");
                _process.ErrorDataReceived += (_, line) => { if (line.Data != null) Console.Error.WriteLine(line.Data); };
                _process.BeginErrorReadLine();
            }

            public void Reset(bool plastic)
            {
                Send(new Dictionary<string, object> { ["op"] = "reset" });
                ElapsedMilliseconds = 0;
                SpikesLastStep = 0;
                Array.Clear(_rates, 0, _rates.Length);
                Plastic = plastic;
            }

            public void StepMillisecond(float body, float sensory, float cultural, float social) =>
                StepMilliseconds(1, body, sensory, cultural, social);

            public int StepMilliseconds(int steps, float body, float sensory, float cultural, float social)
            {
                var result = Send(new Dictionary<string, object>
                {
                    ["op"] = "step", ["ms"] = steps, ["drive"] = new List<object> { body, sensory, cultural, social }
                });
                var rates = MiniJson.AsArray(result["rates"]);
                if (rates.Count != _rates.Length) throw new InvalidDataException("Unexpected Brian2 population count.");
                for (int i = 0; i < _rates.Length; i++) _rates[i] = MiniJson.AsFloat(rates[i]);
                ElapsedMilliseconds += steps;
                SpikesLastStep = MiniJson.AsInt(result["spikes"]);
                return SpikesLastStep;
            }

            public float PopulationRate(int population) => _rates[population];

            public void ApplyOutcome(float outcome)
            {
                if (Plastic) Send(new Dictionary<string, object> { ["op"] = "outcome", ["value"] = outcome });
            }

            public byte[] CaptureState() => throw new NotSupportedException("The isolated Brian2 process does not write world checkpoints.");

            Dictionary<string, object> Send(Dictionary<string, object> packet)
            {
                _process.StandardInput.WriteLine(MiniJson.Stringify(packet));
                _process.StandardInput.Flush();
                string line = _process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
                if (line == null) throw new EndOfStreamException("The Brian2 worker exited before sending a readout.");
                var result = MiniJson.AsObject(MiniJson.Parse(line));
                if (result.TryGetValue("error", out object error)) throw new InvalidDataException(MiniJson.AsString(error));
                return result;
            }

            public void Dispose()
            {
                _process.StandardInput.Close();
                if (!_process.WaitForExit(2000)) _process.Kill();
                _process.Dispose();
            }
        }

        public static int Run(string output, string python, string script)
        {
            Directory.CreateDirectory(output);
            var rows = new List<IList<string>>();
            var total = Stopwatch.StartNew();
            using var substrate = new ProcessSubstrate(python, script);
            for (int seed = 410; seed < 414; seed++)
            foreach (var condition in Enum.GetValues<Condition>())
                RunTrial(seed, condition, substrate, rows);
            CsvTable.Write(Path.Combine(output, "brian2-closed-loop.csv"), new[] { "seed", "condition", "tick", "phase",
                "observed_context", "ark_choice", "selected", "changed", "success", "spikes", "verification_drive",
                "exploration_bias", "outcome_updates", "decision_ms" }, rows);
            File.WriteAllText(Path.Combine(output, "brian2-resources.txt"),
                FormattableString.Invariant($"Wall seconds {total.Elapsed.TotalSeconds:F2}\nBrian2 peak working set bytes {substrate.PeakMemory}\n"));
            return 0;
        }

        static void RunTrial(int seed, Condition condition, ProcessSubstrate substrate, List<IList<string>> rows)
        {
            bool plastic = condition == Condition.Plastic;
            substrate.Reset(plastic);
            var mode = condition switch
            {
                Condition.Baseline => WetwareBridgeMode.SiliconOnly,
                Condition.Disconnected => WetwareBridgeMode.DisconnectedWetware,
                Condition.Plastic => WetwareBridgeMode.ReciprocalPlastic,
                _ => WetwareBridgeMode.FrozenWetware
            };
            var bridge = new ReciprocalWetwareBridge("inquiry", seed, mode, substrate, WetwareBackendKind.Brian2Experiment);
            var history = new LibraryThree();
            var previous = new List<WetwareReadoutSignal>(8);
            var shuffle = new SeededRandom(seed ^ 0x81A2);
            for (int tick = 0; tick < 28; tick++)
            {
                var timer = Stopwatch.StartNew();
                bool context = ((seed + tick * 7) & 3) < 2;
                var options = new[] { new InquiryOption(0, context ? 1 : 0, .04f), new InquiryOption(1, context ? 1 : 0, .04f) };
                var primary = ReflectiveInquiry.Plan(history, Question, options, InquiryStrategy.AdaptiveInformation,
                    ReflectiveAccess.All, tick);
                var alternate = ReflectiveInquiry.Plan(history, Question, new[] { options[1 - primary.Option.Action] },
                    InquiryStrategy.AdaptiveInformation, ReflectiveAccess.All, 0);
                bridge.Advance(.024f, .72f, .06f, .04f, context ? .96f : .22f,
                    .32f, primary.Forecast, primary.Uncertainty, 0f);
                var measured = bridge.ComputeReadout(tick);
                var readout = condition == Condition.Shuffled
                    ? previous.Count == 0 ? default : previous[shuffle.NextInt(previous.Count)]
                    : measured;
                if (previous.Count == 8) previous.RemoveAt(0);
                previous.Add(measured);
                float informationBonus = readout.Active
                    ? .35f * readout.VerificationDrive * alternate.Uncertainty + readout.ExplorationBias
                    : 0f;
                var selected = informationBonus > 0f && primary.Forecast - alternate.Forecast < informationBonus ? alternate : primary;
                // The environment evaluates the selected attempt after planning. The bridge receives only its observed consequence.
                bool criterion = context ^ (tick >= 12);
                bool success = selected.Option.Action == (criterion ? 1 : 0);
                if ((seed + tick * 3) % 11 == 0) success = !success;
                bool probe = tick >= 24;
                if (!probe)
                {
                    ReflectiveInquiry.Complete(history, Question, selected, success, tick, "observed mechanism response");
                    bridge.ApplyExperiencedOutcome(selected.Option.Action, "phase4:effects:" + Question, success, selected.Forecast);
                }
                rows.Add(new[] { N(seed), condition.ToString(), N(tick), probe ? "held-out" : tick < 12 ? "acquire" : "reversal",
                    context ? "1" : "0", N(primary.Option.Action), N(selected.Option.Action),
                    primary.Option.Action == selected.Option.Action ? "0" : "1", success ? "1" : "0", N(substrate.SpikesLastStep),
                    CsvTable.Format(readout.VerificationDrive), CsvTable.Format(readout.ExplorationBias),
                    N(bridge.TotalPlasticityUpdates), CsvTable.Format((float)timer.Elapsed.TotalMilliseconds) });
            }
        }

        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
