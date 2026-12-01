// Copyright 2017 Neil Thapen
//
// Permission is hereby granted, free of charge, to any person obtaining a
// copy of this software and associated documentation files (the "Software"),
// to deal in the Software without restriction, including without limitation
// the rights to use, copy, modify, merge, publish, distribute, sublicense,
// and/or sell copies of the Software, and to permit persons to whom the
// Software is furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
// FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS
// IN THE SOFTWARE.
//
// C# port of the glottis (Liljencrants-Fant) and 44-section Kelly-Lochbaum tract
// from Pink Trombone by Neil Thapen (MIT). The UI, simplex noise, and canvas
// code are not included. Aspiration noise is a deterministic hash. Parameter
// glide uses the same movement speed as the original tract.

using System;

namespace DreamMachine.Audio
{
    /// <summary>
    /// One voice: glottal source plus a 44-section oral tract and a nasal branch.
    /// Every buffer used here is allocated in the constructor. Sample calls do not allocate.
    /// </summary>
    public sealed class PinkTrombone
    {
        public const int SegmentCount = 44;
        const float GridOffset = 1.7f;
        const float MovementSpeed = 15f;

        readonly int _sampleRate;
        readonly int _n;
        readonly int _bladeStart;
        readonly int _tipStart;
        readonly int _lipStart;
        readonly int _noseLength;
        readonly int _noseStart;

        readonly float[] _baseDiameter;
        readonly float[] _target;
        readonly float[] _diameter;
        readonly float[] _r;
        readonly float[] _l;
        readonly float[] _reflection;
        readonly float[] _newReflection;
        readonly float[] _junctionR;
        readonly float[] _junctionL;
        readonly float[] _area;

        readonly float[] _noseDiameter;
        readonly float[] _noseR;
        readonly float[] _noseL;
        readonly float[] _noseReflection;
        readonly float[] _noseJunctionR;
        readonly float[] _noseJunctionL;
        readonly float[] _noseArea;

        readonly float[] _transientPos = new float[4];
        readonly float[] _transientAge = new float[4];
        readonly float[] _transientLife = new float[4];
        readonly int[] _transientAt = new int[4];
        int _transientCount;

        float _reflectionLeft, _reflectionRight, _reflectionNose;
        float _newReflectionLeft, _newReflectionRight, _newReflectionNose;
        float _velumTarget = 0.01f;
        float _glottalReflection = 0.75f;
        const float LipReflection = -0.85f;
        int _lastObstruction = -1;

        float _tongueIndex = 12.9f;
        float _tongueDiameter = 2.43f;
        float _lipDiameter = 1.4f;
        float _jaw = 0.8f;
        float _velum;
        float _lipPressure, _tipPressure, _bodyPressure, _ridgePressure, _palatePressure, _softPressure;

        int _steps = 2;
        float _bodySize = 1f;

        float _timeInWaveform;
        float _totalTime;
        float _waveformLength = 1f / 140f;
        float _frequency = 140f;
        float _oldFrequency = 140f;
        float _newFrequency = 140f;
        float _smoothFrequency = 140f;
        float _targetFrequency = 140f;
        float _oldTenseness = 0.6f;
        float _newTenseness = 0.6f;
        float _targetTenseness = 0.6f;
        float _intensity = 1f;
        float _loudness = 1f;
        float _rd = 1.7f;
        float _alpha, _e0, _epsilon, _shift, _delta, _te, _omega;

        uint _rng = 0xA341316Cu;
        int _block;

        public float LipOutput { get; private set; }
        public float NoseOutput { get; private set; }
        public int SampleRate => _sampleRate;

