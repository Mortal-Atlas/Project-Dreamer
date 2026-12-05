using System;

namespace DreamMachine.Experiment
{
    [Flags]
    public enum InquiryChannels { Knowledge = 1, Generation = 2, Autobiography = 4, Communication = 8, Consolidation = 16, All = 31 }

    internal enum Affordance { Reference, Traverse, Test, Inspect }

    // These four relations are observable. The mechanism's rule and feasibility are evaluator-side.
    [Flags]
    internal enum Relations { None = 0, Reference = 1, Progress = 2, Warning = 4, Feedback = 8 }

    internal interface IRelationalWorld
    {
        Relations Observe();
        bool Act(Affordance action);
    }

    internal sealed class RelayMechanism : IRelationalWorld
    {
        readonly Affordance _changedTool;
        readonly int _delay, _warningPhase;
        bool _latched, _aligned;
        int _releaseAt, _tick;

        internal RelayMechanism(int seed, bool changed)
        {
            _changedTool = changed ? Affordance.Inspect : Affordance.Traverse;
            _delay = 1 + seed % 3;
            _warningPhase = seed % 5;
        }

        public Relations Observe() => (_latched ? Relations.Reference : Relations.None) |
            (_aligned ? Relations.Progress : Relations.None) |
            (_tick % 5 == _warningPhase ? Relations.Warning : Relations.None) |
            (_releaseAt > 0 ? Relations.Feedback : Relations.None);

        public bool Act(Affordance action)
        {
            _tick++;
            if (_releaseAt > 0 && _tick >= _releaseAt) return true;
            if (action == Affordance.Reference) _latched = true;
            else if (action == _changedTool) _aligned = _latched;
            else if (action == Affordance.Test)
            {
                if (_aligned && _latched && _releaseAt == 0) _releaseAt = _tick + _delay;
                else if (_releaseAt == 0) _latched = false;
            }
            return false;
        }
    }

    internal sealed class CrossingRoute : IRelationalWorld
    {
        readonly bool _blocked;
        readonly int _warningPhase;
        int _place, _tick;
        bool _mapped;

        internal CrossingRoute(int seed, bool blocked)
        {
            _blocked = blocked;
            _warningPhase = seed % 7;
        }

        public Relations Observe() => (_mapped ? Relations.Reference : Relations.None) |
            (_place == 2 ? Relations.Progress : Relations.None) |
            (_place == 1 || _tick % 7 == _warningPhase ? Relations.Warning : Relations.None);

        public bool Act(Affordance action)
        {
            _tick++;
            if (action == Affordance.Reference) _mapped = true;
            if (action == Affordance.Traverse) _place = _mapped ? 2 : 1;
            if (action == Affordance.Inspect && _place == 1) _place = 0;
            if (action != Affordance.Test) return false;
            if (_place == 2 && !_blocked) return true;
            if (_place == 1) { _place = 0; _mapped = false; }
            return false;
        }
    }
}
