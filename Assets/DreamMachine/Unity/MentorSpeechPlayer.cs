using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using DreamMachine.Audio;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Main-thread Unity player for audible adult Mentor speech synthesized on a bounded background CPU worker.
    /// Never touches UnityEngine objects on worker threads; keeps Squires strictly on developmental Pink Trombone.
    /// </summary>
    public sealed class MentorSpeechPlayer : MonoBehaviour
    {
        public const int MaxQueuedRequests = 4;

        public readonly MentorSpeechTelemetry Telemetry = new MentorSpeechTelemetry();
        public IMentorSpeechBackend Backend = new LocalOfflineTtsBackend();

        readonly object _lock = new object();
        readonly Queue<SpeechRequest> _pending = new Queue<SpeechRequest>();
        readonly Queue<SpeechResult> _ready = new Queue<SpeechResult>();
        bool _workerRunning;
        string _cacheDir;

        AudioSource _source;
        AudioClip _activeClip;
        int _lastSequenceRequested = -1;
        Vector3 _speakerWorldPos;

        public bool IsPlaying => _source != null && _source.isPlaying;

        void Awake()
        {
            _cacheDir = Path.Combine(Application.persistentDataPath, "speech-cache");
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = false;
            _source.spatialBlend = 0.60f;
            _source.dopplerLevel = 0f;
            _source.rolloffMode = AudioRolloffMode.Linear;
            _source.minDistance = 4.5f;
            _source.maxDistance = 32f;
            _source.priority = 32;
            _source.volume = 0.85f;
        }

        public void RequestUtterance(int sequenceId, int speakerSeat, string speakerName, SpeechGenderHint gender, string text, float simSeconds, Vector3 worldPos)
        {
            if (sequenceId == _lastSequenceRequested || string.IsNullOrWhiteSpace(text)) return;
            _lastSequenceRequested = sequenceId;
            _speakerWorldPos = worldPos;

            Telemetry.IntentCreated++;
            Telemetry.UtteranceText++;
            Telemetry.LastText = text;

            var req = new SpeechRequest
            {
                SequenceId = sequenceId,
                SpeakerSeat = speakerSeat,
                SpeakerName = speakerName ?? "",
                Gender = gender,
                Text = text,
                SimSeconds = simSeconds,
                VoiceProfile = gender == SpeechGenderHint.Female ? "marie" : "merlin"
            };

            lock (_lock)
            {
                while (_pending.Count >= MaxQueuedRequests) _pending.Dequeue();
                _pending.Enqueue(req);
                Telemetry.SynthesisRequested++;
                if (!_workerRunning)
                {
                    _workerRunning = true;
                    ThreadPool.QueueUserWorkItem(_ => DrainWorker());
                }
            }
        }

        public void UpdatePlayback(Vector3 speakerWorldPos, float effectiveGain, bool muted)
        {
            _speakerWorldPos = speakerWorldPos;
            if (_source != null)
            {
                transform.position = _speakerWorldPos;
                _source.volume = muted ? 0f : Mathf.Clamp(effectiveGain, 0f, 1f);
            }

            SpeechResult next = null;
            lock (_lock)
            {
                if (_ready.Count > 0) next = _ready.Dequeue();
            }
            if (next == null) return;

            if (!next.Success || next.PcmSamples == null || next.PcmSamples.Length == 0)
            {
                Telemetry.Failures++;
                Telemetry.LastError = next.Error ?? "Unknown speech synthesis failure";
                return;
            }

            Telemetry.PcmReady++;
            if (next.FromCache) Telemetry.CacheHits++;
            Telemetry.LastRms = next.Rms;
            Telemetry.LastPeak = next.Peak;
            Telemetry.LastSampleRate = next.SampleRate;
            Telemetry.LastBackend = next.BackendName;
            Telemetry.LastWavPath = next.CachedWavPath;
            Telemetry.LastError = "";

            if (_source == null) return;
            if (_source.isPlaying) _source.Stop();
            if (_activeClip != null)
            {
                Destroy(_activeClip);
                _activeClip = null;
            }

            _activeClip = AudioClip.Create("mentor-speech-" + next.SequenceId, next.PcmSamples.Length, 1, next.SampleRate, false);
            _activeClip.SetData(next.PcmSamples, 0);
            _source.clip = _activeClip;
            _source.Play();
            Telemetry.AudioSourceStarted++;
            Telemetry.SamplesPlayed += next.PcmSamples.Length;
        }

        public void StopAndClear()
        {
            lock (_lock)
            {
                _pending.Clear();
                _ready.Clear();
            }
            if (_source != null && _source.isPlaying) _source.Stop();
        }

        void DrainWorker()
        {
            while (true)
            {
                SpeechRequest req;
                lock (_lock)
                {
                    if (_pending.Count == 0)
                    {
                        _workerRunning = false;
                        return;
                    }
                    req = _pending.Dequeue();
                }

                SpeechResult res;
                try
                {
                    res = Backend.Synthesize(req, _cacheDir);
                }
                catch (Exception ex)
                {
                    res = new SpeechResult { Success = false, SequenceId = req.SequenceId, Error = ex.Message };
                }

                lock (_lock)
                {
                    _ready.Enqueue(res);
                }
            }
        }

        void OnDestroy()
        {
            if (_activeClip != null)
            {
                Destroy(_activeClip);
                _activeClip = null;
            }
        }
    }
}
