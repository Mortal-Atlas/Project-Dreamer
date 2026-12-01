using System;
using System.Globalization;
using System.IO;
using System.Text;
using DreamMachine.Body;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Samples the open scene for the VISUALS.md section 9 budget.
    /// Adds three adult visitor rigs next to the family. Does not play audio.
    /// </summary>
    public sealed class Section9FrameCheck : MonoBehaviour
    {
        public const int WarmupFrames = 60;
        public const int SampleFrames = 240;
        public const float PcFrameMs = 16.6f;
        public const float AndroidFrameMs = 33f;
        public const int PcDrawCalls = 500;
        public const int AndroidDrawCalls = 200;
        public const int ExpectedRigs = 7;

        public bool Finished { get; private set; }
        public bool Sampling { get; private set; }

        readonly float[] _samples = new float[SampleFrames];
        ProfilerRecorder _draws;
        ProfilerRecorder _batches;
        int _frame;
        int _count;
        int _hold;
        float _sum;
        int _drawMax;
        int _batchMax;
        int _editorDraws;
        int _editorBatches;

        void OnEnable()
        {
            _draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            _batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
        }

        void Start()
        {
            for (int i = 0; i < 3; i++)
            {
                var motor = new ProceduralMotor(500 + i);
                motor.AdvanceGrowth(HumanoidAnatomy.AdultAgeDays, true);
                motor.SnapToTargets();
                var go = new GameObject("Visitor rig " + (i + 1));
                go.transform.position = new Vector3(2.2f + 0.8f * i, 0f, 0.8f);
                var view = go.AddComponent<ProceduralRigView>();
                view.SetColor(new Color(0.55f, 0.62f, 0.48f));
                view.Show(motor);
            }
        }

        void OnDisable()
        {
            if (_draws.Valid) _draws.Dispose();
            if (_batches.Valid) _batches.Dispose();
        }

        public void NoteEditorStats(int drawCalls, int batches)
        {
            if (drawCalls > _editorDraws) _editorDraws = drawCalls;
            if (batches > _editorBatches) _editorBatches = batches;
        }

        void LateUpdate()
        {
            if (Finished) return;
            _frame++;
            if (_frame <= WarmupFrames) return;
            Sampling = true;
            if (_count < SampleFrames)
            {
                float ms = Time.unscaledDeltaTime * 1000f;
                _samples[_count] = ms;
                _sum += ms;
                _count++;
                if (_draws.Valid && _draws.LastValue > _drawMax) _drawMax = (int)_draws.LastValue;
                if (_batches.Valid && _batches.LastValue > _batchMax) _batchMax = (int)_batches.LastValue;
                return;
            }
            _hold++;
            if (_hold < 5) return;
            Publish();
        }

        void Publish()
        {
            Sampling = false;
            float[] ordered = new float[_count];
            Array.Copy(_samples, ordered, _count);
            Array.Sort(ordered);
            int index = (int)Math.Ceiling(_count * 0.95) - 1;
            if (index < 0) index = 0;
            float p95 = ordered[index];
            float avg = _sum / _count;
            bool android = Application.platform == RuntimePlatform.Android;
            float frameLimit = android ? AndroidFrameMs : PcFrameMs;
            int drawLimit = android ? AndroidDrawCalls : PcDrawCalls;
            int draws = _drawMax > _editorDraws ? _drawMax : _editorDraws;
            int batches = _batchMax > _editorBatches ? _batchMax : _editorBatches;
            bool drawsMeasured = draws > 0;
            int rigs = FindObjectsByType<ProceduralRigView>(FindObjectsSortMode.None).Length;
            bool framePass = p95 <= frameLimit;
            bool drawPass = drawsMeasured && draws <= drawLimit;
            bool setupPass = rigs >= ExpectedRigs;
            bool pass = framePass && drawPass && setupPass;
            long memory = Profiler.GetTotalAllocatedMemoryLong();
            string platform = Application.platform.ToString();
            string csv = WriteCsv(platform, avg, p95, drawsMeasured ? draws : -1, batches, memory, rigs,
                frameLimit, drawLimit, framePass, drawPass, setupPass, pass);
            Debug.Log(
                "SECTION9 platform=" + platform +
                " frames=" + _count +
                " avg_ms=" + avg.ToString("F2", CultureInfo.InvariantCulture) +
                " p95_ms=" + p95.ToString("F2", CultureInfo.InvariantCulture) +
                " draw_calls=" + (drawsMeasured ? draws.ToString(CultureInfo.InvariantCulture) : "unmeasured") +
                " batches=" + batches.ToString(CultureInfo.InvariantCulture) +
                " allocated_bytes=" + memory.ToString(CultureInfo.InvariantCulture) +
                " rigs=" + rigs.ToString(CultureInfo.InvariantCulture) +
                " frame_limit_ms=" + frameLimit.ToString("F1", CultureInfo.InvariantCulture) +
                " draw_limit=" + drawLimit.ToString(CultureInfo.InvariantCulture) +
                " frame=" + (framePass ? "pass" : "fail") +
                " draws=" + (drawPass ? "pass" : "fail") +
                " setup=" + (setupPass ? "pass" : "fail") +
                " result=" + (pass ? "pass" : "fail") +
                " csv=" + csv +
                " note=section 9 boxes stay unchecked until you mark them");
            Finished = true;
        }

        static string WriteCsv(string platform, float avg, float p95, int draws, int batches, long memory, int rigs,
            float frameLimit, int drawLimit, bool framePass, bool drawPass, bool setupPass, bool pass)
        {
            string dir = Application.isEditor
                ? Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs")
                : Application.persistentDataPath;
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "section9-frame.csv");
            var text = new StringBuilder();
            text.Append("platform,frames,avg_ms,p95_ms,draw_calls,batches,allocated_bytes,rigs,frame_limit_ms,draw_limit,frame_pass,draw_pass,setup_pass,result\n");
            text.Append(platform).Append(',').Append(SampleFrames.ToString(CultureInfo.InvariantCulture)).Append(',');
            text.Append(avg.ToString("F3", CultureInfo.InvariantCulture)).Append(',');
            text.Append(p95.ToString("F3", CultureInfo.InvariantCulture)).Append(',');
            text.Append(draws.ToString(CultureInfo.InvariantCulture)).Append(',');
            text.Append(batches.ToString(CultureInfo.InvariantCulture)).Append(',');
            text.Append(memory.ToString(CultureInfo.InvariantCulture)).Append(',');
            text.Append(rigs.ToString(CultureInfo.InvariantCulture)).Append(',');
            text.Append(frameLimit.ToString("F1", CultureInfo.InvariantCulture)).Append(',');
            text.Append(drawLimit.ToString(CultureInfo.InvariantCulture)).Append(',');
            text.Append(framePass ? "pass" : "fail").Append(',');
            text.Append(drawPass ? "pass" : "fail").Append(',');
            text.Append(setupPass ? "pass" : "fail").Append(',');
            text.Append(pass ? "pass" : "fail").Append('\n');
            File.WriteAllText(path, text.ToString());
            return path;
        }
    }
}
