using System;
using System.Net;

namespace DouyinPlayback
{
    // 固定時間與模擬節點，僅驗證判定邏輯，不啟動監看、網路探測或封鎖服務。
    internal static class MonitorTests
    {
        private static readonly DateTime Now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        private static int checks;

        [STAThread]
        private static int Main()
        {
            try
            {
                CheckProbeQuality();
                CheckConfirmation();
                CheckEarlyProbe();
                CheckFreshness();
                CheckRateWindow();
                CheckAlternates();
                CheckRotation();
                Console.WriteLine("PASS: {0} offline checks", checks);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("FAIL: " + error.Message);
                return 1;
            }
        }

        private static void Check(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
            checks++;
        }

        private static ProbeResult Probe(params double[] times) { return new ProbeResult(times); }

        private static void CheckProbeQuality()
        {
            var none = Probe();
            Check(none.Success == 0 && none.Median == null && none.Jitter == null, "全部失敗時不應捏造延遲或抖動");
            Check(none.Rate(30, false) == Quality.Poor, "全部失敗應判為不良");
            var single = Probe(30);
            Check(single.IsClearlyPoor, "僅成功一次應判為不良");
            Check(single.Median == 30 && single.Jitter == null, "僅成功一次時保留延遲且不顯示抖動");
            var legacy = ProbeResult.FromHistory(new NodeHistory { LastSuccess = 1, LastMedian = 30, LastJitter = 0 });
            Check(legacy.Median == 30 && legacy.Jitter == null, "舊版單筆握手紀錄不沿用無效的零抖動");
            var pair = Probe(41, 20);
            Check(pair.Median == 30.5 && pair.Jitter == 21, "成功兩次的中位數應保留小數");
            Check(Probe(65, 40, 50, 20).Median == 45, "四次成功取排序後中間兩筆平均");
            var good = Probe(50, 42, 29, 66, 30);
            Check(good.Median == 42 && good.Jitter == 37, "未排序的握手樣本應正確計算中位數和極差");
            Check(good.Rate(30, false) == Quality.Good, "五次穩定握手應判為優良");
            Check(!Probe(295, 299, 300).IsClearlyPoor, "中位數未達 300 ms 不應立即判為不良");
            Check(Probe(295, 300, 301).IsClearlyPoor, "中位數達 300 ms 應立即判為不良");
            Check(!Probe(20, 40, 169).IsClearlyPoor, "抖動未達 150 ms 不應立即判為不良");
            Check(Probe(20, 40, 170).IsClearlyPoor, "抖動達 150 ms 應立即判為不良");
        }

        private static void CheckConfirmation()
        {
            var partial = Probe(20, 30, 40);
            Check(partial.NeedsConfirmation(30), "只成功三次須複測");
            Check(partial.Rate(30, false) == Quality.Fair && partial.Rate(30, true) == Quality.Poor,
                "邊界樣本須確認後才評為不良");
            Check(!Probe(20, 30, 30, 40).NeedsConfirmation(30), "成功四次且延遲穩定不必複測");
            var slow = Probe(200, 200, 200, 200, 200);
            Check(slow.NeedsConfirmation(30) && !slow.NeedsConfirmation(50), "複測門檻取 200 ms 與五倍基準的較大值");
            Check(Probe(250, 250, 250, 250, 250).NeedsConfirmation(50), "剛好達五倍基準應複測");
            Check(!Probe(20, 25, 30, 35, 120).NeedsConfirmation(30), "抖動等於 100 ms 不必複測");
            Check(Probe(20, 25, 30, 35, 121).NeedsConfirmation(30), "抖動超過 100 ms 須複測");
        }

        private static Node Connected(string address)
        {
            return new Node { Endpoint = new IPEndPoint(IPAddress.Parse(address), 443), Connections = 1,
                Quality = Quality.Good, Measured = Now, Probe = Probe(20, 25, 30, 35, 40) };
        }

        private static Node CachedNode()
        {
            var node = Connected("192.0.2.5");
            node.Measured = Now.AddMinutes(-2);
            node.NextProbe = Now.AddMinutes(8);
            node.RateSamples = 1;
            return node;
        }

        // 以秒數推進取樣時間，無需啟動計時器或等待實際連線。
        private static bool Sample(Node node, int second, double? rtt = 200, bool active = true)
        {
            var time = Now.AddSeconds(second);
            node.LiveRtt = rtt;
            if (active) node.LastTraffic = time;
            return PlaybackMonitor.ShouldReprobe(node, time);
        }

