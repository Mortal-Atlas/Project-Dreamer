using System;
using System.IO;
using System.Threading;
using DreamMachine.Audio;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Main-thread Unity player for audible adult Mentor speech synthesized on a bounded background CPU worker.
    /// Never touches UnityEngine objects on worker threads; keeps Squires strictly on developmental Pink Trombone.
    /// Uses MentorSpeechQueueState for bounded pending/ready buffers, generation tokens, non-interrupting
    /// queued playback completion, and accurate active-speaker position attribution.
    /// </summary>
    public sealed class MentorSpeechPlayer : MonoBehaviour
    {
        public readonly MentorSpeechTelemetry Telemetry = new MentorSpeechTelemetry();
        public readonly MentorSpeechQueueState Queue = new MentorSpeechQueueState();
        public IMentorSpeechBackend Backend;

        string _cacheDir;
        AudioSource _source;
        AudioClip _activeClip;
        int _lastSequenceRequested = -1;
        Vector3 _speakerWorldPos;
        bool _wasPlayingClip;

        public bool IsPlaying => _source != null && _source.isPlaying;
        public int ActiveSpeakerSeat => IsPlaying ? Telemetry.ActiveSpeakerSeat : -1;
        public int ActiveSequenceId => IsPlaying ? Telemetry.ActiveSequenceId : 0;
        public float ActiveUtteranceProgress =>
            IsPlaying && _activeClip != null && _activeClip.length > 0.001f
                ? Mathf.Clamp01(_source.time / _activeClip.length)
                : 0f;

        void Awake()
        {
            Backend ??= MentorSpeechBackendSelector.SelectDefault(Path.Combine(Application.persistentDataPath, "DHVE"));
            _cacheDir = Path.Combine(Application.persistentDataPath, "speech-cache");
            Telemetry.BackendKindLabel = Backend.BackendKind.ToString();
            Telemetry.LicenseLabel = Backend.LicenseClassification;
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

        public void RequestUtterance(int sequenceId, int speakerSeat, string speakerName, SpeechGenderHint gender,
            string text, float simSeconds, Vector3 worldPos, float cadence = 1f)
        {
            // Never route Squires through MentorSpeechPlayer; Squires remain strictly on Pink Trombone.
            if (speakerSeat >= 2 || sequenceId == _lastSequenceRequested || string.IsNullOrWhiteSpace(text)) return;
            _lastSequenceRequested = sequenceId;
            _speakerWorldPos = worldPos;

            Telemetry.IntentCreated++;
            Telemetry.UtteranceText++;
            Telemetry.LastText = text;
            Telemetry.BackendKindLabel = Backend.BackendKind.ToString();
            Telemetry.LicenseLabel = Backend.LicenseClassification;

            var req = new SpeechRequest
            {
                SequenceId = sequenceId,
                SpeakerSeat = speakerSeat,
                SpeakerName = speakerName ?? "",
                Gender = gender,
                Text = text,
                SimSeconds = simSeconds,
                VoiceProfile = MentorVoiceAssignments.Profile(gender),
                Cadence = cadence
            };

            if (Queue.EnqueueRequest(req, Telemetry, out bool startWorker) && startWorker)
                ThreadPool.QueueUserWorkItem(_ => DrainWorker());
        }

        public void UpdatePlayback(Vector3 speakerWorldPos, float effectiveGain, bool muted)
        {
            UpdatePlayback(_ => speakerWorldPos, effectiveGain, muted);
        }

        public void UpdatePlayback(Func<int, Vector3> resolveSpeakerPos, float effectiveGain, bool muted)
        {
            bool playingNow = _source != null && _source.isPlaying;
            if (_wasPlayingClip && !playingNow)
            {
                Telemetry.PlaybackCompleted++;
                Telemetry.ActiveSpeakerSeat = -1;
                Telemetry.ActiveSequenceId = 0;
                Telemetry.ActiveUtteranceProgress = 0f;
                _wasPlayingClip = false;
            }

            if (playingNow)
            {
                int seat = Telemetry.ActiveSpeakerSeat;
                if (resolveSpeakerPos != null && seat >= 0) _speakerWorldPos = resolveSpeakerPos(seat);
                if (_source != null)
                {
                    transform.position = _speakerWorldPos;
                    _source.volume = muted ? 0f : Mathf.Clamp(effectiveGain, 0f, 1f);
                }
                Telemetry.ActiveUtteranceProgress = ActiveUtteranceProgress;
                return;
            }

            if (!Queue.TryDequeueReady(out SpeechResult next, Telemetry) || next == null)
            {
                if (_source != null) _source.volume = muted ? 0f : Mathf.Clamp(effectiveGain, 0f, 1f);
                return;
            }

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
            Telemetry.LastVoiceModel = next.VoiceModel;
            Telemetry.LastWavPath = next.CachedWavPath;
            Telemetry.LastError = "";

            if (_source == null) return;
            if (_activeClip != null)
            {
                Destroy(_activeClip);
                _activeClip = null;
            }

            if (resolveSpeakerPos != null && next.SpeakerSeat >= 0)
                _speakerWorldPos = resolveSpeakerPos(next.SpeakerSeat);
            transform.position = _speakerWorldPos;
            _source.volume = muted ? 0f : Mathf.Clamp(effectiveGain, 0f, 1f);

            _activeClip = AudioClip.Create("mentor-speech-" + next.SequenceId, next.PcmSamples.Length, 1, next.SampleRate, false);
            _activeClip.SetData(next.PcmSamples, 0);
            _source.clip = _activeClip;
            _source.Play();

            _wasPlayingClip = true;
            Telemetry.ActiveSpeakerSeat = next.SpeakerSeat;
            Telemetry.ActiveSequenceId = next.SequenceId;
            Telemetry.ActiveUtteranceProgress = 0f;
            Telemetry.AudioSourceStarted++;
            Telemetry.SamplesPlayed += next.PcmSamples.Length;
        }

        public void InterruptCurrent(string reason = "")
        {
            if (_source != null && _source.isPlaying)
            {
                _source.Stop();
                if (_wasPlayingClip)
                {
                    Telemetry.PlaybackInterrupted++;
                    _wasPlayingClip = false;
                }
            }
            Telemetry.ActiveSpeakerSeat = -1;
            Telemetry.ActiveSequenceId = 0;
            Telemetry.ActiveUtteranceProgress = 0f;
            if (!string.IsNullOrEmpty(reason)) Telemetry.LastError = reason;
        }

        public void StopAndClear()
        {
            Queue.InvalidateGenerationAndClear();
            _lastSequenceRequested = -1;
            InterruptCurrent();
        }

        void DrainWorker()
        {
            while (Queue.TryDequeuePending(out SpeechRequest req))
            {
                SpeechResult res;
                try
                {
                    res = Backend.Synthesize(req, _cacheDir);
                }
                catch (Exception ex)
                {
                    res = new SpeechResult
                    {
                        Success = false,
                        SequenceId = req.SequenceId,
                        SessionGeneration = req.SessionGeneration,
                        SpeakerSeat = req.SpeakerSeat,
                        Error = ex.Message
                    };
                }
                Queue.CompleteWorkerResult(res, Telemetry);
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