        public PinkTrombone(int sampleRate)
        {
            _sampleRate = sampleRate < 8000 ? 44100 : sampleRate;
            _n = SegmentCount;
            _bladeStart = 10;
            _tipStart = 32;
            _lipStart = 39;
            _noseLength = 28;
            _noseStart = _n - _noseLength + 1;

            _baseDiameter = new float[_n];
            _target = new float[_n];
            _diameter = new float[_n];
            _r = new float[_n];
            _l = new float[_n];
            _reflection = new float[_n + 1];
            _newReflection = new float[_n + 1];
            _junctionR = new float[_n + 1];
            _junctionL = new float[_n + 1];
            _area = new float[_n];

            _noseDiameter = new float[_noseLength];
            _noseR = new float[_noseLength];
            _noseL = new float[_noseLength];
            _noseReflection = new float[_noseLength + 1];
            _noseJunctionR = new float[_noseLength + 1];
            _noseJunctionL = new float[_noseLength + 1];
            _noseArea = new float[_noseLength];

            for (int i = 0; i < _n; i++)
            {
                float diameter = 1.5f;
                if (i < 7f * _n / 44f - 0.5f) diameter = 0.6f;
                else if (i < 12f * _n / 44f) diameter = 1.1f;
                _baseDiameter[i] = diameter;
                _diameter[i] = diameter;
                _target[i] = diameter;
            }
            for (int i = 0; i < _noseLength; i++)
            {
                float d = 2f * i / _noseLength;
                float diameter = d < 1f ? 0.4f + 1.6f * d : 0.5f + 1.5f * (2f - d);
                if (diameter > 1.9f) diameter = 1.9f;
                _noseDiameter[i] = diameter;
            }
            _noseDiameter[0] = _velumTarget;
            CalculateReflections();
            CalculateNoseReflections();
            SetupWaveform(0f);
        }

        /// <summary>Adult tract (0.17 m) is two waveguide steps per output sample. A shorter tract takes more steps, so the formants rise.</summary>
        public static int StepsForLength(float metres)
        {
            if (metres < 0.05f) metres = 0.05f;
            if (metres > 0.22f) metres = 0.22f;
            int steps = (int)MathF.Round(2f * 0.17f / metres);
            if (steps < 2) return 2;
            if (steps > 6) return 6;
            return steps;
        }

        public void SetArticulation(float tongueIndex, float tongueDiameter, float lipDiameter, float jaw, float velum,
            float lipPressure, float tipPressure, float bodyPressure, float ridgePressure, float palatePressure, float softPressure)
        {
            _tongueIndex = tongueIndex;
            _tongueDiameter = tongueDiameter;
            _lipDiameter = lipDiameter;
            _jaw = Clamp(jaw, 0f, 1f);
            _velum = Clamp(velum, 0f, 1f);
            _lipPressure = Clamp(lipPressure, 0f, 1f);
            _tipPressure = Clamp(tipPressure, 0f, 1f);
            _bodyPressure = Clamp(bodyPressure, 0f, 1f);
            _ridgePressure = Clamp(ridgePressure, 0f, 1f);
            _palatePressure = Clamp(palatePressure, 0f, 1f);
            _softPressure = Clamp(softPressure, 0f, 1f);
        }

        public void SetGlottis(float pitchHz, float tenseness, float loudness, int steps, float bodySize)
        {
            if (pitchHz < 40f) pitchHz = 40f;
            if (pitchHz > 880f) pitchHz = 880f;
            _targetFrequency = pitchHz;
            _targetTenseness = Clamp(tenseness, 0f, 1f);
            _loudness = Clamp(loudness, 0f, 1f);
            _steps = steps < 2 ? 2 : (steps > 6 ? 6 : steps);
            _bodySize = Clamp(bodySize, 0f, 1f);
            if (_loudness > 0.05f && _intensity < _loudness)
                _intensity += (_loudness - _intensity) * 0.35f;
            else
                _intensity += (_loudness - _intensity) * 0.08f;
        }

        public float PitchAt(float lambda)
        {
            if (lambda < 0f) lambda = 0f;
            if (lambda > 1f) lambda = 1f;
            return _oldFrequency * (1f - lambda) + _newFrequency * lambda;
        }

        public float NextNoise()
        {
            uint x = _rng;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _rng = x == 0u ? 0xA341316Cu : x;
            return (_rng & 16777215u) / 8388607f - 1f;
        }

