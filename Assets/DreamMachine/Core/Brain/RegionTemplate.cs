namespace DreamMachine.Brain
{
    public enum CircuitMotif : byte
    {
        MushroomBody = 0,
        CentralComplex = 1
    }

    /// <summary>Hand-specified sizes. These are not FlyWire counts.</summary>
    public struct RegionTemplate
    {
        public CircuitMotif Motif;
        public int NeuronCount;
        public int SparePool;
        public float LearningRate;
        public float PruneBelow;

        public static RegionTemplate Mushroom()
        {
            return new RegionTemplate
            {
                Motif = CircuitMotif.MushroomBody,
                NeuronCount = 32,
                SparePool = 16,
                LearningRate = 0.05f,
                PruneBelow = 0.08f
            };
        }

        public static RegionTemplate Heading()
        {
            return new RegionTemplate
            {
                Motif = CircuitMotif.CentralComplex,
                NeuronCount = 8,
                SparePool = 8,
                LearningRate = 0.02f,
                PruneBelow = 0.05f
            };
        }

        public int HeadingBin(float turns)
        {
            int n = NeuronCount < 1 ? 1 : NeuronCount;
            int bin = (int)turns;
            if (turns < 0f) bin--;
            int m = bin % n;
            if (m < 0) m += n;
            return m;
        }
    }

    /// <summary>Optional external connectome. Ship no file. A false result leaves the hand template in place.</summary>
    public interface IConnectomeFile
    {
        bool TryDescribe(out int neurons, out int synapses);
    }

    public sealed class NoConnectomeFile : IConnectomeFile
    {
        public bool TryDescribe(out int neurons, out int synapses)
        {
            neurons = 0;
            synapses = 0;
            return false;
        }
    }

    /// <summary>Motif weights allocated once. Ticks only write those arrays.</summary>
    public sealed class RegionCircuit
    {
        public const int Degree = 2;
        public readonly RegionTemplate Template;
        public readonly bool ExternalPresent;
        public readonly int ExternalNeurons;
        public readonly int ExternalSynapses;
        readonly float[] _weight;
        public int Active { get; private set; }
        public int Spare { get; private set; }

        public RegionCircuit(RegionTemplate template, IConnectomeFile file)
        {
            Template = template;
            Active = template.NeuronCount;
            Spare = template.SparePool;
            if (Active < 1) Active = 1;
            if (Spare < 0) Spare = 0;
            _weight = new float[(Active + Spare) * Degree];
            int live = Active * Degree;
            for (int i = 0; i < live; i++) _weight[i] = 0.02f;
            int neurons = 0, synapses = 0;
            ExternalPresent = file != null && file.TryDescribe(out neurons, out synapses);
            ExternalNeurons = ExternalPresent ? neurons : 0;
            ExternalSynapses = ExternalPresent ? synapses : 0;
        }

        public float Weight(int index) => index >= 0 && index < _weight.Length ? _weight[index] : 0f;

        public static bool MotifLink(CircuitMotif motif, int neuronCount, int pre, int post)
        {
            if (motif == CircuitMotif.CentralComplex)
            {
                int n = neuronCount < 1 ? 1 : neuronCount;
                int left = (post + n - 1) % n;
                int right = (post + 1) % n;
                return pre == left || pre == right;
            }
            int a = post % 4;
            int b = (post * 3) % 4;
            return pre == a || pre == b;
        }

        public void Reinforce(float signal)
        {
            if (signal == 0f) return;
            float step = Template.LearningRate * signal;
            int live = Active * Degree;
            float before = MeanAbs(live);
            for (int i = 0; i < live; i++)
            {
                float w = _weight[i] + step;
                if (w > 1f) w = 1f;
                if (w < 0f) w = 0f;
                _weight[i] = w;
            }
            if (before < 0.75f && MeanAbs(live) >= 0.75f) ActivateOne();
        }

        public int Prune(bool sleeping)
        {
            if (!sleeping) return 0;
            int pruned = 0;
            int live = Active * Degree;
            float floor = Template.PruneBelow;
            for (int i = 0; i < live; i++)
            {
                float w = _weight[i];
                if (w < 0f) w = -w;
                if (w > 0f && w < floor)
                {
                    _weight[i] = 0f;
                    pruned++;
                }
            }
            return pruned;
        }

        void ActivateOne()
        {
            if (Spare <= 0) return;
            int start = Active * Degree;
            for (int d = 0; d < Degree; d++) _weight[start + d] = 0.1f;
            Active++;
            Spare--;
        }

        float MeanAbs(int live)
        {
            if (live <= 0) return 0f;
            float sum = 0f;
            for (int i = 0; i < live; i++)
            {
                float w = _weight[i];
                if (w < 0f) w = -w;
                sum += w;
            }
            return sum / live;
        }
    }
}
