using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace DouyinPlayback
{
    internal enum Quality { Pending, Good, Fair, Poor }

    internal sealed class ProbeResult
    {
        public const int Attempts = 5;
        public int Success { get; private set; }
        public double? Median { get; private set; }
        public double? Jitter { get; private set; }

        public ProbeResult(IEnumerable<double> samples)
        {
            double[] times = samples.OrderBy(value => value).ToArray();
            Success = times.Length;
            if (Success == 0) return;
            Median = MedianOfSorted(times);
            // 只有一次成功時可顯示延遲，但無法比較兩次握手的時間差。
            if (Success >= 2) Jitter = times[Success - 1] - times[0];
        }

        internal static double MedianOfSorted(double[] times)
        {
            int middle = times.Length / 2;
            return times.Length % 2 == 1 ? times[middle] : (times[middle - 1] + times[middle]) / 2;
        }

        private ProbeResult() { }

        public static ProbeResult FromHistory(NodeHistory history)
        {
            return new ProbeResult { Success = history.LastSuccess,
                Median = history.LastSuccess > 0 ? history.LastMedian : null,
                Jitter = history.LastSuccess >= 2 ? history.LastJitter : null };
        }

        public bool IsClearlyPoor
        {
            get { return Success <= 1 || Median >= 300 || Jitter >= 150; }
        }

        public bool NeedsConfirmation(double baseline)
        {
            return Success < 4 || Median >= Math.Max(200, baseline * 5) || Jitter > 100;
        }

        public Quality Rate(double baseline, bool confirmed)
        {
            if (IsClearlyPoor || (confirmed && NeedsConfirmation(baseline))) return Quality.Poor;
            return Success == Attempts && Median <= Math.Max(80, baseline * 2.5) && Jitter <= 100
                ? Quality.Good : Quality.Fair;
        }
    }

    internal sealed class CompletedProbe
    {
        public DateTime StartedAt;
        public ProbeResult Result;
        public Quality Quality;
    }

    internal static class NodeProbe
    {
        public static async Task<CompletedProbe> Measure(IPEndPoint endpoint, double baseline, CancellationToken token)
        {
            DateTime startedAt = DateTime.UtcNow;
            ProbeResult result = await Batch(endpoint, token).ConfigureAwait(false);
            bool confirm = result.NeedsConfirmation(baseline) && !result.IsClearlyPoor;
            if (confirm)
            {
                await Task.Delay(500, token).ConfigureAwait(false);
                result = await Batch(endpoint, token).ConfigureAwait(false);
            }
            return new CompletedProbe { StartedAt = startedAt, Result = result, Quality = result.Rate(baseline, confirm) };
        }

        private static async Task<ProbeResult> Batch(IPEndPoint endpoint, CancellationToken token)
        {
            var results = new List<double>(ProbeResult.Attempts);
            for (int i = 0; i < ProbeResult.Attempts; i++)
            {
                token.ThrowIfCancellationRequested();
                double? sample = await Handshake(endpoint, token).ConfigureAwait(false);
                if (sample.HasValue) results.Add(sample.Value);
                if (i + 1 < ProbeResult.Attempts) await Task.Delay(80, token).ConfigureAwait(false);
            }
            return new ProbeResult(results);
        }

        private static async Task<double?> Handshake(IPEndPoint endpoint, CancellationToken token)
        {
            using (var client = new TcpClient(endpoint.AddressFamily))
            {
                var clock = Stopwatch.StartNew();
                try
                {
                    Task connect = client.ConnectAsync(endpoint.Address, endpoint.Port);
                    if (await Task.WhenAny(connect, Task.Delay(900, token)).ConfigureAwait(false) != connect)
                    {
                        ObserveFailure(connect);
                        token.ThrowIfCancellationRequested();
                        return null;
                    }
                    await connect.ConfigureAwait(false);
                    return clock.Elapsed.TotalMilliseconds;
                }
                catch (SocketException) { return null; }
            }
        }

        private static void ObserveFailure(Task task)
        {
            task.ContinueWith(fault => { var ignored = fault.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        }
    }
}