        public float NextGlottal(float lambda, float noise)
        {
            float timeStep = 1f / _sampleRate;
            _timeInWaveform += timeStep;
            _totalTime += timeStep;
            if (_timeInWaveform > _waveformLength)
            {
                _timeInWaveform -= _waveformLength;
                SetupWaveform(lambda);
            }
            float t = _waveformLength > 1e-5f ? _timeInWaveform / _waveformLength : 0f;
            float output = t > _te
                ? (-MathF.Exp(-_epsilon * (t - _te)) + _shift) / (_delta == 0f ? 1f : _delta)
                : _e0 * MathF.Exp(_alpha * t) * MathF.Sin(_omega * t);
            if (!float.IsFinite(output)) output = 0f;
            output *= _intensity * _loudness;
            float tenseness = _targetTenseness < 0f ? 0f : (_targetTenseness > 1f ? 1f : _targetTenseness);
            float modulator = tenseness * _intensity * (0.1f + 0.2f * MathF.Max(0f, MathF.Sin(6.2831853f * t)))
                + (1f - tenseness * _intensity) * 0.3f;
            float aspiration = _intensity * (1f - MathF.Sqrt(tenseness)) * modulator * noise;
            aspiration *= 0.2f + (1f - _bodySize) * 0.08f;
            return output + aspiration;
        }

        public void TractStep(float excitation, float noise, float lambda)
        {
            if (lambda < 0f) lambda = 0f;
            if (lambda > 1f) lambda = 1f;
            ProcessTransients();

            _junctionR[0] = _l[0] * _glottalReflection + excitation;
            _junctionL[_n] = _r[_n - 1] * LipReflection;

            for (int i = 1; i < _n; i++)
            {
                float reflect = _reflection[i] * (1f - lambda) + _newReflection[i] * lambda;
                float w = reflect * (_r[i - 1] + _l[i]);
                _junctionR[i] = _r[i - 1] - w;
                _junctionL[i] = _l[i] + w;
            }

            int nose = _noseStart;
            float left = _newReflectionLeft * (1f - lambda) + _reflectionLeft * lambda;
            _junctionL[nose] = left * _r[nose - 1] + (1f + left) * (_noseL[0] + _l[nose]);
            float right = _newReflectionRight * (1f - lambda) + _reflectionRight * lambda;
            _junctionR[nose] = right * _l[nose] + (1f + right) * (_r[nose - 1] + _noseL[0]);
            float into = _newReflectionNose * (1f - lambda) + _reflectionNose * lambda;
            _noseJunctionR[0] = into * _noseL[0] + (1f + into) * (_l[nose] + _r[nose - 1]);

            for (int i = 0; i < _n; i++)
            {
                _r[i] = Clamp(_junctionR[i] * 0.999f, -1f, 1f);
                _l[i] = Clamp(_junctionL[i + 1] * 0.999f, -1f, 1f);
            }
            LipOutput = _r[_n - 1];

            _noseJunctionL[_noseLength] = _noseR[_noseLength - 1] * LipReflection;
            for (int i = 1; i < _noseLength; i++)
            {
                float w = _noseReflection[i] * (_noseR[i - 1] + _noseL[i]);
                _noseJunctionR[i] = _noseR[i - 1] - w;
                _noseJunctionL[i] = _noseL[i] + w;
            }
            for (int i = 0; i < _noseLength; i++)
            {
                _noseR[i] = Clamp(_noseJunctionR[i] * 0.999f, -1f, 1f);
                _noseL[i] = Clamp(_noseJunctionL[i + 1] * 0.999f, -1f, 1f);
            }
            NoseOutput = _noseR[_noseLength - 1];

            if (_tipPressure > 0.35f && _tipPressure < 0.85f)
            {
                float burst = noise * (0.15f * _tipPressure);
                int at = _tipStart;
                if (at + 1 < _n)
                {
                    _r[at] = Clamp(_r[at] + burst, -1f, 1f);
                    _l[at] = Clamp(_l[at] + burst, -1f, 1f);
                }
            }
        }

        public void FinishBlock()
        {
            float block = 64f / _sampleRate;
            float glide = MathF.Exp(-block / 0.04f);
            _smoothFrequency = _targetFrequency + (_smoothFrequency - _targetFrequency) * glide;
            float vibrato = 0.004f * MathF.Sin(6.2831853f * _totalTime * 6f);
            vibrato += (1f - _bodySize) * 0.012f * NextNoise();
            _oldFrequency = _newFrequency;
            _newFrequency = _smoothFrequency * (1f + vibrato);
            if (_newFrequency < 40f) _newFrequency = 40f;
            _oldTenseness = _newTenseness;
            _newTenseness = _targetTenseness + (_newTenseness - _targetTenseness) * glide;

            ApplyTargets();
            float amount = block * MovementSpeed;
            int obstruction = -1;
            for (int i = 0; i < _n; i++)
            {
                float diameter = _diameter[i];
                float target = _target[i];
                if (diameter <= 0.02f) obstruction = i;
                float slow = 0.6f;
                if (i >= _noseStart && i < _tipStart)
                    slow = 0.6f + 0.4f * (i - _noseStart) / (_tipStart - _noseStart);
                else if (i >= _tipStart) slow = 1f;
                _diameter[i] = MoveTowards(diameter, target, slow * amount, 2f * amount);
            }
            if (_lastObstruction > -1 && obstruction < 0 && _noseArea[0] < 0.05f)
                AddTransient(_lastObstruction);
            _lastObstruction = obstruction;
            _noseDiameter[0] = MoveTowards(_noseDiameter[0], _velumTarget, amount * 0.25f, amount * 0.1f);
            _noseArea[0] = _noseDiameter[0] * _noseDiameter[0];
            CalculateReflections();
            _block++;
        }

