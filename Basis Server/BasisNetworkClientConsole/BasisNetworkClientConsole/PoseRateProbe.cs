using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using Basis.Network.Core;

namespace Basis.Network
{
    /// <summary>
    /// BASIS_POSE_PROBE=1: counts, per sender, the avatar poses the server delivers to this client:
    /// frames a second (keyframes, deltas, bundled), distinct sequence numbers, repeats, arrival spacing
    /// and the interval the server stamps on them. A receiver plays each pose over its stamped interval,
    /// so poses arriving faster than that interval (or repeated) play back in slow motion.
    /// </summary>
    public static class PoseRateProbe
    {
        public static bool Enabled;
        public static int BaseIntervalMs = 50;

        private sealed class Sender
        {
            public readonly object Gate = new();
            public long Keyframes, Deltas, Bundled, Repeats, Backwards;
            public readonly HashSet<byte> Sequences = new();
            public int LastSequence = -1;
            public long LastArrivalTicks;
            public double GapSumMs, GapMinMs = double.MaxValue, GapMaxMs;
            public long Gaps;
            public int IntervalMinMs = int.MaxValue, IntervalMaxMs;
            public long IntervalSumMs, Intervals;
            public readonly Dictionary<int, long> Qualities = new();
        }

        private static readonly ConcurrentDictionary<ushort, Sender> Senders = new();

        /// <summary>A per-quality keyframe frame: [playerId:1|2][interval:1][sequence:1]...</summary>
        public static void NoteKeyframe(byte channel, byte[] buffer, int start, int length, bool viaBundle)
        {
            if (!Enabled || buffer == null) return;
            bool large = BasisNetworkCommons.IsLargePlayerIdChannel(channel);
            int need = (large ? 2 : 1) + 2;
            if (length < need || start + need > buffer.Length) return;
            ushort playerId = large ? (ushort)(buffer[start] | (buffer[start + 1] << 8)) : buffer[start];
            int p = start + (large ? 2 : 1);
            Note(playerId, buffer[p], buffer[p + 1], BasisNetworkCommons.GetQualityFromChannel(channel), delta: false, viaBundle);
        }

        /// <summary>A delta frame: [header:1][playerId:1|2][interval:1][sequence:1][baseSeq:1]...</summary>
        public static void NoteDelta(byte[] buffer, int start, int length, bool viaBundle)
        {
            if (!Enabled || buffer == null || length < 1) return;
            byte header = buffer[start];
            if (BasisNetworkCommons.IsDeltaControlHeader(header)) return;
            bool large = BasisNetworkCommons.DeltaHeaderLargeId(header);
            int need = 1 + (large ? 2 : 1) + 3;
            if (length < need || start + need > buffer.Length) return;
            int p = start + 1;
            ushort playerId = large ? (ushort)(buffer[p] | (buffer[p + 1] << 8)) : buffer[p];
            p += large ? 2 : 1;
            Note(playerId, buffer[p], buffer[p + 1], BasisNetworkCommons.DeltaHeaderQuality(header), delta: true, viaBundle);
        }

        private static void Note(ushort playerId, byte intervalByte, byte sequence, int quality, bool delta, bool viaBundle)
        {
            long now = Stopwatch.GetTimestamp();
            Sender s = Senders.GetOrAdd(playerId, _ => new Sender());
            lock (s.Gate)
            {
                if (delta) s.Deltas++; else s.Keyframes++;
                if (viaBundle) s.Bundled++;
                if (!s.Sequences.Add(sequence)) s.Repeats++;
                if (s.LastSequence >= 0)
                {
                    byte forward = unchecked((byte)(sequence - s.LastSequence));
                    if (forward >= 128) s.Backwards++;
                }
                s.LastSequence = sequence;
                if (s.LastArrivalTicks != 0)
                {
                    double gap = (now - s.LastArrivalTicks) * 1000.0 / Stopwatch.Frequency;
                    s.GapSumMs += gap;
                    s.Gaps++;
                    if (gap < s.GapMinMs) s.GapMinMs = gap;
                    if (gap > s.GapMaxMs) s.GapMaxMs = gap;
                }
                s.LastArrivalTicks = now;
                int ms = BasisNetworkCommons.DecodeAvatarIntervalMs(intervalByte, BaseIntervalMs);
                if (ms < s.IntervalMinMs) s.IntervalMinMs = ms;
                if (ms > s.IntervalMaxMs) s.IntervalMaxMs = ms;
                s.IntervalSumMs += ms;
                s.Intervals++;
                s.Qualities[quality] = s.Qualities.TryGetValue(quality, out long q) ? q + 1 : 1;
            }
        }

        /// <summary>One line per sender since the last report, then the counts start again.</summary>
        public static string Report(double seconds)
        {
            if (Senders.IsEmpty) return "[PoseProbe] no avatar frames from anyone yet.";
            var sb = new StringBuilder();
            foreach (var kv in Senders.OrderBy(k => k.Key))
            {
                Sender s = kv.Value;
                lock (s.Gate)
                {
                    long frames = s.Keyframes + s.Deltas;
                    double playedSeconds = s.IntervalSumMs / 1000.0;
                    sb.Append($"[PoseProbe] sender {kv.Key}: {frames / seconds:F1} frames/s " +
                              $"(kf {s.Keyframes}, delta {s.Deltas}, bundled {s.Bundled}), " +
                              $"{s.Sequences.Count / seconds:F1} distinct seq/s, repeats {s.Repeats}, backwards {s.Backwards} | " +
                              $"arrival gap ms avg {(s.Gaps > 0 ? s.GapSumMs / s.Gaps : 0):F1} min {(s.Gaps > 0 ? s.GapMinMs : 0):F1} max {s.GapMaxMs:F1} | " +
                              $"stamped interval ms avg {(s.Intervals > 0 ? (double)s.IntervalSumMs / s.Intervals : 0):F1} min {(s.Intervals > 0 ? s.IntervalMinMs : 0)} max {s.IntervalMaxMs} | " +
                              $"a receiver would play {playedSeconds:F2} s of motion per {seconds:F2} s received (x{(playedSeconds > 0 ? seconds / playedSeconds : 0):F2} speed) | " +
                              $"quality {string.Join(",", s.Qualities.OrderBy(q => q.Key).Select(q => $"{q.Key}:{q.Value}"))}");
                    sb.Append('\n');
                    s.Keyframes = s.Deltas = s.Bundled = s.Repeats = s.Backwards = 0;
                    s.Sequences.Clear();
                    s.GapSumMs = 0; s.Gaps = 0; s.GapMinMs = double.MaxValue; s.GapMaxMs = 0;
                    s.IntervalMinMs = int.MaxValue; s.IntervalMaxMs = 0; s.IntervalSumMs = 0; s.Intervals = 0;
                    s.Qualities.Clear();
                }
            }
            return sb.ToString().TrimEnd('\n');
        }
    }
}
