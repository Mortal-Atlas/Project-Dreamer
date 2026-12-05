using System;
using DreamMachine.Util;

namespace DreamMachine.Experiment
{
    // The learner receives channel values without channel names or cause annotations.
    internal readonly struct ConceptObservation
    {
        internal readonly int[] Signals;
        internal readonly float[] Costs;

        internal ConceptObservation(int[] signals, float[] costs)
        {
            Signals = signals;
            Costs = costs;
        }

        internal ConceptObservation WithFirstChannelMasked()
        {
            int[] visible = (int[])Signals.Clone();
            visible[0] = int.MinValue;
            return new ConceptObservation(visible, Costs);
        }
    }

    internal abstract class ConceptTrial
    {
        protected readonly int Seed;
        protected int Round;
        int _remaining;
        bool _completion;

        protected ConceptTrial(int seed) => Seed = seed;
        internal bool Pending => _remaining > 0;
        internal abstract ConceptObservation Observe();
        protected abstract (bool Effect, int Delay) Intervene(int action, ConceptObservation observation);

        internal void Submit(int action)
        {
            if (Pending) throw new InvalidOperationException("The previous effect is still pending.");
            (_completion, _remaining) = Intervene(action, Observe());
            Round++;
        }

        internal bool? Step()
        {
            if (!Pending) throw new InvalidOperationException("No pending intervention.");
            return --_remaining == 0 ? _completion : (bool?)null;
        }
    }

    internal sealed class ConceptApparatus : ConceptTrial
    {
        static readonly float[] Costs = { .18f, .22f, .10f };
        readonly int _session;

        internal ConceptApparatus(int seed, int session) : base(seed) => _session = session;

        internal override ConceptObservation Observe()
        {
            var random = new SeededRandom(Seed * 307 + Round * 131 + _session * 17);
            int first = random.NextInt(3), second = random.NextInt(3);
            int flicker = random.NextInt(2);
            return new ConceptObservation(new[] { first, second, flicker, random.NextInt(4) }, Costs);
        }

        protected override (bool Effect, int Delay) Intervene(int action, ConceptObservation observation)
        {
            // The incidental effect is generated before choosing any actuator.
            var random = new SeededRandom(Seed * 31 + Round * 173 + _session * 524287);
            bool spontaneous = random.NextInt(7) == 0;
            bool aligned = observation.Signals[0] == observation.Signals[1];
            bool coupled = _session < 4 ? aligned : !aligned;
            int wiredHandle = (Seed + _session / 4) % 2;
            return (spontaneous || (action == wiredHandle && coupled), 2 + random.NextInt(3));
        }
    }

    internal sealed class ConceptRoute : ConceptTrial
    {
        static readonly float[] Costs = { .24f, .16f, .08f };
        readonly bool _predictiveIndicator;
        readonly int _block;
        int _position;

        internal ConceptRoute(int seed, bool predictiveIndicator, int block = 0) : base(seed)
        {
            _predictiveIndicator = predictiveIndicator;
            _block = block;
        }

        internal override ConceptObservation Observe()
        {
            var random = new SeededRandom(Seed * 53 + Round * 8191 + _block * 151);
            int first = 5 + random.NextInt(6), second = 5 + random.NextInt(6);
            int incidental = random.NextInt(3);
            // Channel order is local to this apparatus, including which side was seen first.
            return new ConceptObservation(new[] { incidental, first, _position + 12, second }, Costs);
        }

        protected override (bool Effect, int Delay) Intervene(int action, ConceptObservation observation)
        {
            int[] sense = observation.Signals;
            bool overflow = sense[0] == 0;
            bool canTravel = !_predictiveIndicator || !overflow;
            bool viaUpperPath = sense[1] > sense[3];
            bool moved = action != 2 && canTravel && action == (viaUpperPath ? 0 : 1);
            _position = (_position + (moved ? 1 : 0)) % 3;
            return (moved, 1 + (moved && _position == 2 ? 3 : 1));
        }
    }
}