        void ApplyTargets()
        {
            for (int i = 0; i < _n; i++) _target[i] = _baseDiameter[i];
            for (int i = _bladeStart; i < _lipStart; i++)
            {
                float t = 1.1f * MathF.PI * (_tongueIndex - i) / (_tipStart - _bladeStart);
                float fixedDiameter = 2f + (_tongueDiameter - 2f) / 1.5f;
                float curve = (1.5f - fixedDiameter + GridOffset) * MathF.Cos(t);
                if (i == _lipStart - 1) curve *= 0.8f;
                if (i == _bladeStart || i == _lipStart - 2) curve *= 0.94f;
                _target[i] = 1.5f - curve;
            }
            float jaw = 0.82f + 0.18f * _jaw;
            for (int i = _bladeStart; i < _lipStart; i++)
            {
                if (_target[i] > 1.15f) _target[i] *= jaw;
                if (_target[i] < 0.05f) _target[i] = 0.05f;
                if (_target[i] > 3.6f) _target[i] = 3.6f;
            }
            float lip = _lipDiameter;
            if (lip < 0.05f) lip = 0.05f;
            for (int i = _lipStart; i < _n; i++) _target[i] = lip;
            Narrow(_lipStart, _n, _lipPressure);
            Narrow(30, 36, _ridgePressure);
            Narrow(22, 32, _palatePressure);
            Narrow(16, 24, _softPressure);
            Narrow(14, 24, _bodyPressure);
            Narrow(32, 39, _tipPressure);
            if (_jaw < 0.15f) Narrow(10, 18, 0.15f - _jaw);
            float nose = 0.01f + 0.45f * _velum * (1f - _softPressure);
            if (nose < 0.01f) nose = 0.01f;
            if (nose > 0.5f) nose = 0.5f;
            _velumTarget = nose;
        }

        void Narrow(int start, int end, float pressure)
        {
            if (pressure <= 0.001f) return;
            if (pressure > 1f) pressure = 1f;
            if (start < 0) start = 0;
            if (end > _n) end = _n;
            const float closed = 0.1f;
            for (int i = start; i < end; i++)
                _target[i] += (closed - _target[i]) * pressure;
        }

        void CalculateReflections()
        {
            for (int i = 0; i < _n; i++) _area[i] = _diameter[i] * _diameter[i];
            for (int i = 1; i < _n; i++)
            {
                _reflection[i] = _newReflection[i];
                float sum = _area[i - 1] + _area[i];
                _newReflection[i] = sum < 1e-8f ? 0.999f : (_area[i - 1] - _area[i]) / sum;
            }
            _reflectionLeft = _newReflectionLeft;
            _reflectionRight = _newReflectionRight;
            _reflectionNose = _newReflectionNose;
            float nose = _noseArea.Length > 0 ? _noseArea[0] : 0f;
            if (nose <= 0f) nose = _noseDiameter[0] * _noseDiameter[0];
            float total = _area[_noseStart] + _area[_noseStart + 1] + nose;
            if (total < 1e-6f) total = 1e-6f;
            _newReflectionLeft = (2f * _area[_noseStart] - total) / total;
            _newReflectionRight = (2f * _area[_noseStart + 1] - total) / total;
            _newReflectionNose = (2f * nose - total) / total;
        }