        private static void CheckEarlyProbe()
        {
            var node = CachedNode();
            Check(!Sample(node, 0) && !Sample(node, 1) && Sample(node, 2), "連續三輪高延遲才提早複測");
            Check(node.Quality == Quality.Good && node.AvoidUntil == DateTime.MinValue, "提早複測本身不得降級或封鎖節點");

            node = CachedNode();
            Check(!Sample(node, 0) && !Sample(node, 1) && !Sample(node, 2, 40) && !Sample(node, 3),
                "延遲恢復後應重新累計");
            Check(!Sample(node, 4) && !Sample(node, 5, null) && !Sample(node, 6), "缺少 RTT 時應重新累計");
            Check(!Sample(node, 7) && !Sample(node, 8, 200, false) && !Sample(node, 9), "閒置時應重新累計");
            Check(!Sample(node, 10) && !Sample(node, 13) && !Sample(node, 14) && Sample(node, 15),
                "取樣中斷超過兩秒後須再累積三輪");

            node = CachedNode();
            node.Measured = Now.AddSeconds(-55);
            Check(!Sample(node, 0) && !Sample(node, 1) && !Sample(node, 2), "距上次探測未滿一分鐘不提早複測");
            node = CachedNode();
            node.Probe = Probe(70, 70, 70, 70, 70);
            Check(!Sample(node, 0) && !Sample(node, 1) && !Sample(node, 2), "RTT 未達上次握手中位數三倍不提早複測");
            node = CachedNode();
            Check(!Sample(node, 0, 179) && !Sample(node, 1, 179) && !Sample(node, 2, 179), "RTT 低於 180 ms 不提早複測");
            node.RateSamples = 0;
            Check(!Sample(node, 3) && !Sample(node, 4) && !Sample(node, 5), "無可比較的速率樣本時不提早複測");
        }

        private static void CheckFreshness()
        {
            Check(!PlaybackMonitor.IsRecentProbe(Now.AddTicks(1), Now), "時鐘倒退時不應採用未來的探測結果");
            Check(PlaybackMonitor.IsRecentProbe(Now.AddSeconds(-24), Now), "未滿 25 秒的探測結果仍可用");
            Check(!PlaybackMonitor.IsRecentProbe(Now.AddSeconds(-25), Now), "休眠後過期的探測結果應捨棄");
            Check(!Connected("192.0.2.1").IsUsable(Now.AddSeconds(-1)), "不能把時間在未來的節點當作替代");
        }

        private static void CheckRateWindow()
        {
            using (var trend = new ReceiveTrend())
            {
                trend.Add(Now.AddSeconds(-61), 99);
                trend.Add(Now.AddSeconds(-60), 0);
                trend.Add(Now.AddSeconds(-2), null);
                trend.Add(Now, 123);
                trend.Add(Now, 128);
                var rates = trend.RecentRates(Now);
                Check(rates.Length == 2 && rates[0] == 0 && rates[1] == 128,
                    "只保留 60 秒內的有效速率，同一時間不重複且零速率仍有效");
                Check(trend.RecentRates(Now.AddSeconds(1)).Length == 1, "標記卡頓時須依按下時間排除舊樣本");
                Check(ReceiveTrend.RateText(null) == "—" && ReceiveTrend.RateText(0) == "0 KiB/s", "缺少資料與實測零值要能區分");
                Check(ReceiveTrend.RateText(1024) == "1 MiB/s", "達到 1024 KiB/s 時改用 MiB/s");
                trend.Add(Now.AddSeconds(-1), 32);
                Check(trend.RecentRates(Now).Length == 1, "時鐘倒退時重設走勢");
                trend.Add(DateTime.MinValue, null);
                Check(trend.RecentRates(Now).Length == 0, "停止監看應清空走勢");
            }
        }

        private static void CheckAlternates()
        {
            var original = Connected("192.0.2.1");
            var other = Connected("192.0.2.2");
            var ipv6 = Connected("2001:db8::2");
            Check(!PlaybackMonitor.HasAlternate(original, new[] { original, ipv6 }), "自身與其他位址族均不能作為替代");
            Check(PlaybackMonitor.HasAlternate(original, new[] { ipv6, other }), "同位址族的其他節點可作為替代");
            Check(PlaybackMonitor.HasAlternate(ipv6, new[] { Connected("2001:db8::3") }), "IPv6 可使用 IPv6 替代");
            Check(other.IsUsable(Now.AddMinutes(10).AddTicks(-1)), "未滿十分鐘的合格結果仍有效");
            Check(!other.IsUsable(Now.AddMinutes(10)), "十分鐘前的探測結果已過期");
            other.AvoidUntil = Now.AddMinutes(1);
            Check(!other.IsUsable(Now), "暫時封鎖的節點不可用");
            other.AvoidUntil = DateTime.MinValue;
            other.Connections = 0;
            other.Attempts = 1;
            Check(!other.IsUsable(Now), "正在嘗試但未連上的節點不可用");
        }

        private static Node Blocked(int age, int idle)
        {
            return new Node { AvoidedAt = Now.AddSeconds(-age), Seen = Now.AddSeconds(-idle), AvoidUntil = Now.AddMinutes(5) };
        }

        private static void CheckRotation()
        {
            var recent = Blocked(19, 20);
            var retry = Blocked(30, 19);
            var active = Blocked(60, 60);
            active.Attempts = 1;
            Check(PlaybackMonitor.FindIdleBlock(new[] { recent, retry, active }, Now) == null,
                "封鎖或閒置不足二十秒，以及仍在重試的節點都不可替換");
            var ready = Blocked(20, 20);
            Check(PlaybackMonitor.FindIdleBlock(new[] { ready }, Now) == ready, "剛好滿二十秒可以替換");
            var oldest = Blocked(100, 50);
            Check(PlaybackMonitor.FindIdleBlock(new[] { ready, Blocked(80, 50), oldest, Blocked(120, 25) }, Now) == oldest,
                "先替換閒置最久的節點，同時閒置時優先替換最早封鎖者");
        }
    }
}
