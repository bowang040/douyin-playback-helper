using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace DouyinPlayback
{
    internal sealed partial class MainWindow : Form
    {
        private readonly bool elevated;
        private readonly string sid;
        private readonly EventWaitHandle foreground;
        private readonly PlaybackMonitor monitor;
        private readonly System.Windows.Forms.Timer refresh = new System.Windows.Forms.Timer { Interval = 600 };
        private readonly NotifyIcon tray = new NotifyIcon { Icon = SystemIcons.Application };
        private readonly Label title = new Label(), status = new Label(), pathLabel = new Label(), details = new Label();
        private readonly DashboardButton start = new DashboardButton(), stop = new DashboardButton(), hide = new DashboardButton(),
            browse = new DashboardButton(), clear = new DashboardButton(), release = new DashboardButton(),
            defaults = new DashboardButton(), uninstall = new DashboardButton();
        private readonly CheckBox optimize = new CheckBox(), startup = new CheckBox();
        private readonly ComboBox language = new ComboBox(), cooldown = new ComboBox();
        private readonly Label languageLabel = new Label(), cooldownLabel = new Label();
        private sealed class BufferedGrid : DataGridView
        {
            public BufferedGrid() { DoubleBuffered = true; }
        }
        private readonly DataGridView grid = new BufferedGrid();
        private readonly Panel nodesPage = new Panel(), eventsPage = new Panel();
        private readonly ListBox eventList = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true };
        private readonly ToolStripMenuItem trayShow = new ToolStripMenuItem(), trayExit = new ToolStripMenuItem();
        private MonitorSnapshot last;
        private MonitorEvent latestEvent;
        private Settings settings;
        private Labels words;
        private bool settingControls, monitoring, removed;

        private string T(string traditional, string simplified, string english)
        { return words.Get(traditional, simplified, english); }

        public MainWindow(bool elevated, string sid, EventWaitHandle foreground, bool onlyMonitor = false)
        {
            this.elevated = elevated;
            this.sid = sid;
            this.foreground = foreground;
            settings = Settings.Load();
            if (onlyMonitor) settings.Optimize = false;
            string[] paths = WindowsTcp.FindDouyin();
            if (!WindowsTcp.ValidPath(settings.Path) && paths.Length == 1) settings.Path = paths[0];
            monitor = new PlaybackMonitor(settings, elevated);
            BuildLayout();
            BindEvents();
            Translate();
            Shown += (sender, args) =>
            {
                if (!WindowsTcp.ValidPath(settings.Path) && paths.Length > 1) ChoosePath(paths);
                if (elevated && (settings.Optimize || onlyMonitor)) StartMonitoring();
            };
            refresh.Start();
        }

        public void RunInBackground()
        {
            if (!IsHandleCreated) CreateHandle();
            StartMonitoring();
            tray.Visible = true;
            Hide();
        }

        private void BuildLayout()
        {
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 10);
            ClientSize = new Size(1230, 720);
            MinimumSize = new Size(1080, 620);
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
            tray.Icon = Icon;
            ForeColor = ink;
            BackColor = canvas;
            BuildDashboard();
            foreach (CheckBox option in new[] { optimize, startup })
            {
                option.AutoSize = true;
                option.Margin = new Padding(0, 5, 12, 4);
            }
            foreach (Label label in new[] { languageLabel, cooldownLabel })
            {
                label.AutoSize = true;
                label.Margin = new Padding(0, 6, 4, 4);
            }
            foreach (ComboBox combo in new[] { language, cooldown })
            {
                combo.DropDownStyle = ComboBoxStyle.DropDownList;
                combo.Margin = new Padding(0, 0, 12, 0);
                combo.FlatStyle = FlatStyle.Flat;
                combo.BackColor = panelHeader;
                combo.ForeColor = ink;
            }
            language.Items.AddRange(new object[] { "繁體中文", "简体中文", "English" });
            language.Width = 103;
            cooldown.Width = 82;
            cooldown.Items.AddRange(Settings.Cooldowns.Cast<object>().ToArray());
            ConfigureGrid();
            var menu = new ContextMenuStrip();
            menu.Items.AddRange(new ToolStripItem[] { trayShow, trayExit });
            tray.ContextMenuStrip = menu;
        }

        private static FlowLayoutPanel Row(params Control[] controls)
        {
            var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true,
                Margin = new Padding(0, 6, 0, 7), Padding = Padding.Empty };
            row.Controls.AddRange(controls);
            return row;
        }

        private void ConfigureGrid()
        {
            grid.Dock = DockStyle.Fill;
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = grid.AllowUserToDeleteRows = grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.MultiSelect = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.BackgroundColor = DashboardTheme.Surface;
            grid.GridColor = edge;
            grid.BorderStyle = BorderStyle.None;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.ColumnHeadersHeight = 35;
            grid.RowTemplate.Height = 39;
            grid.DefaultCellStyle = new DataGridViewCellStyle { ForeColor = ink, BackColor = DashboardTheme.Surface,
                SelectionBackColor = selection, SelectionForeColor = ink, Padding = new Padding(9, 0, 5, 0) };
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = panelHeader, ForeColor = secondary,
                SelectionBackColor = panelHeader, SelectionForeColor = secondary, Font = new Font(Font.FontFamily, 9, FontStyle.Regular),
                Padding = new Padding(9, 0, 4, 0) };
            grid.Margin = new Padding(0, 2, 0, 2);
            float[] widths = { 21, 17, 11, 10, 13, 9, 9, 10 };
            for (int i = 0; i < widths.Length; i++)
                grid.Columns.Add(new DataGridViewTextBoxColumn { FillWeight = widths[i],
                    SortMode = DataGridViewColumnSortMode.NotSortable });
            grid.Columns[0].DefaultCellStyle.Font = new Font("Consolas", 10);
            for (int i = 2; i < grid.Columns.Count; i++)
            {
                grid.Columns[i].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                grid.Columns[i].DefaultCellStyle.Padding = new Padding(1, 0, 5, 0);
                grid.Columns[i].HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
            }
            grid.CellPainting += PaintNodeStatus;
        }

        private void BindEvents()
        {
            start.Click += (sender, args) => StartMonitoring();
            stop.Click += (sender, args) => StopMonitoring();
            hide.Click += (sender, args) => RunInBackground();
            browse.Click += (sender, args) => ChoosePath(WindowsTcp.FindDouyin());
            clear.Click += (sender, args) => Perform(() =>
            {
                if (Confirm(T("清除這台電腦記下的節點品質紀錄？", "清除这台电脑记录的节点质量？", "Clear the node history on this PC?")))
                    monitor.ClearHistory();
            });
            release.Click += (sender, args) => Perform(() => monitor.ReleaseAvoidance());
            defaults.Click += (sender, args) => Perform(() =>
            {
                var next = new Settings { Path = settings.Path };
                SaveSettings(next);
                Translate();
            });
            uninstall.Click += (sender, args) => Perform(Uninstall);
            startup.CheckedChanged += (sender, args) =>
            {
                if (!settingControls) UpdateSettings(next => next.Startup = startup.Checked);
            };
            optimize.CheckedChanged += (sender, args) =>
            {
                if (!settingControls) SetOptimization();
            };
            cooldown.SelectedIndexChanged += (sender, args) =>
            {
                if (!settingControls && cooldown.SelectedItem != null)
                    UpdateSettings(next => next.Cooldown = (int)cooldown.SelectedItem);
            };
            language.SelectedIndexChanged += (sender, args) =>
            {
                if (settingControls || language.SelectedIndex < 0) return;
                UpdateSettings(next => next.Language = new[] { "zh-TW", "zh-CN", "en" }[language.SelectedIndex]);
                Translate();
            };
            trayShow.Click += (sender, args) => ShowWindow();
            trayExit.Click += (sender, args) => Close();
            tray.DoubleClick += (sender, args) => ShowWindow();
            eventList.KeyDown += (sender, args) =>
            {
                if (args.Control && args.KeyCode == Keys.C && eventList.SelectedItem != null)
                {
                    Perform(() => Clipboard.SetText(eventList.SelectedItem.ToString()));
                    args.SuppressKeyPress = true;
                }
            };
            BindDashboard();
            refresh.Tick += (sender, args) =>
            {
                if (foreground.WaitOne(0)) ShowWindow();
                if (ReferenceEquals(last, monitor.Snapshot)) return;
                if (Visible && WindowState != FormWindowState.Minimized) Render();
                else RecordReceiveRate(monitor.Snapshot);
            };
            FormClosing += (sender, args) =>
            {
                refresh.Stop();
                try { monitor.Dispose(); }
                catch (Exception error) { if (!removed) ShowError(error); }
                tray.Visible = false;
            };
            FormClosed += (sender, args) => { refresh.Dispose(); tray.Dispose(); };
        }

        private void Translate()
        {
            words = new Labels(settings.Language);
            Text = T("抖音連線優化工具", "抖音连接优化工具", "Douyin Playback Helper") + " v6";
            tray.Text = Text;
            start.Text = T("開始監看", "开始监测", "Start monitoring");
            stop.Text = T("停止監看", "停止监测", "Stop");
            hide.Text = T("背景運行", "后台运行", "Background");
            browse.Text = T("抖音程式路徑", "抖音程序路径", "Douyin path");
            optimize.Text = T("自動避開慢節點", "自动避开慢节点", "Auto-avoid slow nodes");
            startup.Text = T("登入 Windows 時監看", "登录 Windows 时监测", "Monitor at sign-in");
            cooldownLabel.Text = T("冷卻（分鐘）", "冷却（分钟）", "Cooldown (min)");
            cooldown.AccessibleName = cooldownLabel.Text;
            languageLabel.Text = T("語言", "语言", "Language");
            language.AccessibleName = languageLabel.Text;
            release.Text = T("解除暫時封鎖", "解除临时阻止", "Release blocks");
            clear.Text = T("清除學習紀錄", "清除学习记录", "Clear history");
            defaults.Text = T("恢復預設設定", "恢复默认设置", "Restore defaults");
            uninstall.Text = T("移除工具", "移除工具", "Remove tool");
            trayShow.Text = T("開啟監看視窗", "打开监测窗口", "Open monitor");
            trayExit.Text = T("退出並解除封鎖", "退出并解除阻止", "Exit and release blocks");
            grid.AccessibleName = T("節點連線品質", "节点连接质量", "Node connection quality");
            eventList.AccessibleName = T("即時探測和避開紀錄", "实时探测和避开记录", "Live probe and avoidance log");
            string[] headers = { T("連線節點", "连接节点", "Endpoint"), T("目前狀態", "当前状态", "Status"),
                T("握手延遲", "握手延迟", "Median"), T("抖動", "抖动", "Jitter"),
                T("接收速率", "接收速率", "Rx rate"),
                T("成功", "成功", "Success"), "RTT",
                T("剩餘時間", "剩余时间", "Left") };
            for (int i = 0; i < headers.Length; i++) grid.Columns[i].HeaderText = headers[i];
            TranslateDashboard();
            latestEvent = null;
            ResetMarkers();
            SyncControls();
            Render();
        }

        private void SyncControls()
        {
            settingControls = true;
            try
            {
                optimize.Checked = settings.Optimize && elevated;
                startup.Checked = settings.Startup;
                cooldown.SelectedItem = settings.Cooldown;
                language.SelectedIndex = settings.Language == "en" ? 2 : settings.Language == "zh-CN" ? 1 : 0;
            }
            finally { settingControls = false; }
        }

        private void Render()
        {
            last = monitor.Snapshot;
            pathLabel.Text = WindowsTcp.ValidPath(settings.Path) ? settings.Path :
                T("請選擇抖音的 douyin.exe。", "请选择抖音的 douyin.exe。", "Choose your douyin.exe.");
            start.Enabled = !monitoring && WindowsTcp.ValidPath(settings.Path);
            stop.Enabled = monitoring;
            start.Visible = !monitoring;
            stop.Visible = monitoring;
            hide.Enabled = WindowsTcp.ValidPath(settings.Path);
            release.Enabled = last.Nodes.Any(node => node.AvoidUntil != DateTime.MinValue);
            release.Visible = release.Enabled;
            mark.Visible = monitoring;
            mark.Enabled = monitoring && last.Running && last.HasProcess;
            compact.Visible = monitoring;
            if (last.Error != null) status.Text = T("監看錯誤　", "监测错误　", "Monitor error  ") + last.Error;
            else if (!monitoring) status.Text = T("待命 · 開始監看後，在抖音播放影片。", "待命 · 开始监测后，在抖音播放视频。", "Ready · Start monitoring, then play a video in Douyin.");
            else if (!last.Running) status.Text = T("正在讀取連線…", "正在读取连接…", "Reading connections…");
            else if (!last.HasPath) status.Text = T("找不到抖音程式。", "找不到抖音程序。", "Douyin executable unavailable.");
            else if (!last.HasProcess) status.Text = T("等待抖音開啟…", "等待抖音打开…", "Waiting for Douyin…");
            else if (last.WfpError != null) status.Text = T("Windows 封鎖規則發生錯誤　", "Windows 阻止规则出错　", "Windows filtering error  ") + last.WfpError;
            else if (last.IsOptimizing && last.ResumeSeconds > 0)
                status.Text = T("已解除封鎖 · 暫停自動避開 ", "已解除阻止 · 暂停自动避开 ", "Blocks released · auto-avoid resumes in ") +
                    last.ResumeSeconds + T(" 秒", " 秒", " s");
            else if (last.IsOptimizing && last.WfpReady)
                status.Text = T("監看中 · 自動避開已啟用", "监测中 · 自动避开已启用", "Monitoring · auto-avoid on");
            else if (last.IsOptimizing) status.Text = T("監看中 · 正在連接 Windows 封鎖服務", "监测中 · 正在连接 Windows 阻止服务", "Monitoring · opening Windows filtering session");
            else status.Text = T("監看中", "监测中", "Monitoring");
            details.Text = last.Proxy.Length > 0
                ? T("可能的代理上游　", "可能的代理上游　", "Possible proxy upstreams  ") + String.Join("  ", last.Proxy)
                : T("每個節點測 5 次 TCP 握手。抖動是最快與最慢一次的差距。", "每个节点测 5 次 TCP 握手。抖动是最快与最慢一次的差距。",
                    "Five TCP handshakes per node. Jitter is the difference between the fastest and slowest.");
            if (last.HistoryError != null)
                details.Text += "\n" + T("無法儲存學習紀錄。", "无法保存学习记录。", "Could not save node history.");
            RenderDashboard();
            RenderActivePage();
        }

        private void RenderNodes()
        {
            if (last == null || miniMode || activePage != 0) return;
            var visible = FilterNodes(last.Nodes).ToArray();
            string selected = grid.CurrentRow == null ? null : grid.CurrentRow.Cells[0].Value as string;
            int scroll = grid.FirstDisplayedScrollingRowIndex;
            string top = scroll < 0 ? null : grid.Rows[scroll].Cells[0].Value as string;
            int topIndex = -1, rowIndex = 0;
            fillingRows = true;
            grid.SuspendLayout();
            try
            {
                while (grid.Rows.Count > visible.Length) grid.Rows.RemoveAt(grid.Rows.Count - 1);
                if (grid.Rows.Count < visible.Length) grid.Rows.Add(visible.Length - grid.Rows.Count);
                foreach (Node node in visible)
                {
                    bool blocked = node.AvoidUntil != DateTime.MinValue;
                    var row = grid.Rows[rowIndex];
                    row.Tag = node;
                    object[] values = { node.Endpoint.ToString(), NodeStatus(node),
                        TimeText(node.Probe == null ? null : node.Probe.Median),
                        TimeText(node.Probe == null ? null : node.Probe.Jitter),
                        ReceiveTrend.RateText(node.ReceiveRate / 1024d),
                        node.Probe == null ? "—" : node.Probe.Success + "/" + ProbeResult.Attempts,
                        TimeText(node.LiveRtt), blocked ? Remaining(node.AvoidUntil, last.SampledAt) : "—" };
                    // 每秒只更新有變更的儲存格，避免清單因背景取樣反覆重繪。
                    for (int col = 0; col < values.Length; col++)
                        if (!Object.Equals(row.Cells[col].Value, values[col])) row.Cells[col].Value = values[col];
                    row.Cells[4].ToolTipText = node.IsObserved && node.Received > 0 ?
                        T("目前 TCP 連線的累計接收量　",
                            "当前 TCP 连接的累计接收量　", "Total bytes received on current TCP connections  ") +
                        (node.Received / 1024d).ToString("0") + " KiB" : "";
                    row.Cells[2].ToolTipText = ProbeTime(node);
                    row.Cells[7].ToolTipText = blocked ? node.AvoidUntil.ToLocalTime().ToString("HH:mm:ss") : "";
                    string endpoint = node.Endpoint.ToString();
                    if (endpoint == selected && grid.CurrentCell != row.Cells[0]) grid.CurrentCell = row.Cells[0];
                    if (endpoint == top) topIndex = rowIndex;
                    rowIndex++;
                }
                if (grid.Visible && visible.Length > 0 && scroll >= 0)
                    grid.FirstDisplayedScrollingRowIndex = topIndex >= 0 ? topIndex : Math.Min(scroll, visible.Length - 1);
            }
            finally { fillingRows = false; grid.ResumeLayout(); }
            RenderNodeEmptyState(visible.Length);
            ShowNodeInfo();
        }

        private string NodeStatus(Node node)
        {
            if (node.AvoidUntil != DateTime.MinValue) return T("已暫時封鎖", "已临时阻止", "Blocked");
            if (!node.IsObserved) return T("暫未連線", "暂未连接", "Not connected");
            switch (node.Decision)
            {
                case NodeDecision.Probing: return T("探測中", "探测中", "Probing");
                case NodeDecision.WaitingAlternate: return T("不良 · 等待替代", "不良 · 等待替代", "Waiting for route");
                case NodeDecision.WaitingCapacity: return T("不良 · 等待名額", "不良 · 等待名额", "Waiting for slot");
                case NodeDecision.WfpError: return T("不良 · 封鎖未生效", "不良 · 阻止未生效", "Rule failed");
            }
            if (node.Probe != null) return QualityText(node.Quality);
            return node.Attempts > 0 ? T("正在嘗試連線", "正在尝试连接", "Connecting") :
                T("等待探測", "等待探测", "Awaiting probe");
        }

        private string QualityText(Quality quality)
        {
            switch (quality)
            {
                case Quality.Good: return T("優良", "优良", "Good");
                case Quality.Fair: return T("普通", "普通", "Fair");
                case Quality.Poor: return T("不良", "不良", "Poor");
                default: return T("未評估", "未评估", "Pending");
            }
        }

        private static string TimeText(double? milliseconds)
        {
            return milliseconds.HasValue ? milliseconds.Value.ToString("0.#") + " ms" : "—";
        }

        private void RenderEvents()
        {
            MonitorEvent newest = last.Events.FirstOrDefault();
            if (newest != null && ReferenceEquals(newest, latestEvent)) return;
            MonitorEvent previousEvent = latestEvent;
            latestEvent = newest;
            var selected = eventList.SelectedItem;
            eventList.BeginUpdate();
            try
            {
                int added = previousEvent == null ? -1 : Array.IndexOf(last.Events, previousEvent);
                if (added < 0)
                {
                    eventList.Items.Clear();
                    eventList.HorizontalExtent = 0;
                    added = last.Events.Length;
                }
                for (int i = added - 1; i >= 0; i--)
                {
                    string entry = EventText(last.Events[i]);
                    eventList.Items.Insert(0, entry);
                    eventList.HorizontalExtent = Math.Max(eventList.HorizontalExtent, TextRenderer.MeasureText(entry, Font).Width + 22);
                }
                while (eventList.Items.Count > last.Events.Length) eventList.Items.RemoveAt(eventList.Items.Count - 1);
                if (selected != null && eventList.Items.Contains(selected)) eventList.SelectedItem = selected;
            }
            finally { eventList.EndUpdate(); }
            copyLog.Enabled = eventList.Items.Count > 0;
        }

        private string EventText(MonitorEvent item)
        {
            string text;
            switch (item.Kind)
            {
                case MonitorEventKind.Stutter:
                    return item.Time.ToLocalTime().ToString("HH:mm:ss") +
                        T("  手動標記卡頓  ", "  手动标记卡顿  ", "  Stutter marked  ") + item.Detail;
                case MonitorEventKind.Detected: text = T("偵測到新節點", "检测到新节点", "New node detected"); break;
                case MonitorEventKind.Cached: text = T("沿用近期測量", "沿用近期测量", "Recent result reused"); break;
                case MonitorEventKind.Measured: text = T("完成探測", "完成探测", "Probe finished"); break;
                case MonitorEventKind.AwaitingAlternate: text = T("等待可用替代節點", "等待可用替代节点", "Waiting for a usable alternate"); break;
                case MonitorEventKind.Avoided: text = T("Windows 已加入暫時封鎖", "Windows 已加入临时阻止", "Windows accepted temporary block"); break;
                case MonitorEventKind.StillSeen: text = T("封鎖期間仍觀察到連線嘗試", "阻止期间仍观察到连接尝试",
                    "Connection attempt observed during block"); break;
                case MonitorEventKind.Released: text = ReleaseText(item.Detail); break;
                default: text = T("Windows 封鎖規則錯誤 ", "Windows 阻止规则错误 ", "Windows filter error ") + item.Detail; break;
            }
            string line = item.Time.ToLocalTime().ToString("HH:mm:ss") + "  " + text + "  " + item.Endpoint;
            if (item.Probe != null)
                line += "  |  " + QualityText(item.Quality) + "  |  " + T("延遲 ", "延迟 ", "Median ") + TimeText(item.Probe.Median) +
                    "  |  " + T("抖動 ", "抖动 ", "Jitter ") + TimeText(item.Probe.Jitter) +
                    "  |  " + T("成功 ", "成功 ", "Success ") + item.Probe.Success + "/" + ProbeResult.Attempts;
            return line;
        }

        private string ReleaseText(string reason)
        {
            switch (reason)
            {
                case "rotated": return T("釋放閒置封鎖，讓給正在連線的節點", "释放闲置阻止，让给正在连接的节点",
                    "Released idle rule to make room for a current node");
                case "no-alternate": return T("失去可用替代節點，解除封鎖", "失去可用替代节点，解除阻止",
                    "Block released because no alternate remained");
                case "manual": return T("手動解除封鎖，暫停自動避開 30 秒", "手动解除阻止，暂停自动避开 30 秒",
                    "Block released manually. Auto-avoid paused for 30 seconds.");
                default: return T("已解除封鎖", "已解除阻止", "Block released");
            }
        }

        private void StartMonitoring()
        {
            if (monitoring) return;
            monitoring = true;
            monitoringSince = DateTime.UtcNow;
            monitor.Start();
            Render();
        }

        private void StopMonitoring()
        {
            if (miniMode) SetMiniMode(false);
            monitoring = false;
            Perform(monitor.Stop);
            Render();
        }

        private void ShowWindow()
        {
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            if (!ReferenceEquals(last, monitor.Snapshot)) Render();
            Activate();
            tray.Visible = false;
        }

        private void SetOptimization()
        {
            if (!optimize.Checked) { UpdateSettings(next => next.Optimize = false); return; }
            if (elevated) { UpdateSettings(next => next.Optimize = true); StartMonitoring(); return; }
            RequestElevation(true);
        }

        private void RequestElevation(bool enableAvoidance)
        {
            string message = enableAvoidance ? T("啟用後，工具會暫時阻擋抖音連到反覆劣化的 TCP 節點。是否使用 Windows 管理員權限重新開啟？",
                "启用后，工具会暂时阻止抖音连接反复劣化的 TCP 节点。是否使用 Windows 管理员权限重新打开？",
                "Auto-avoid temporarily blocks Douyin's repeatedly degraded TCP endpoints. Reopen with Windows administrator rights?") :
                T("以管理員權限重新開啟並讀取速率及 RTT？自動避開將保持關閉。",
                    "以管理员权限重新打开并读取速率及 RTT？自动避开将保持关闭。",
                    "Reopen as administrator to read transfer rates and RTT? Auto-avoid will be off.");
            if (!Confirm(message)) { SyncControls(); return; }
            try
            {
                var next = settings.Copy();
                next.Optimize = enableAvoidance;
                if (enableAvoidance) next.Save();
                var launch = new ProcessStartInfo(Application.ExecutablePath, "--upgrade " + sid + (enableAvoidance ? "" : " --monitor-only"))
                    { UseShellExecute = true, Verb = "runas" };
                using (var process = Process.Start(launch))
                    if (process == null) throw new InvalidOperationException("Unable to restart.");
                Close();
            }
            catch (Win32Exception error)
            {
                if (error.NativeErrorCode != 1223) ShowError(error);
                if (enableAvoidance) Perform(() => settings.Save());
                SyncControls();
            }
            catch (Exception error)
            {
                ShowError(error);
                if (enableAvoidance) Perform(() => settings.Save());
                SyncControls();
            }
        }

        private void ChoosePath(string[] detected)
        {
            string chosen = null;
            if (detected.Length > 0)
            {
                using (var form = new Form { Text = browse.Text, Font = Font, Size = new Size(800, 245),
                    StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false })
                {
                    var list = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true };
                    list.Items.AddRange(detected);
                    list.SelectedIndex = Math.Max(0, Array.IndexOf(detected, settings.Path));
                    var select = new Button { Text = T("使用此路徑", "使用此路径", "Use selected path"),
                        AutoSize = true, DialogResult = DialogResult.OK };
                    var manual = new Button { Text = T("瀏覽…", "浏览…", "Browse…"),
                        AutoSize = true, DialogResult = DialogResult.Retry };
                    var actions = Row(select, manual);
                    actions.Dock = DockStyle.Bottom;
                    form.Controls.Add(list);
                    form.Controls.Add(actions);
                    form.AcceptButton = select;
                    list.DoubleClick += (sender, args) => { if (list.SelectedItem != null) form.DialogResult = DialogResult.OK; };
                    DialogResult answer = form.ShowDialog(this);
                    if (answer == DialogResult.OK) chosen = list.SelectedItem as string;
                    else if (answer != DialogResult.Retry) return;
                }
            }
            if (chosen == null)
                using (var dialog = new OpenFileDialog { Title = browse.Text, Filter = "douyin.exe|douyin.exe",
                    FileName = "douyin.exe", CheckFileExists = true })
                    if (dialog.ShowDialog(this) == DialogResult.OK) chosen = dialog.FileName;
            if (chosen == null) return;
            if (!WindowsTcp.ValidPath(chosen))
            {
                MessageBox.Show(this, T("請選擇已安裝的 douyin.exe。", "请选择已安装的 douyin.exe。", "Select the installed douyin.exe."),
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            UpdateSettings(next => next.Path = Path.GetFullPath(chosen));
            Render();
        }

        private void Uninstall()
        {
            if (!Confirm(T("停止監看、清除設定和登入項目，並在檔案總管選取本工具？接著可將它移到資源回收筒。",
                "停止监测、清除设置和登录项，并在文件资源管理器中选中本工具？随后可将其移入回收站。",
                "Stop monitoring, clear settings and sign-in startup, and select the executable in File Explorer for recycling?"))) return;
            monitoring = false;
            monitor.Stop();
            Settings.Unregister();
            removed = true;
            try
            {
                var explorer = new ProcessStartInfo("explorer.exe", "/select,\"" + Application.ExecutablePath + "\"")
                    { UseShellExecute = true };
                using (Process.Start(explorer)) { }
            }
            finally { Close(); }
        }

        private bool Confirm(string message)
        {
            return MessageBox.Show(this, message, Text, MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private void UpdateSettings(Action<Settings> update)
        {
            Perform(() =>
            {
                var next = settings.Copy();
                update(next);
                SaveSettings(next);
            });
            SyncControls();
        }

        private void SaveSettings(Settings next)
        {
            next.Save();
            monitor.Apply(next);
            settings = next;
        }

        private void Perform(Action action)
        {
            try { action(); }
            catch (Exception error) { ShowError(error); }
        }

        private void ShowError(Exception error) { MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
}