        void CalculateNoseReflections()
        {
            for (int i = 0; i < _noseLength; i++) _noseArea[i] = _noseDiameter[i] * _noseDiameter[i];
            for (int i = 1; i < _noseLength; i++)
            {
                float sum = _noseArea[i - 1] + _noseArea[i];
                _noseReflection[i] = sum < 1e-8f ? 0f : (_noseArea[i - 1] - _noseArea[i]) / sum;
            }
        }

        void SetupWaveform(float lambda)
        {
            if (lambda < 0f) lambda = 0f;
            if (lambda > 1f) lambda = 1f;
            _frequency = _oldFrequency * (1f - lambda) + _newFrequency * lambda;
            if (_frequency < 40f) _frequency = 40f;
            float tenseness = _oldTenseness * (1f - lambda) + _newTenseness * lambda;
            tenseness = Clamp(tenseness, 0f, 1f);
            float rd = 3f * (1f - tenseness);
            if (rd < 0.5f) rd = 0.5f;
            if (rd > 2.7f) rd = 2.7f;
            _rd = rd;
            _waveformLength = 1f / _frequency;

            float ra = -0.01f + 0.048f * rd;
            float rk = 0.224f + 0.118f * rd;
            float denom = 0.11f * rd - ra * (0.5f + 1.2f * rk);
            if (MathF.Abs(denom) < 1e-5f) denom = denom < 0f ? -1e-5f : 1e-5f;
            float rg = (rk / 4f) * (0.5f + 1.2f * rk) / denom;
            if (rg < 0.2f) rg = 0.2f;
            float ta = ra;
            if (ta < 0.02f) ta = 0.02f;
            float tp = 1f / (2f * rg);
            float te = tp + tp * rk;
            if (te > 0.95f) te = 0.95f;
            if (te < 0.05f) te = 0.05f;

            float epsilon = 1f / ta;
            float shift = MathF.Exp(-epsilon * (1f - te));
            float delta = 1f - shift;
            if (MathF.Abs(delta) < 1e-6f) delta = delta < 0f ? -1e-6f : 1e-6f;
            float rhs = ((1f / epsilon) * (shift - 1f) + (1f - te) * shift) / delta;
            float lower = -(te - tp) / 2f + rhs;
            float upper = -lower;
            float omega = MathF.PI / tp;
            float s = MathF.Sin(omega * te);
            if (MathF.Abs(s) < 1e-4f) s = s < 0f ? -1e-4f : 1e-4f;
            float y = -MathF.PI * s * upper / (tp * 2f);
            if (y < 1e-6f) y = 1e-6f;
            float alpha = MathF.Log(y) / (tp / 2f - te);
            float e0 = -1f / (s * MathF.Exp(alpha * te));
            if (!float.IsFinite(alpha) || !float.IsFinite(e0))
            {
                alpha = 0f;
                e0 = 0f;
            }
            _alpha = alpha;
            _e0 = e0;
            _epsilon = epsilon;
            _shift = shift;
            _delta = delta;
            _te = te;
            _omega = omega;
        }

        void AddTransient(int position)
        {
            int slot = _transientCount < 4 ? _transientCount++ : 0;
            _transientAt[slot] = position;
            _transientAge[slot] = 0f;
            _transientLife[slot] = 0.2f;
            _transientPos[slot] = 0.3f;
        }

        void ProcessTransients()
        {
            float step = 1f / (_sampleRate * 2f);
            for (int i = 0; i < _transientCount; i++)
            {
                float amp = _transientPos[i] * MathF.Pow(2f, -200f * _transientAge[i]);
                int at = _transientAt[i];
                if (at >= 0 && at < _n)
                {
                    _r[at] = Clamp(_r[at] + amp * 0.5f, -1f, 1f);
                    _l[at] = Clamp(_l[at] + amp * 0.5f, -1f, 1f);
                }
                _transientAge[i] += step;
            }
            int keep = 0;
            for (int i = 0; i < _transientCount; i++)
            {
                if (_transientAge[i] > _transientLife[i]) continue;
                if (keep != i)
                {
                    _transientAt[keep] = _transientAt[i];
                    _transientAge[keep] = _transientAge[i];
                    _transientLife[keep] = _transientLife[i];
                    _transientPos[keep] = _transientPos[i];
                }
                keep++;
            }
            _transientCount = keep;
        }

        static float MoveTowards(float current, float target, float up, float down)
        {
            if (current < target) return MathF.Min(current + up, target);
            return MathF.Max(current - down, target);
        }

        static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
