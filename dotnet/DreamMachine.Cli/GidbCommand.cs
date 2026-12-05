using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DreamMachine.Experiment;
using DreamMachine.Util;

namespace DreamMachine.Cli
{
    static class GidbCommand
    {
        const int Seeds = 32;
        const InquiryAccess Full = InquiryAccess.Learning | InquiryAccess.Mentorship |
            InquiryAccess.Reflection | InquiryAccess.Retrieval;

        public static int Run(string[] args)
        {
            if (args.Length != 2 || args[0] != "--gidb" || string.IsNullOrWhiteSpace(args[1]))
            {
                Console.Error.WriteLine("Usage: --gidb <output-directory>");
                return 2;
            }

            var conditions = new[]
            {
                ("full", Full),
                ("frozen", Full & ~InquiryAccess.Learning),
                ("no-mentor", Full & ~InquiryAccess.Mentorship),
                ("no-reflection", Full & ~InquiryAccess.Reflection),
                ("no-retrieval", Full & ~InquiryAccess.Retrieval)
            };
            var trials = new List<IList<string>>();
            var evidence = new List<IList<string>>();
            var events = new List<IList<string>>();
            foreach (var (name, access) in conditions)
            {
                int retained = 0, transferred = 0;
                for (int seed = 1; seed <= Seeds; seed++)
                {
                    var room = new LatchRoomSimulation(seed, access);
                    room.RunTicks(LatchRoomSimulation.EndTick);
                    var feedback = room.Trace.Where(evt => evt.Kind == RoomEventKind.Feedback).ToArray();
                    var training = feedback.Where(evt => evt.Tick < LatchRoomSimulation.NightTick &&
                                                        evt.Object == RoomObject.Latch).ToArray();
                    var nextDay = feedback.Single(evt => evt.Tick >= LatchRoomSimulation.WakeTick && !evt.Transfer);
                    var transfer = feedback.Single(evt => evt.Transfer);

                    string Loss(RoomEvent evt)
                    {
                        float error = room.Trace[evt.ParentId.Value - 1].Prediction.Value - (evt.Effect.Value ? 1f : 0f);
                        return CsvTable.Format(error * error);
                    }

                    if (nextDay.Effect.Value) retained++;
                    if (transfer.Effect.Value) transferred++;
                    trials.Add(new[]
                    {
                        name, seed.ToString(), room.TickCount.ToString(),
                        feedback.Count(evt => evt.Tick < LatchRoomSimulation.NightTick).ToString(),
                        training.Length.ToString(), training.Count(evt => evt.Effect.Value).ToString(),
                        training.Length == 0 ? "" : Loss(training[0]),
                        training.Length == 0 ? "" : Loss(training[training.Length - 1]),
                        room.Trace.Count(evt => evt.Kind == RoomEventKind.TeacherDemonstration).ToString(),
                        Flag(room.Trace.Any(evt => evt.Kind == RoomEventKind.Hypothesis)),
                        Flag(nextDay.Effect.Value), Loss(nextDay), Flag(transfer.Effect.Value), Loss(transfer)
                    });
                    foreach (var evt in room.Trace)
                        events.Add(new[]
                        {
                            name, seed.ToString(), evt.Id.ToString(), evt.Tick.ToString(), evt.Kind.ToString(),
                            evt.Object?.ToString(), evt.Action?.ToString(), evt.ParentId?.ToString(),
                            evt.Prediction.HasValue ? CsvTable.Format(evt.Prediction.Value) : "",
                            evt.Effect.HasValue ? Flag(evt.Effect.Value) : "", evt.Position?.ToString(), Flag(evt.Transfer)
                        });
                    foreach (var record in room.InquiryHistory.Beliefs.Values.OrderBy(record => record.Id, StringComparer.Ordinal))
                    foreach (var entry in record.Appendices)
                        evidence.Add(new[]
                        {
                            name, seed.ToString(), record.Id, record.Kind, record.Source, entry.Timestamp.ToString(),
                            entry.OldStatement, entry.NewStatement, entry.Evidence
                        });
                }
                Console.WriteLine($"{name}  next day {retained}/{Seeds}  relocation {transferred}/{Seeds}");
            }

            CsvTable.Write(Path.Combine(args[1], "gidb_trials.csv"), new[]
            {
                "condition", "seed", "end_tick", "day_attempts", "latch_attempts", "latch_successes",
                "first_latch_brier", "last_latch_brier", "mentor_trials", "reflection_hypothesis",
                "retention_success", "retention_brier", "transfer_success", "transfer_brier"
            }, trials);
            CsvTable.Write(Path.Combine(args[1], "gidb_events.csv"), new[]
            {
                "condition", "seed", "event_id", "tick", "kind", "object", "action", "parent_id",
                "prediction", "effect", "position", "transfer"
            }, events);
            CsvTable.Write(Path.Combine(args[1], "gidb_library.csv"), new[]
            {
                "condition", "seed", "record_id", "kind", "source", "tick", "prior_statement", "statement", "evidence"
            }, evidence);
            return 0;
        }

        static string Flag(bool value) => value ? "1" : "0";
    }
}
