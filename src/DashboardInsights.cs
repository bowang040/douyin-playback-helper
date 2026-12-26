using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace DouyinPlayback
{
    internal sealed partial class MainWindow
    {
        private readonly DashboardButton compact = new DashboardButton(), mark = new DashboardButton(),
            readOnlyAdmin = new DashboardButton();
        private readonly Label nodeInfo = new Label();
        private readonly Label[] metricHints = { new Label(), new Label(), new Label() };
        private bool miniMode, fillingRows, wasMaximized;
        private Rectangle normalBounds;
        private Size normalMinimum;
        private Padding normalPadding;
        private float sidebarWidth, metricHeight;
        private DateTime monitoringSince, lastMark;
        private MonitorSnapshot plotted;
        private double? plottedRate;

        private void RenderActivePage()
        {
            nav[1].Text = T("即時紀錄", "实时记录", "Log") + "  " + last.Events.Length;
            if (miniMode) return;
            if (activePage == 0) RenderNodes();
            if (activePage == 1) RenderEvents();
        }

        private void UpdateActionText()
        {
            compact.Text = miniMode ? T("展開總覽", "展开概览", "Expand") : T("迷你模式", "迷你模式", "Mini mode");
            mark.Text = DateTime.UtcNow - lastMark < TimeSpan.FromSeconds(2) ?
                T("已標記", "已标记", "Marked") : T("標記卡頓", "标记卡顿", "Mark stutter");
        }

        private void SetMiniMode(bool enabled)
        {
            if (miniMode == enabled) return;
            SuspendLayout();
            shell.SuspendLayout();
            body.SuspendLayout();
            cards.SuspendLayout();
            try
            {
                if (enabled)
                {
                    wasMaximized = WindowState == FormWindowState.Maximized;
                    if (wasMaximized) WindowState = FormWindowState.Normal;
                    normalBounds = Bounds;
                    normalMinimum = MinimumSize;
                    normalPadding = body.Padding;
                    sidebarWidth = shell.ColumnStyles[0].Width;
                    metricHeight = body.RowStyles[1].Height;
                }
                // 同一視窗沿用原圖與取樣記錄，切換尺寸時不重啟監看。
                miniMode = enabled;
                TopMost = enabled;
                MaximizeBox = !enabled;
                sidebar.Visible = pages.Visible = details.Visible = title.Visible = !enabled;
                heading.Padding = enabled ? new Padding(3, 18, 0, 0) : Padding.Empty;
                shell.ColumnStyles[0].Width = enabled ? 0 : sidebarWidth;
                body.Padding = enabled ? new Padding(11, 2, 6, 0) : normalPadding;
                for (int i = 0; i < 4; i++)
                {
                    cards.GetControlFromPosition(i, 0).Visible = !enabled || i == 3;
                    cards.ColumnStyles[i].Width = enabled ? (i == 3 ? 100 : 0) : cardWidths[i];
                }
                if (enabled)
                {
                    float scale = Math.Max(1, metricHeight / 148f);
                    MinimumSize = Size.Empty;
                    body.RowStyles[1].Height = 138 * scale;
                    ClientSize = new Size((int)(475 * scale), (int)(207 * scale));
                    MinimumSize = Size;
                    var area = Screen.FromRectangle(normalBounds).WorkingArea;
                    Location = new Point(Math.Max(area.Left, Math.Min(area.Right, normalBounds.Right) - Width),
                        Math.Max(area.Top, Math.Min(area.Bottom - Height, normalBounds.Top)));
                }
                else
                {
                    MinimumSize = normalMinimum;
                    body.RowStyles[1].Height = metricHeight;
                    Bounds = normalBounds;
                    if (wasMaximized) WindowState = FormWindowState.Maximized;
                }
                UpdateActionText();
            }
            finally
            {
                cards.ResumeLayout(true);
                body.ResumeLayout(true);
                shell.ResumeLayout(true);
                ResumeLayout(true);
            }
            Render();
        }

        private static string Remaining(DateTime expiry, DateTime now)
        {
            TimeSpan time = expiry - now;
            if (time < TimeSpan.Zero) time = TimeSpan.Zero;
            return time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"mm\:ss");
        }

        private string ProbeTime(Node node)
        {
            return node.Measured == DateTime.MinValue ? T("尚未探測", "尚未探测", "No probe yet") :
                T("上次探測 ", "上次探测 ", "Last probe ") + node.Measured.ToLocalTime().ToString("HH:mm:ss");
        }

        private void ShowNodeInfo()
        {
            Node node = grid.CurrentRow == null ? null : grid.CurrentRow.Tag as Node;
            nodeInfo.Visible = node != null;
            if (node == null) return;
            string extra = "";
            if (node.AvoidUntil != DateTime.MinValue)
            {
                string why = node.Probe == null ? "" : node.Probe.Success <= 1 ?
                    T("握手成功次數過少", "握手成功次数过少", "Too few handshakes") : node.Probe.Median >= 300 ?
                    T("握手延遲達 300 ms", "握手延迟达 300 ms", "Median ≥ 300 ms") : node.Probe.Jitter >= 150 ?
                    T("抖動達 150 ms", "抖动达 150 ms", "Jitter ≥ 150 ms") :
                    T("複測仍不良", "复测仍不良", "Poor on repeat probe");
                extra = why + T("，預計解除 ", "，预计解除 ", " · until ") + node.AvoidUntil.ToLocalTime().ToString("HH:mm:ss");
            }
            else if (node.Decision == NodeDecision.WaitingAlternate)
                extra = T("尚無同位址族的可用替代節點，保留連線", "尚无同地址族的可用替代节点，保留连接",
                    "Keeping this route until an alternate in the same IP family is available");
            else if (node.IsObserved)
                extra = T("連線取樣 ", "连接采样 ", "Sampled sockets ") + node.RateSamples + "/" + node.Connections;
            nodeInfo.Text = node.Endpoint + "   ·   " + ProbeTime(node) + "   ·   " +
                T("累計避開 ", "累计避开 ", "Past blocks ") + node.History.TimesAvoided +
                (extra == "" ? "" : "   ·   " + extra);
        }

        private void ResetMarkers()
        {
            plotted = null;
            trend.ClearMarkers();
        }

        private void RecordReceiveRate(MonitorSnapshot snapshot)
        {
            if (ReferenceEquals(plotted, snapshot)) return;
            plotted = snapshot;
            plottedRate = null;
            foreach (Node node in snapshot.Nodes)
                if (node.ReceiveRate.HasValue) plottedRate = plottedRate.GetValueOrDefault() + node.ReceiveRate.Value / 1024d;
            trend.Add(snapshot.SampledAt, plottedRate);
            if (snapshot.SampledAt == DateTime.MinValue) return;
            foreach (MonitorEvent item in snapshot.Events)
            {
                if (item.Time < monitoringSince || snapshot.SampledAt - item.Time > TimeSpan.FromSeconds(60)) continue;
                switch (item.Kind)
                {
                    case MonitorEventKind.Avoided:
                        trend.AddMarker(item.Time, T("封鎖", "阻止", "Blocked"), red); break;
                    case MonitorEventKind.Released:
                        trend.AddMarker(item.Time, T("解除", "解除", "Released"), amber); break;
                    case MonitorEventKind.Stutter:
                        trend.AddMarker(item.Time, T("卡頓", "卡顿", "Stutter"), accent); break;
                }
            }
        }

        private void UpdateSummary(Node[] nodes)
        {
            UpdateActionText();
            RecordReceiveRate(last);
            int connected = nodes.Count(n => n.IsObserved && n.AvoidUntil == DateTime.MinValue);
            int blocked = nodes.Count(n => n.AvoidUntil != DateTime.MinValue);
            int waiting = nodes.Count(n => n.IsObserved && n.AvoidUntil == DateTime.MinValue &&
                (n.Decision == NodeDecision.WaitingCapacity || n.Decision == NodeDecision.WaitingAlternate));
            int sockets = nodes.Sum(n => n.Connections), samples = nodes.Sum(n => n.RateSamples);
            metricValues[0].Text = connected.ToString();
            metricValues[1].Text = blocked.ToString();
            metricValues[2].Text = waiting.ToString();
            metricValues[1].ForeColor = blocked > 0 ? red : ink;
            metricValues[2].ForeColor = waiting > 0 ? amber : ink;
            metricHints[0].Text = T("TCP 連線 ", "TCP 连接 ", "Sockets ") + sockets;
            metricHints[1].Text = T("上限 ", "上限 ", "Limit ") + PlaybackMonitor.MaxAvoided;
            metricHints[2].Text = T("探測中 ", "探测中 ", "Probing ") + nodes.Count(n => n.Decision == NodeDecision.Probing);
            if (miniMode)
            {
                status.Text = last.Error != null || last.WfpError != null ? T("請查看總覽", "请查看概览", "Check overview") :
                    !last.HasProcess ? T("等待抖音", "等待抖音", "Waiting") :
                    last.IsOptimizing && last.WfpReady && last.ResumeSeconds == 0 ?
                        T("自動避開中", "自动避开中", "Auto-avoid on") : T("監看中", "监测中", "Monitoring");
            }
            metricValues[3].Text = ReceiveTrend.RateText(plottedRate);
            metricValues[3].ForeColor = plottedRate.HasValue ? DashboardTheme.Mint : secondary;
            string coverage = T("已取樣 ", "已采样 ", "Sampled ") + samples + "/" + sockets;
            if (samples > 0 && samples < sockets)
                coverage = T("部分取樣 ", "部分采样 ", "Partial ") + samples + "/" + sockets;
            else if (!monitoring) coverage = T("尚未開始", "尚未开始", "Ready");
            else if (!last.HasProcess) coverage = T("等待抖音", "等待抖音", "Waiting for Douyin");
            else if (!elevated) coverage = T("需管理員權限", "需管理员权限", "Admin required");
            else if (sockets == 0) coverage = T("等待連線", "等待连接", "Waiting for TCP");
            else if (samples == 0) coverage = T("尚無可比較樣本", "尚无可比较样本", "No sample pair yet");
            graphWindow.Text = miniMode ?
                T("連線 ", "连接 ", "Active ") + connected + T("  ·  封鎖 ", "  ·  阻止 ", "  ·  Blocked ") + blocked :
                T("最近 60 秒", "最近 60 秒", "Last 60 seconds");
            graphWindow.Text += Environment.NewLine + coverage;
            graphWindow.ForeColor = samples > 0 && samples < sockets ? amber : secondary;
            trend.EmptyText = !monitoring ? T("開始監看後顯示走勢", "开始监测后显示走势", "Start monitoring to see rates") :
                !elevated ? T("請在「設定」選擇「管理員監看」", "请在「设置」选择「管理员监测」", "Use admin monitoring in Settings") : coverage;
        }

        private void MarkStutter()
        {
            DateTime now = DateTime.UtcNow;
            if (!monitoring || !last.HasProcess || now - lastMark < TimeSpan.FromSeconds(2)) return;
            lastMark = now;
            double[] rates = trend.RecentRates(now);
            // 記下有效樣本的摘要，缺少取樣不能視作零流量，也不代表影片一定卡頓。
            string summary = rates.Length == 0 ? T("無速率取樣", "无速率采样", "No rate samples") :
                T("近 60 秒取樣 ", "近 60 秒采样 ", "Samples in 60 s ") + rates.Length +
                T("  平均 ", "  平均 ", "  Mean ") + ReceiveTrend.RateText(rates.Average()) +
                T("  最低 ", "  最低 ", "  Min ") + ReceiveTrend.RateText(rates.Min());
            summary += T("  暫時封鎖 ", "  临时阻止 ", "  Blocked ") + last.Nodes.Count(n => n.AvoidUntil != DateTime.MinValue);
            monitor.MarkStutter(now, summary);
            trend.AddMarker(now, T("卡頓", "卡顿", "Stutter"), accent);
            UpdateActionText();
        }
    }
}
