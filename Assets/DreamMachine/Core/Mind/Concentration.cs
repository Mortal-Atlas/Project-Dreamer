using System;
using System.Collections.Generic;
using DreamMachine.Sim;
using DreamMachine.Util;

namespace DreamMachine.Mind
{
    public enum ResistanceMode { None, Fixed, Adaptive }
    public enum CompetingThought { AlternativeGoal, RememberedOutcome, Doubt, Impulse }
    public enum ConcentrationResponse { Reorient, Rehearse, SwitchGoal, VerifyCue }

    /// <summary>A bounded interruption at a voluntary choice, with feedback from the attempted task.</summary>
    public sealed class Concentration
    {
        public ResistanceMode Mode { get; private set; }
        public int Interruptions { get; private set; }
        public int ActionOutcomes { get; private set; }
        public int SuccessfulOutcomes { get; private set; }
        public int DelayTicks { get; private set; }
        public ConcentrationResponse LastResponse { get; private set; }
        public CompetingThought LastThought { get; private set; }
        public int LastMemory { get; private set; } = -1;

        int _next, _started, _due, _item = -1, _inFlight = -1;
        HomeActivity _activity;
        readonly int[] _tries = new int[4];
        readonly int[] _successes = new int[4];

        public Concentration(ResistanceMode mode)
        {
            SetMode(mode);
        }

        public void SetMode(ResistanceMode mode)
        {
            if ((uint)mode > (uint)ResistanceMode.Adaptive) throw new ArgumentOutOfRangeException(nameof(mode));
            if (Mode != mode) Cancel();
            Mode = mode;
        }

        internal bool HasPending => _item >= 0;

        internal bool Divert(int tick, int seed, int item, HomeActivity activity, float goalScore,
            int alternative, HomeActivity alternateActivity, float alternateScore, int memory, bool doubt, float energy)
        {
            if (Mode == ResistanceMode.None || tick < _next || alternative < 0 || energy < .36f) return false;
            _next = tick + 150;
            int source = (int)((uint)(seed + Interruptions) % 4);
            LastThought = source == 0 ? CompetingThought.AlternativeGoal :
                source == 1 && memory >= 0 ? CompetingThought.RememberedOutcome :
                source == 2 && doubt ? CompetingThought.Doubt : CompetingThought.Impulse;
            LastMemory = LastThought is CompetingThought.RememberedOutcome or CompetingThought.Doubt ? memory : -1;
            LastResponse = Mode == ResistanceMode.Fixed ? ConcentrationResponse.Reorient :
                alternateScore >= goalScore - .10f && LastThought == CompetingThought.AlternativeGoal
                    ? ConcentrationResponse.SwitchGoal :
                    activity == HomeActivity.Sort && doubt && WorthVerifying()
                        ? ConcentrationResponse.VerifyCue : ChooseRecovery(seed);
            bool switching = LastResponse == ConcentrationResponse.SwitchGoal;
            _item = switching ? alternative : item;
            _activity = switching ? alternateActivity : activity;
            int delay = Mode == ResistanceMode.Fixed ? 10 : LastResponse == ConcentrationResponse.Rehearse ? 8 : 4;
            _started = tick;
            _due = tick + delay;
            Interruptions++;
            return true;
        }

        ConcentrationResponse ChooseRecovery(int seed)
        {
            int first = seed & 1, second = 1 - first;
            if (_tries[first] == 0) return (ConcentrationResponse)first;
            if (_tries[second] == 0) return (ConcentrationResponse)second;
            float firstRate = (1f + _successes[first]) / (2f + _tries[first]);
            float secondRate = (1f + _successes[second]) / (2f + _tries[second]);
            return (ConcentrationResponse)(firstRate >= secondRate ? first : second);
        }

        internal int Take(int tick, out HomeActivity activity)
        {
            activity = _activity;
            if (_item < 0 || tick < _due) return -1;
            int item = _item;
            _item = -1;
            DelayTicks += tick - _started;
            return item;
        }

        internal void BeginAction(int item) => _inFlight = item;

        bool WorthVerifying()
        {
            int check = (int)ConcentrationResponse.VerifyCue;
            return _tries[check] < 2 || _successes[check] * 2 >= _tries[check];
        }

        internal bool ShouldVerifyCue(int item, bool contradictsMemory) =>
            _inFlight == item && LastResponse == ConcentrationResponse.VerifyCue ||
            contradictsMemory && _successes[(int)ConcentrationResponse.VerifyCue] > 0 && WorthVerifying();

        internal void Cancel()
        {
            _item = -1;
            _inFlight = -1;
        }

        internal void ObserveOutcome(int item, bool success)
        {
            if (_inFlight < 0 || item != _inFlight) return;
            _inFlight = -1;
            ActionOutcomes++;
            _tries[(int)LastResponse]++;
            if (!success) return;
            SuccessfulOutcomes++;
            _successes[(int)LastResponse]++;
        }

        internal Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            ["mode"] = (int)Mode, ["next"] = _next, ["started"] = _started, ["due"] = _due, ["item"] = _item,
            ["activity"] = (int)_activity, ["flight"] = _inFlight, ["thought"] = (int)LastThought,
            ["response"] = (int)LastResponse, ["memory"] = LastMemory, ["interruptions"] = Interruptions,
            ["outcomes"] = ActionOutcomes, ["successes"] = SuccessfulOutcomes, ["delay"] = DelayTicks,
            ["tries"] = _tries, ["wins"] = _successes
        };

        internal static Concentration FromData(Dictionary<string, object> data)
        {
            var focus = new Concentration((ResistanceMode)MiniJson.AsInt(data["mode"]))
            {
                _next = MiniJson.AsInt(data["next"]), _started = MiniJson.AsInt(data["started"]), _due = MiniJson.AsInt(data["due"]),
                _item = MiniJson.AsInt(data["item"]), _activity = (HomeActivity)MiniJson.AsInt(data["activity"]),
                _inFlight = MiniJson.AsInt(data["flight"]), LastThought = (CompetingThought)MiniJson.AsInt(data["thought"]),
                LastResponse = (ConcentrationResponse)MiniJson.AsInt(data["response"]), LastMemory = MiniJson.AsInt(data["memory"]),
                Interruptions = MiniJson.AsInt(data["interruptions"]), ActionOutcomes = MiniJson.AsInt(data["outcomes"]),
                SuccessfulOutcomes = MiniJson.AsInt(data["successes"]), DelayTicks = MiniJson.AsInt(data["delay"])
            };
            var tries = MiniJson.AsArray(data["tries"]);
            var wins = MiniJson.AsArray(data["wins"]);
            for (int i = 0; i < Math.Min(focus._tries.Length, Math.Min(tries.Count, wins.Count)); i++)
            {
                focus._tries[i] = MiniJson.AsInt(tries[i]);
                focus._successes[i] = MiniJson.AsInt(wins[i]);
            }
            return focus;
        }
    }
}
