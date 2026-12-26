using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace DouyinPlayback
{
    internal enum MonitorEventKind { Detected, Cached, Measured, AwaitingAlternate, Avoided, StillSeen, Released, WfpError, Stutter }
    internal enum NodeDecision { Monitoring, Probing, Kept, WaitingAlternate, WaitingCapacity, WfpError }

    internal sealed class MonitorEvent
    {
        public DateTime Time;
        public string Endpoint, Detail;
        public MonitorEventKind Kind;
        public ProbeResult Probe;
        public Quality Quality;
    }

    internal sealed class Node
    {
        public IPEndPoint Endpoint;
        public DateTime Seen, Measured, AvoidUntil, NextProbe, LastRetryLog, LastTraffic, AvoidedAt;
        public double? LiveRtt;
        public double? ReceiveRate;
        public int Connections, Attempts, RateSamples;
        public int HighRttSamples;
        public DateTime LastHighRtt, LastEarlyProbe;
        public ulong Received;
        public ProbeResult Probe;
        public Quality Quality;
        public NodeDecision Decision;
        public NodeHistory History;

        public bool IsObserved { get { return Connections + Attempts > 0; } }

        public int ActivityPriority(DateTime now)
        {
            if (!IsObserved) return 0;
            if (now - LastTraffic <= TimeSpan.FromSeconds(8)) return 3;
            return Attempts > 0 ? 2 : 1;
        }

        public bool IsUsable(DateTime now)
        {
            return Connections > 0 && AvoidUntil == DateTime.MinValue && Probe != null &&
                Probe.Success >= 4 && (Quality == Quality.Good || Quality == Quality.Fair) &&
                Measured <= now && now - Measured < TimeSpan.FromMinutes(10);
        }
    }

    internal sealed class MonitorSnapshot
    {
        public bool Running, HasProcess, IsOptimizing, HasPath, WfpReady;
        public DateTime SampledAt;
        public int ResumeSeconds;
        public string Error, HistoryError, WfpError;
        public string[] Proxy = new string[0];
        public Node[] Nodes = new Node[0];
        public MonitorEvent[] Events = new MonitorEvent[0];
    }

    internal sealed class PlaybackMonitor : IDisposable
    {
        internal const int MaxAvoided = 8;
        private static readonly TimeSpan RotationAge = TimeSpan.FromSeconds(20);

        private sealed class Avoided
        {
            public ulong Id;
            public DateTime Until;
            public TimeSpan Expires;
        }

        private readonly object gate = new object();
        private readonly bool elevated;
        private readonly System.Threading.Timer timer;
        private readonly Dictionary<string, Node> nodes = new Dictionary<string, Node>();
        private readonly Dictionary<string, Avoided> avoided = new Dictionary<string, Avoided>();
        private Dictionary<string, ulong> priorBytes = new Dictionary<string, ulong>();
        private readonly Dictionary<string, Task<CompletedProbe>> probes = new Dictionary<string, Task<CompletedProbe>>();
        private readonly Queue<MonitorEvent> events = new Queue<MonitorEvent>();
        private readonly Stopwatch elapsed = Stopwatch.StartNew();
        private CancellationTokenSource probeCancellation = new CancellationTokenSource();
        private Dictionary<string, NodeHistory> history;
        private string network = "";
        private Settings settings;
        private FilterSession filter;
        private TcpStatistics statistics;
        private volatile MonitorSnapshot snapshot = new MonitorSnapshot();
        private TimeSpan historySaved;
        private readonly Dictionary<AddressFamily, DateTime> lastUsable = new Dictionary<AddressFamily, DateTime>();
        private DateTime retryWfp, resumeAvoidance, previousSample;
        private int refreshNetwork = 1;
        private bool dirty, running, disposed;
        private string historyError, wfpError;

        public MonitorSnapshot Snapshot { get { return snapshot; } }

        public PlaybackMonitor(Settings settings, bool elevated)
        {
            this.elevated = elevated;
            this.settings = settings.Copy();
            history = Settings.LoadHistory();
            timer = new System.Threading.Timer(Poll);
            NetworkChange.NetworkAddressChanged += NetworkChanged;
        }

        public void Apply(Settings next)
        {
            lock (gate)
            {
                if (!String.Equals(settings.Path, next.Path, StringComparison.OrdinalIgnoreCase))
                {
                    ClearAvoidance();
                    nodes.Clear();
                    CancelProbes();
                    ResetTraffic();
                }
                if (!next.Optimize)
                {
                    ClearAvoidance();
                    resumeAvoidance = DateTime.MinValue;
                }
                settings = next.Copy();
                if (running) timer.Change(0, 1000);
            }
        }

        public void Start()
        {
            lock (gate)
            {
                running = true;
                timer.Change(0, 1000);
            }
        }

        public void Stop()
        {
            lock (gate)
            {
                running = false;
                timer.Change(Timeout.Infinite, Timeout.Infinite);
                ClearAvoidance();
                CancelProbes();
                nodes.Clear();
                ResetTraffic();
                SaveHistoryIfPossible();
                snapshot = new MonitorSnapshot { Events = events.Reverse().ToArray() };
            }
        }

        public void ClearHistory()
        {
            lock (gate)
            {
                Settings.SaveHistory(new Dictionary<string, NodeHistory>());
                ClearAvoidance();
                nodes.Clear();
                CancelProbes();
                ResetTraffic();
                history.Clear();
                historyError = null;
                dirty = false;
            }
        }

        public void ReleaseAvoidance()
        {
            lock (gate)
            {
                resumeAvoidance = DateTime.UtcNow.AddSeconds(30);
                ClearAvoidance("manual");
            }
        }

        public void MarkStutter(DateTime time, string summary)
        {
            lock (gate)
            {
                if (running && !disposed) Log(MonitorEventKind.Stutter, null, time, summary);
            }
        }

        private void NetworkChanged(object sender, EventArgs args)
        {
            Interlocked.Exchange(ref refreshNetwork, 1);
        }

        private void Poll(object ignored)
        {
            if (!System.Threading.Monitor.TryEnter(gate)) return;
            var next = new MonitorSnapshot { Running = true, SampledAt = DateTime.UtcNow };
            try
            {
                if (!running || disposed) return;
                Tick(next, next.SampledAt);
                if (dirty && elapsed.Elapsed - historySaved > TimeSpan.FromSeconds(30)) SaveHistoryIfPossible();
                next.HistoryError = historyError;
                next.Events = events.Reverse().ToArray();
                snapshot = next;
            }
            catch (Exception error)
            {
                ClearAvoidance();
                next.Error = error.Message;
                next.Events = events.Reverse().ToArray();
                snapshot = next;
            }
            finally { System.Threading.Monitor.Exit(gate); }
        }

        private void Tick(MonitorSnapshot next, DateTime now)
        {
            if (Interlocked.Exchange(ref refreshNetwork, 0) == 1)
            {
                ClearAvoidance();
                nodes.Clear();
                CancelProbes();
                ResetTraffic();
                network = NetworkKey();
            }
            ExpireAvoidance(now);
            next.HasPath = WindowsTcp.ValidPath(settings.Path);
            if (!next.HasPath)
            {
                ClearAvoidance();
                return;
            }
            var pids = WindowsTcp.ProcessIds(settings.Path);
            next.HasProcess = pids.Count > 0;
            if (!next.HasProcess)
            {
                ClearAvoidance();
                nodes.Clear();
                CancelProbes();
                ResetTraffic();
                return;
            }

            var allRows = WindowsTcp.Read();
            // SYN_SENT 也納入觀察，否則只看得到已經連上的節點。
            var appRows = allRows.Where(row => (row.State == 3 || row.State == 5) && pids.Contains(row.ProcessId)).ToArray();
            next.Proxy = ProxyCandidates(appRows.Where(row => row.State == 5).ToArray(), allRows, pids);
            var direct = appRows.Where(row => row.RemotePort == 443 && WindowsTcp.IsPublic(row.Remote))
                .GroupBy(row => row.Endpoint.ToString()).Take(150).ToArray();
            var currentBytes = new Dictionary<string, ulong>();
            foreach (Node node in nodes.Values)
            {
                // 每輪只呈現當次成功取得的資料，避免斷線或取樣失敗後沿用舊數值。
                node.Connections = node.Attempts = node.RateSamples = 0;
                node.Received = 0;
                node.ReceiveRate = node.LiveRtt = null;
            }
            foreach (var group in direct)
            {
                Node node = GetNode(group.Key, group.First().Endpoint, now);
                node.Connections = group.Count(row => row.State == 5);
                node.Attempts = group.Count(row => row.State == 3);
                if (elevated && node.Connections > 0) SampleGroup(group, node, currentBytes, now);
                if (node.AvoidUntil < now || now - node.LastRetryLog < TimeSpan.FromSeconds(8)) continue;
                if (node.Attempts > 0)
                {
                    Log(MonitorEventKind.StillSeen, node, now);
                    node.LastRetryLog = now;
                }
            }
            priorBytes = currentBytes;
            previousSample = now;
            foreach (string key in nodes.Where(pair => !pair.Value.IsObserved && !probes.ContainsKey(pair.Key) &&
                pair.Value.AvoidUntil == DateTime.MinValue &&
                now - pair.Value.Seen > TimeSpan.FromMinutes(3)).Select(pair => pair.Key).ToArray())
                nodes.Remove(key);

            next.IsOptimizing = settings.Optimize && elevated;
            CollectAndStartProbes(now);
            if (next.IsOptimizing)
            {
                EnsureFilter(now);
                Evaluate(now);
            }
            next.WfpReady = filter != null;
            next.WfpError = wfpError;
            next.ResumeSeconds = Math.Max(0, (int)Math.Ceiling((resumeAvoidance - now).TotalSeconds));
            next.Nodes = nodes.Values.OrderByDescending(node => node.AvoidUntil)
                .ThenByDescending(node => node.ActivityPriority(now)).ThenByDescending(node => node.Seen)
                .Select(CopyNode).ToArray();
        }

        private Node GetNode(string key, IPEndPoint endpoint, DateTime now)
        {
            Node node;
            if (!nodes.TryGetValue(key, out node))
            {
                string historyKey = network + "|" + key;
                NodeHistory entry;
                if (!history.TryGetValue(historyKey, out entry))
                {
                    entry = new NodeHistory { Seen = now };
                    history[historyKey] = entry;
                }
                node = new Node { Endpoint = endpoint, History = entry };
                nodes.Add(key, node);
                Log(MonitorEventKind.Detected, node, now);
                if (entry.LastQuality == (int)Quality.Good && entry.LastProbe <= now &&
                    now - entry.LastProbe < TimeSpan.FromMinutes(10))
                {
                    node.Probe = ProbeResult.FromHistory(entry);
                    node.Quality = Quality.Good;
                    node.Measured = entry.LastProbe;
                    node.NextProbe = entry.LastProbe.AddMinutes(10);
                    node.Decision = NodeDecision.Kept;
                    Log(MonitorEventKind.Cached, node, now);
                }
            }
            node.Seen = now;
            return node;
        }

        private void SampleGroup(IEnumerable<TcpRow> group, Node node, Dictionary<string, ulong> currentBytes, DateTime now)
        {
            if (statistics == null) statistics = new TcpStatistics();
            double seconds = (now - previousSample).TotalSeconds;
            bool validInterval = seconds > 0 && seconds <= 5;
            ulong received = 0, mostBytes = 0, delta = 0, mostNewBytes = 0;
            uint latency = 0;
            foreach (TcpRow row in group.Where(row => row.State == 5).Take(12))
            {
                ulong bytes;
                uint rtt, retries;
                if (!statistics.TrySample(row, out bytes, out rtt, out retries)) continue;
                received += bytes;
                // 以同一個 socket 的位元組差值比較，避免連線關閉或切換時誤判速率。
                string key = row.ProcessId + "|" + new IPEndPoint(row.Local, row.LocalPort) + "|" + node.Endpoint;
                ulong previous;
                if (validInterval && priorBytes.TryGetValue(key, out previous) && bytes >= previous)
                {
                    ulong increase = bytes - previous;
                    delta += increase;
                    node.RateSamples++;
                    // 優先看本輪接收量最大的連線。若它缺少 RTT，避免用閒置連線代替。
                    if (increase > mostNewBytes)
                    {
                        mostNewBytes = increase;
                        latency = rtt;
                    }
                }
                currentBytes[key] = bytes;
                // 首次取樣或沒有流量時，仍可顯示現有連線的 RTT，但不據此觸發複測。
                if (mostNewBytes == 0 && rtt > 0 && (latency == 0 || bytes > mostBytes))
                {
                    latency = rtt;
                    mostBytes = bytes;
                }
            }
            node.Received = received;
            node.LiveRtt = latency == 0 ? (double?)null : latency;
            if (node.RateSamples > 0)
            {
                node.ReceiveRate = delta / seconds;
                if (delta >= 16 * 1024) node.LastTraffic = now;
            }
        }

        private void ResetTraffic()
        {
            priorBytes.Clear();
            previousSample = DateTime.MinValue;
        }

        internal static bool ShouldReprobe(Node node, DateTime now)
        {
            // 只用本輪接收至少 16 KiB 的活躍節點。RTT 異常只安排複測，不直接變更評級。
            bool elevatedRtt = node.Quality == Quality.Good && node.IsUsable(now) &&
                node.Decision != NodeDecision.Probing && node.NextProbe > now &&
                now - node.Measured >= TimeSpan.FromMinutes(1) &&
                now - node.LastEarlyProbe >= TimeSpan.FromMinutes(1) &&
                node.RateSamples > 0 && node.LastTraffic == now && node.Probe.Median.HasValue &&
                node.LiveRtt >= Math.Max(180, node.Probe.Median.Value * 3);
            if (!elevatedRtt)
            {
                node.HighRttSamples = 0;
                return false;
            }

            // 每秒取樣一次。系統休眠、漏樣或計時器短時間重入都不能算成連續異常。
            double gap = (now - node.LastHighRtt).TotalSeconds;
            if (gap < 0.5 || gap > 2) node.HighRttSamples = 0;
            node.LastHighRtt = now;
            return ++node.HighRttSamples >= 3;
        }

        internal static bool IsRecentProbe(DateTime time, DateTime now)
        {
            return time <= now && now - time < TimeSpan.FromSeconds(25);
        }

        private void CollectAndStartProbes(DateTime now)
        {
            foreach (var pending in probes.Where(item => item.Value.IsCompleted).ToArray())
            {
                probes.Remove(pending.Key);
                Node node;
                if (!nodes.TryGetValue(pending.Key, out node) || pending.Value.IsCanceled) continue;
                if (pending.Value.IsFaulted)
                {
                    var ignored = pending.Value.Exception;
                    node.NextProbe = now.AddSeconds(10);
                    node.Decision = NodeDecision.Monitoring;
                    continue;
                }
                CompletedProbe result = pending.Value.Result;
                // 休眠或程式暫停後可能收到很久以前的結果，必須先重新探測才能用它判定。
                if (!IsRecentProbe(result.StartedAt, now))
                {
                    node.Decision = NodeDecision.Monitoring;
                    node.NextProbe = now;
                    continue;
                }
                node.Probe = result.Result;
                node.Quality = result.Quality;
                node.Measured = now;
                node.NextProbe = node.Quality == Quality.Good ? now.AddMinutes(10) : now.AddSeconds(25);
                node.Decision = node.Quality == Quality.Poor ? NodeDecision.Monitoring : NodeDecision.Kept;
                node.History.Seen = node.History.LastProbe = now;
                node.History.LastQuality = (int)node.Quality;
                node.History.LastSuccess = node.Probe.Success;
                node.History.LastMedian = node.Probe.Median;
                node.History.LastJitter = node.Probe.Jitter;
                dirty = true;
                Log(MonitorEventKind.Measured, node, now);
            }

            // 並行探測數有上限，連線表掃描不會等 TCP 逾時。
            double[] good = nodes.Values.Where(node => node.Quality == Quality.Good && node.IsUsable(now))
                .Select(node => node.Probe.Median.GetValueOrDefault(30)).OrderBy(value => value).ToArray();
            double baseline = good.Length == 0 ? 30 : ProbeResult.MedianOfSorted(good);
            var due = new List<Node>();
            foreach (Node node in nodes.Values)
            {
                bool early = ShouldReprobe(node, now);
                if (node.IsObserved && (node.NextProbe <= now || early) &&
                    node.AvoidUntil == DateTime.MinValue && !probes.ContainsKey(node.Endpoint.ToString()))
                    due.Add(node);
            }
            foreach (Node node in due.OrderByDescending(node => node.ActivityPriority(now)).ThenBy(node => node.Measured)
                .Take(6 - probes.Count).ToArray())
            {
                // 名額不足時下輪重新檢查，避免因先前的短暫尖峰排入過時的複測。
                if (node.NextProbe > now) node.LastEarlyProbe = now;
                node.Decision = NodeDecision.Probing;
                probes.Add(node.Endpoint.ToString(), NodeProbe.Measure(node.Endpoint, baseline, probeCancellation.Token));
            }
        }

        private void EnsureFilter(DateTime now)
        {
            if (filter != null || now < retryWfp) return;
            try
            {
                filter = new FilterSession(settings.Path);
                wfpError = null;
            }
            catch (InvalidOperationException error)
            {
                retryWfp = now.AddSeconds(15);
                wfpError = error.Message;
                Log(MonitorEventKind.WfpError, null, now, error.Message);
            }
        }

        private void Evaluate(DateTime now)
        {
            var usable = nodes.Values.Where(node => node.IsUsable(now)).ToArray();
            foreach (var node in usable) lastUsable[node.Endpoint.AddressFamily] = now;
            foreach (string key in avoided.Keys.ToArray())
            {
                DateTime last;
                if (!lastUsable.TryGetValue(nodes[key].Endpoint.AddressFamily, out last) ||
                    now - last > TimeSpan.FromSeconds(25))
                    ReleaseBlock(key, now, "no-alternate");
            }
            if (now < resumeAvoidance) return;
            int added = 0;
            foreach (Node node in nodes.Values.Where(node => node.Quality == Quality.Poor &&
                node.Probe != null && node.AvoidUntil == DateTime.MinValue && node.IsObserved &&
                IsRecentProbe(node.Measured, now))
                .OrderByDescending(node => node.ActivityPriority(now))
                .ThenBy(node => node.Probe.Success).ThenByDescending(node => node.Probe.Median))
            {
                if (node.Decision == NodeDecision.Probing) continue;
                if (!HasAlternate(node, usable))
                {
                    if (node.Decision != NodeDecision.WaitingAlternate)
                        Log(MonitorEventKind.AwaitingAlternate, node, now);
                    node.Decision = NodeDecision.WaitingAlternate;
                    continue;
                }
                if (filter == null || now < retryWfp)
                {
                    node.Decision = NodeDecision.WfpError;
                    continue;
                }
                Node replacement = avoided.Count < MaxAvoided ? null : FindIdleBlock(
                    avoided.Keys.Select(key => nodes[key]), now);
                if ((avoided.Count >= MaxAvoided && replacement == null) || added >= 2)
                {
                    node.Decision = NodeDecision.WaitingCapacity;
                    continue;
                }
                try
                {
                    // 先確認新規則，再釋出久未出現的舊規則。失敗時讓 WFP 工作階段一併清理。
                    ulong id = filter.Block(node.Endpoint);
                    if (replacement != null) ReleaseBlock(replacement.Endpoint.ToString(), now, "rotated");
                    node.AvoidUntil = now.AddMinutes(settings.Cooldown);
                    node.AvoidedAt = now;
                    avoided.Add(node.Endpoint.ToString(), new Avoided {
                        Id = id, Until = node.AvoidUntil, Expires = elapsed.Elapsed.Add(TimeSpan.FromMinutes(settings.Cooldown))
                    });
                    node.History.LastAvoided = now;
                    node.History.TimesAvoided++;
                    dirty = true;
                    added++;
                    wfpError = null;
                    Log(MonitorEventKind.Avoided, node, now);
                }
                catch (InvalidOperationException error)
                {
                    // 規則寫入後若讀回失敗，重建工作階段以回收可能殘留的規則。
                    ClearAvoidance();
                    retryWfp = now.AddSeconds(15);
                    wfpError = error.Message;
                    node.Decision = NodeDecision.WfpError;
                    Log(MonitorEventKind.WfpError, node, now, error.Message);
                }
            }
        }

        internal static Node FindIdleBlock(IEnumerable<Node> blocked, DateTime now)
        {
            return blocked.Where(node => !node.IsObserved &&
                now - node.Seen >= RotationAge && now - node.AvoidedAt >= RotationAge)
                .OrderBy(node => node.Seen).ThenBy(node => node.AvoidedAt).FirstOrDefault();
        }

        internal static bool HasAlternate(Node node, IEnumerable<Node> usable)
        {
            return usable.Any(other => other != node && other.Endpoint.AddressFamily == node.Endpoint.AddressFamily);
        }

        private void Log(MonitorEventKind kind, Node node, DateTime now, string detail = null)
        {
            if (events.Count == 250) events.Dequeue();
            events.Enqueue(new MonitorEvent { Kind = kind, Time = now, Detail = detail,
                Endpoint = node == null ? null : node.Endpoint.ToString(),
                Probe = node == null ? null : node.Probe, Quality = node == null ? Quality.Pending : node.Quality });
        }

        private void CancelProbes()
        {
            probeCancellation.Cancel();
            foreach (var probe in probes.Values) WatchAbandonedProbe(probe);
            probes.Clear();
            probeCancellation.Dispose();
            probeCancellation = new CancellationTokenSource();
        }

        private static void WatchAbandonedProbe(Task task)
        {
            task.ContinueWith(probe => { var ignored = probe.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        }

        private void ExpireAvoidance(DateTime now)
        {
            TimeSpan current = elapsed.Elapsed;
            foreach (string key in avoided.Where(pair => pair.Value.Until <= now || pair.Value.Expires <= current)
                .Select(pair => pair.Key).ToArray())
                ReleaseBlock(key, now, "expired");
        }

        private void ReleaseBlock(string key, DateTime now, string reason)
        {
            filter.Unblock(avoided[key].Id);
            avoided.Remove(key);
            ResetBlockedNode(nodes[key], now, reason);
        }

        private void ResetBlockedNode(Node node, DateTime now, string reason)
        {
            node.AvoidUntil = DateTime.MinValue;
            node.Decision = NodeDecision.Monitoring;
            node.NextProbe = now;
            node.Measured = DateTime.MinValue;
            Log(MonitorEventKind.Released, node, now, reason);
        }

        private void ClearAvoidance(string reason = null)
        {
            if (filter != null) { filter.Dispose(); filter = null; }
            foreach (string key in avoided.Keys)
                if (nodes.ContainsKey(key))
                    ResetBlockedNode(nodes[key], DateTime.UtcNow, reason);
            avoided.Clear();
            lastUsable.Clear();
            retryWfp = DateTime.MinValue;
            wfpError = null;
        }

        private static string[] ProxyCandidates(TcpRow[] appRows, List<TcpRow> all, HashSet<int> pids)
        {
            var localLinks = appRows.Where(row => IPAddress.IsLoopback(Normalize(row.Remote))).ToArray();
            var proxyPids = new HashSet<int>(all.Where(row => row.State == 5 && !pids.Contains(row.ProcessId) &&
                IPAddress.IsLoopback(Normalize(row.Local)) && localLinks.Any(link =>
                    link.LocalPort == row.RemotePort && link.RemotePort == row.LocalPort &&
                    Normalize(link.Local).Equals(Normalize(row.Remote)) &&
                    Normalize(link.Remote).Equals(Normalize(row.Local))))
                .Select(row => row.ProcessId));
            if (proxyPids.Count == 0) return new string[0];
            var candidates = all.Where(row => row.State == 5 && proxyPids.Contains(row.ProcessId) &&
                WindowsTcp.IsPublic(row.Remote)).Select(row => row.Endpoint.ToString()).Distinct().Take(12).ToList();
            if (candidates.Count == 0) candidates.AddRange(localLinks.Select(row => row.Endpoint.ToString()).Distinct().Take(6));
            return candidates.ToArray();
        }

        private static IPAddress Normalize(IPAddress ip) { return ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip; }

        private static string NetworkKey()
        {
            string route = String.Join("|", NetworkInterface.GetAllNetworkInterfaces()
                .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up &&
                    adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .Select(adapter => adapter.Id + "/" + String.Join(",", adapter.GetIPProperties()
                    .GatewayAddresses.Select(gateway => gateway.Address.ToString()).OrderBy(address => address)))
                .OrderBy(identity => identity));
            using (var hash = System.Security.Cryptography.SHA256.Create())
                return Convert.ToBase64String(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(route))).Substring(0, 16);
        }

        private static Node CopyNode(Node node)
        {
            return new Node { Endpoint = node.Endpoint, Connections = node.Connections, Attempts = node.Attempts,
                Received = node.Received, ReceiveRate = node.ReceiveRate, RateSamples = node.RateSamples, LiveRtt = node.LiveRtt,
                Probe = node.Probe, Quality = node.Quality, Measured = node.Measured, AvoidedAt = node.AvoidedAt,
                Seen = node.Seen, AvoidUntil = node.AvoidUntil, Decision = node.Decision,
                History = new NodeHistory { Samples = node.History.Samples, MeanLatency = node.History.MeanLatency,
                    TimesAvoided = node.History.TimesAvoided, LastAvoided = node.History.LastAvoided, Seen = node.History.Seen } };
        }

        private void SaveHistoryIfPossible()
        {
            if (!dirty) return;
            historySaved = elapsed.Elapsed;
            var recent = history.OrderByDescending(pair => pair.Value.Seen).Take(200)
                .ToDictionary(pair => pair.Key, pair => pair.Value);
            try { Settings.SaveHistory(recent); }
            catch (System.Security.SecurityException error) { historyError = error.Message; return; }
            catch (UnauthorizedAccessException error) { historyError = error.Message; return; }
            catch (System.IO.IOException error) { historyError = error.Message; return; }
            // 活躍節點仍引用既有紀錄，保留該物件供後續更新。
            foreach (var item in nodes)
                recent[network + "|" + item.Key] = item.Value.History;
            history = recent;
            historyError = null;
            dirty = false;
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                try { Stop(); }
                finally
                {
                    disposed = true;
                    NetworkChange.NetworkAddressChanged -= NetworkChanged;
                    timer.Dispose();
                    probeCancellation.Dispose();
                    if (statistics != null) statistics.Dispose();
                }
            }
        }
    }
}
