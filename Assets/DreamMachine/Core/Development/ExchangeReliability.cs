using System;
using System.Collections.Generic;
using System.Globalization;
using DreamMachine.Util;

namespace DreamMachine.Development
{
    public enum ExchangeConfidenceMode : byte { Adaptive, Frozen, LexicalBaseline }

    internal sealed class ExchangeReliability
    {
        readonly List<(int Peer, uint Form, bool Distant, int Matches, int Differences)> _history =
            new List<(int, uint, bool, int, int)>();
        const int Limit = 48;

        public (float Probability, int Observations) Predict(int peer, uint form, bool distant)
        {
            int index = Find(peer, form, distant);
            if (index < 0) return (.5f, 0);
            var item = _history[index];
            int observations = item.Matches + item.Differences;
            return ((item.Matches + 1f) / (observations + 2f), observations);
        }

        public void Observe(int peer, uint form, bool distant, bool match)
        {
            if (form == 0) return;
            int index = Find(peer, form, distant);
            var item = index >= 0 ? _history[index] : (peer, form, distant, 0, 0);
            if (index >= 0) _history.RemoveAt(index);
            if (_history.Count == Limit) _history.RemoveAt(0);
            int positive = item.Item4;
            int negative = item.Item5;
            if (positive + negative >= 32)
            {
                positive /= 2;
                negative /= 2;
            }
            _history.Add((peer, form, distant, positive + (match ? 1 : 0), negative + (match ? 0 : 1)));
        }

        int Find(int peer, uint form, bool distant) =>
            _history.FindIndex(item => item.Peer == peer && item.Form == form && item.Distant == distant);

        public List<object> ToData() => _history.ConvertAll<object>(item => new List<object>
        {
            item.Peer, item.Form.ToString(CultureInfo.InvariantCulture), item.Distant, item.Matches, item.Differences
        });

        public void Restore(object data)
        {
            foreach (object value in MiniJson.AsArray(data))
            {
                var row = MiniJson.AsArray(value);
                if (row.Count != 5 || _history.Count == Limit || !uint.TryParse(MiniJson.AsString(row[1]), out uint form)) continue;
                _history.Add((MiniJson.AsInt(row[0]), form, MiniJson.AsBool(row[2]),
                    MiniJson.AsInt(row[3]), MiniJson.AsInt(row[4])));
            }
        }
    }
}
