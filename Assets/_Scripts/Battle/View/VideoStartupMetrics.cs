using System;
using System.Text;
using UnityEngine;

namespace GIC.Battle
{
    internal sealed class VideoStartupMetrics
    {
        internal enum Stage { Admission, Prepare, Seek, Decode, Retry }
        internal enum Path { Cold, WarmReady, WarmPending, AimReady, AimPending }

        private static readonly int[] BucketUpperMs = { 16, 33, 50, 80, 120, 180, 250, 400, 650, 1000, 1600, 2500 };
        private readonly int[,] _histogram = new int[5, BucketUpperMs.Length + 1];
        private readonly int[] _visible = new int[5], _expired = new int[5];
        private readonly double[,] _stageTotal = new double[5, 5];
        private double _maxMs;

        internal struct Request
        {
            private VideoStartupMetrics _metrics;
            private double _requested, _enteredStage;
            private Stage _stage;
            private Path _path;
            internal double Admission, Prepare, Seek, Decode, Retry;

            internal void Begin(VideoStartupMetrics metrics)
            {
                this = default;
                if (metrics == null) return;
                _metrics = metrics;
                _requested = _enteredStage = Time.realtimeSinceStartupAsDouble;
            }

            internal void Admitted(Path path)
            {
                _path = path;
                Enter(Stage.Prepare);
            }

            internal void Enter(Stage stage)
            {
                if (_metrics == null || _stage == stage) return;
                Advance(Time.realtimeSinceStartupAsDouble);
                _stage = stage;
            }

            private void Advance(double now)
            {
                double ms = Math.Max(0d, (now - _enteredStage) * 1000d);
                switch (_stage)
                {
                    case Stage.Admission: Admission += ms; break;
                    case Stage.Prepare: Prepare += ms; break;
                    case Stage.Seek: Seek += ms; break;
                    case Stage.Decode: Decode += ms; break;
                    case Stage.Retry: Retry += ms; break;
                }
                _enteredStage = now;
            }

            internal void FirstFrame()
            {
                if (_metrics == null) return;
                double now = Time.realtimeSinceStartupAsDouble;
                Advance(now);
                _metrics.Record(_path, (now - _requested) * 1000d, this);
                Cancel();
            }

            internal void Expire()
            {
                if (_metrics == null) return;
                ++_metrics._expired[(int)_stage];
                Cancel();
            }

            internal void Cancel() { _metrics = null; }
        }

        private void Record(Path path, double ms, Request request)
        {
            int index = (int)path, bucket = 0;
            while (bucket < BucketUpperMs.Length && ms > BucketUpperMs[bucket]) ++bucket;
            ++_visible[index];
            ++_histogram[index, bucket];
            _stageTotal[index, (int)Stage.Admission] += request.Admission;
            _stageTotal[index, (int)Stage.Prepare] += request.Prepare;
            _stageTotal[index, (int)Stage.Seek] += request.Seek;
            _stageTotal[index, (int)Stage.Decode] += request.Decode;
            _stageTotal[index, (int)Stage.Retry] += request.Retry;
            _maxMs = Math.Max(_maxMs, ms);
        }

        private string Percentile(int path, double percentile)
        {
            int remaining = (int)Math.Ceiling(_visible[path] * percentile);
            for (int i = 0; i < BucketUpperMs.Length; ++i)
            {
                remaining -= _histogram[path, i];
                if (remaining <= 0) return $"<={BucketUpperMs[i]}";
            }
            return $">{BucketUpperMs[BucketUpperMs.Length - 1]}";
        }

        internal string Summary()
        {
            int expired = 0, visible = 0;
            foreach (int count in _visible) visible += count;
            foreach (int count in _expired) expired += count;
            if (visible + expired == 0) return null;
            var line = new StringBuilder("[UnitView.VideoPerf] skill request-to-first-frame ms");
            line.Append($" visible={visible} expired={expired}(admission={_expired[0]},prepare={_expired[1]},seek={_expired[2]},decode={_expired[3]},retry={_expired[4]}) max={_maxMs:F0}");
            for (int i = 0; i < _visible.Length; ++i)
            {
                int count = _visible[i];
                if (count == 0) continue;
                line.Append($" | {(Path)i}: n={count} p50{Percentile(i, 0.5)} p95{Percentile(i, 0.95)} avg(admit/prepare/seek/frame/retry)=" +
                    $"{_stageTotal[i, 0] / count:F0}/{_stageTotal[i, 1] / count:F0}/{_stageTotal[i, 2] / count:F0}/{_stageTotal[i, 3] / count:F0}/{_stageTotal[i, 4] / count:F0}");
            }
            return line.ToString();
        }
    }
}
