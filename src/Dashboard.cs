using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace DouyinPlayback
{
    internal sealed partial class MainWindow
    {
        private static readonly Color ink = DashboardTheme.Text, secondary = DashboardTheme.Muted;
        private static readonly Color canvas = DashboardTheme.Canvas, edge = DashboardTheme.Stroke;
        private static readonly Color panelHeader = DashboardTheme.Raised, selection = Color.FromArgb(47, 44, 69);
        private static readonly Color accent = DashboardTheme.Accent;
        private static readonly Color red = DashboardTheme.Rose, amber = DashboardTheme.Amber;

        private readonly Label sampleTime = new Label(), displayed = new Label(), empty = new Label();
        private readonly Label searchLabel = new Label(), logHint = new Label(), brand = new Label(), graphWindow = new Label();
        private readonly Label systemHeading = new Label(), learningHeading = new Label();
        private readonly Label[] metricLabels = { new Label(), new Label(), new Label(), new Label() };
        private readonly Label[] metricValues = { new Label(), new Label(), new Label(), new Label() };
        private readonly DashboardButton[] nav = { new DashboardButton(), new DashboardButton(), new DashboardButton() };
        private readonly DashboardButton[] filters = { new DashboardButton(), new DashboardButton(), new DashboardButton(),
            new DashboardButton(), new DashboardButton() };
        private readonly TextBox search = new TextBox { Width = 145, BorderStyle = BorderStyle.None };
        private readonly DashboardButton copyLog = new DashboardButton();
        private readonly Panel settingsPage = new Panel();
        private readonly ReceiveTrend trend = new ReceiveTrend();
        private TableLayoutPanel shell, body, cards, heading;
        private Control sidebar, pages;
        private static readonly float[] cardWidths = { 14, 14, 14, 58 };
        private int activePage, activeFilter;

        private void BuildDashboard()
        {
            SuspendLayout();
            shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 176));
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(shell);
            sidebar = BuildSidebar();
            shell.Controls.Add(sidebar, 0, 0);

            body = Stack(SizeType.AutoSize, SizeType.Absolute, SizeType.Percent, SizeType.AutoSize);
            body.RowStyles[1].Height = 148;
            body.Padding = new Padding(23, 14, 23, 10);
            shell.Controls.Add(body, 1, 0);
            body.Controls.Add(BuildHeader(), 0, 0);
            body.Controls.Add(BuildMetrics(), 0, 1);
            pages = BuildPages();
            body.Controls.Add(pages, 0, 2);
            StyleLabel(details, secondary, 9);
            details.Margin = new Padding(1, 10, 0, 0);
            details.MaximumSize = new Size(780, 0);
            body.Controls.Add(details, 0, 3);
            ResumeLayout();
        }

        private Control BuildSidebar()
        {
            var rail = Stack(SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize);
            rail.BackColor = DashboardTheme.Sidebar;
            rail.Padding = new Padding(14, 20, 14, 16);

            var top = Stack(SizeType.Absolute, SizeType.Absolute, SizeType.Absolute, SizeType.Absolute);
            top.RowStyles[0].Height = 58;
            for (int i = 1; i <= nav.Length; i++) top.RowStyles[i].Height = 49;
            top.Height = 205;
            top.Dock = DockStyle.Top;
            var logo = new BrandMark { Size = new Size(32, 32), Margin = new Padding(1, 0, 8, 0) };
            StyleLabel(brand, ink, 12, true);
            brand.Margin = new Padding(0, 5, 0, 0);
            var brandRow = Row(logo, brand);
            brandRow.Margin = Padding.Empty;
            top.Controls.Add(brandRow, 0, 0);
            NavigationIcon[] icons = { NavigationIcon.Overview, NavigationIcon.Log, NavigationIcon.Settings };
            for (int i = 0; i < nav.Length; i++)
            {
                var button = nav[i];
                button.Quiet = button.LeftAligned = true;
                button.Icon = icons[i];
                button.Font = new Font(Font, FontStyle.Bold);
                button.BackColor = rail.BackColor;
                button.Dock = DockStyle.Fill;
                button.Height = 44;
                button.Margin = new Padding(0, 0, 0, 5);
                top.Controls.Add(button, 0, i + 1);
            }
            rail.Controls.Add(top, 0, 0);
            StyleLabel(sampleTime, secondary, 9);
            sampleTime.Margin = new Padding(2, 0, 0, 0);
            int slot = 2;
            foreach (var button in new[] { release, hide })
            {
                StyleButton(button);
                button.AutoSize = false;
                button.Dock = DockStyle.Top;
                button.Height = 39;
                button.Margin = new Padding(0, 0, 0, 10);
                rail.Controls.Add(button, 0, slot++);
            }
            rail.Controls.Add(sampleTime, 0, 4);
            return rail;
        }

        private Control BuildHeader()
        {
            var head = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2,
                RowCount = 1, Padding = new Padding(0, 0, 0, 12), Margin = Padding.Empty };
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            heading = Stack(SizeType.AutoSize, SizeType.AutoSize);
            heading.AutoSize = true;
            head.Controls.Add(heading, 0, 0);
            StyleLabel(title, ink, 24, true);
            title.Margin = new Padding(0, 0, 0, 4);
            StyleLabel(status, DashboardTheme.Mint, 10);
            status.Margin = Padding.Empty;
            status.AutoEllipsis = true;
            status.Dock = DockStyle.Top;
            heading.Controls.Add(title, 0, 0);
            heading.Controls.Add(status, 0, 1);

            var actions = Row(start, stop, compact, mark);
            actions.WrapContents = false;
            actions.Margin = new Padding(8, 9, 0, 0);
            head.Controls.Add(actions, 1, 0);
            foreach (Button button in new[] { start, stop, compact, mark }) StyleButton(button);
            ((DashboardButton)start).Primary = true;
            mark.Primary = true;
            return head;
        }

        private Control BuildMetrics()
        {
            cards = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1,
                Margin = new Padding(0, 0, 0, 13) };
            Color[] colors = { ink, red, amber, DashboardTheme.Mint };
            for (int i = 0; i < metricLabels.Length; i++)
            {
                cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, cardWidths[i]));
                var card = Surface(i == 3 ? new Padding(15, 11, 13, 10) : new Padding(13, 20, 5, 8));
                card.Margin = new Padding(0, 0, i == 3 ? 0 : 9, 0);
                StyleLabel(metricLabels[i], secondary, 9);
                StyleLabel(metricValues[i], colors[i], i == 3 ? 18 : 21, true);
                metricLabels[i].Margin = new Padding(0, 0, 0, 7);
                metricValues[i].Margin = Padding.Empty;
                var lines = Stack(SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent);
                lines.Controls.Add(metricLabels[i], 0, 0);
                lines.Controls.Add(metricValues[i], 0, 1);
                if (i == 3)
                {
                    StyleLabel(graphWindow, secondary, 9);
                    graphWindow.Margin = new Padding(0, 6, 0, 0);
                    lines.Controls.Add(graphWindow, 0, 2);
                    var graph = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
                    graph.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 174));
                    graph.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                    trend.Dock = DockStyle.Fill;
                    trend.Margin = new Padding(6, 6, 0, 0);
                    graph.Controls.Add(lines, 0, 0);
                    graph.Controls.Add(trend, 1, 0);
                    card.Controls.Add(graph);
                }
                else
                {
                    var hint = metricHints[i];
                    StyleLabel(hint, secondary, 9);
                    hint.Margin = new Padding(0, 6, 0, 0);
                    lines.Controls.Add(hint, 0, 2);
                    card.Controls.Add(lines);
                }
                cards.Controls.Add(card, i, 0);
            }
            return cards;
        }

        private Control BuildPages()
        {
            var container = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            foreach (Panel page in new[] { settingsPage, eventsPage, nodesPage })
            {
                page.Dock = DockStyle.Fill;
                page.BackColor = DashboardTheme.Surface;
                page.Padding = new Padding(1);
                container.Controls.Add(page);
            }
            var nodeLayout = Stack(SizeType.Absolute, SizeType.Percent, SizeType.AutoSize);
            nodeLayout.RowStyles[0].Height = 53;
            var tools = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Top, AutoSize = true,
                Margin = Padding.Empty, Padding = new Padding(10, 3, 9, 2) };
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 232));
            foreach (var filter in filters)
            {
                StyleButton(filter);
                filter.Quiet = true;
                filter.BackColor = DashboardTheme.Surface;
                filter.MinimumSize = new Size(48, 33);
                filter.Padding = new Padding(5, 0, 5, 0);
                filter.Margin = new Padding(0, 0, 3, 0);
            }
            var filterRow = Row(filters);
            filterRow.WrapContents = false;
            tools.Controls.Add(filterRow, 0, 0);

            var searchBox = Surface(new Padding(9, 0, 8, 0), DashboardTheme.Canvas);
            searchBox.Dock = DockStyle.None;
            searchBox.Size = new Size(129, 33);
            searchBox.Margin = Padding.Empty;
            search.BackColor = DashboardTheme.Canvas;
            search.ForeColor = ink;
            search.Dock = DockStyle.Fill;
            var searchLine = Stack(SizeType.Percent, SizeType.AutoSize, SizeType.Percent);
            searchLine.RowStyles[0].Height = searchLine.RowStyles[2].Height = 50;
            searchLine.Controls.Add(search, 0, 1);
            searchBox.Controls.Add(searchLine);
            StyleLabel(searchLabel, secondary, 9);
            StyleLabel(displayed, secondary, 9);
            searchLabel.Margin = new Padding(0, 8, 6, 0);
            displayed.Margin = new Padding(9, 8, 0, 0);
            var searchRow = Row(searchLabel, searchBox, displayed);
            searchRow.WrapContents = false;
            tools.Controls.Add(searchRow, 1, 0);
            nodeLayout.Controls.Add(tools, 0, 0);
            var table = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(0, 0, 0, 5) };
            empty.Dock = DockStyle.Fill;
            empty.TextAlign = ContentAlignment.MiddleCenter;
            empty.ForeColor = secondary;
            empty.BackColor = DashboardTheme.Surface;
            table.Controls.Add(grid);
            table.Controls.Add(empty);
            empty.BringToFront();
            nodeLayout.Controls.Add(table, 0, 1);
            StyleLabel(nodeInfo, ink, 9);
            nodeInfo.BackColor = panelHeader;
            nodeInfo.Dock = DockStyle.Top;
            nodeInfo.Margin = Padding.Empty;
            nodeInfo.Padding = new Padding(12, 10, 12, 10);
            nodeLayout.Controls.Add(nodeInfo, 0, 2);
            nodesPage.Controls.Add(nodeLayout);

            var logLayout = Stack(SizeType.AutoSize, SizeType.Percent);
            logLayout.Padding = new Padding(11, 4, 11, 8);
            StyleButton(copyLog);
            StyleLabel(logHint, secondary, 9);
            logHint.Margin = new Padding(0, 11, 0, 4);
            logLayout.Controls.Add(Row(copyLog, logHint), 0, 0);
            eventList.BorderStyle = BorderStyle.None;
            eventList.BackColor = DashboardTheme.Surface;
            eventList.ForeColor = ink;
            eventList.IntegralHeight = false;
            eventList.DrawMode = DrawMode.OwnerDrawFixed;
            eventList.ItemHeight = 31;
            eventList.DrawItem += DrawLogEntry;
            logLayout.Controls.Add(eventList, 0, 1);
            eventsPage.Controls.Add(logLayout);

            var settingsLayout = Stack(SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize);
            settingsLayout.AutoScroll = true;
            settingsLayout.Padding = new Padding(18, 17, 10, 12);
            StyleLabel(systemHeading, ink, 14, true);
            StyleLabel(learningHeading, ink, 14, true);
            learningHeading.Margin = new Padding(0, 22, 0, 3);
            StyleLabel(pathLabel, secondary, 9);
            pathLabel.MaximumSize = new Size(650, 0);
            foreach (Button button in new[] { browse, clear, defaults, uninstall }) StyleButton(button);
            settingsLayout.Controls.Add(systemHeading, 0, 0);
            settingsLayout.Controls.Add(pathLabel, 0, 1);
            StyleButton(readOnlyAdmin);
            settingsLayout.Controls.Add(Row(browse, readOnlyAdmin), 0, 2);
            settingsLayout.Controls.Add(Row(optimize, startup, cooldownLabel, cooldown, languageLabel, language), 0, 3);
            settingsLayout.Controls.Add(learningHeading, 0, 4);
            settingsLayout.Controls.Add(Row(clear, defaults, uninstall), 0, 5);
            settingsPage.Controls.Add(settingsLayout);
            SelectPage(0);
            return container;
        }

        private static Panel Surface(Padding padding, Color? color = null)
        {
            var panel = new Panel { BackColor = color ?? DashboardTheme.Surface, Dock = DockStyle.Fill, Padding = padding };
            panel.Paint += (sender, args) =>
            {
                var bounds = new Rectangle(0, 0, panel.ClientSize.Width - 1, panel.ClientSize.Height - 1);
                args.Graphics.Clear(panel.Parent == null ? canvas : panel.Parent.BackColor);
                DashboardTheme.Shape(args.Graphics, bounds, 11, panel.BackColor, edge);
            };
            panel.Resize += (sender, args) => panel.Invalidate();
            return panel;
        }

        private static TableLayoutPanel Stack(params SizeType[] rows)
        {
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1,
                RowCount = rows.Length, Margin = Padding.Empty };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (SizeType row in rows)
                panel.RowStyles.Add(new RowStyle(row, row == SizeType.Percent ? 100 : 0));
            return panel;
        }

        private void StyleLabel(Label label, Color color, float size, bool bold = false)
        {
            label.AutoSize = true;
            label.UseMnemonic = false;
            label.ForeColor = color;
            label.Font = new Font(Font.FontFamily, size, bold ? FontStyle.Bold : FontStyle.Regular);
        }

        private static void StyleButton(Button button)
        {
            button.AutoSize = true;
            button.MinimumSize = new Size(72, 37);
            button.Margin = new Padding(0, 0, 7, 0);
            button.Padding = new Padding(10, 0, 10, 0);
            button.BackColor = DashboardTheme.Surface;
            button.ForeColor = ink;
        }

        private void BindDashboard()
        {
            for (int i = 0; i < nav.Length; i++)
            {
                int page = i;
                nav[i].Click += (sender, args) => SelectPage(page);
            }
            for (int i = 0; i < filters.Length; i++)
            {
                int filter = i;
                filters[i].Click += (sender, args) => SelectFilter(filter);
            }
            search.TextChanged += (sender, args) => FilterChanged();
            grid.SelectionChanged += (sender, args) => { if (!fillingRows) ShowNodeInfo(); };
            compact.Click += (sender, args) => SetMiniMode(!miniMode);
            mark.Click += (sender, args) => MarkStutter();
            readOnlyAdmin.Click += (sender, args) => RequestElevation(false);
            copyLog.Click += (sender, args) => Perform(() =>
            {
                if (eventList.Items.Count == 0) return;
                Clipboard.SetText(String.Join(Environment.NewLine, eventList.Items.Cast<string>().Reverse().ToArray()));
                logHint.Text = T("已複製紀錄", "已复制记录", "Log copied.");
            });
        }

        private void SelectPage(int page)
        {
            activePage = page;
            Panel[] pages = { nodesPage, eventsPage, settingsPage };
            for (int i = 0; i < pages.Length; i++)
            {
                pages[i].Visible = i == activePage;
                nav[i].Active = i == activePage;
            }
            if (words != null)
            {
                UpdatePageTitle();
                if (last != null) RenderActivePage();
            }
        }

        private void UpdatePageTitle()
        {
            title.Text = activePage == 0 ? T("連線總覽", "连接概览", "Connection overview") :
                activePage == 1 ? T("即時紀錄", "实时记录", "Activity log") : T("設定", "设置", "Settings");
        }

        private void SelectFilter(int filter)
        {
            activeFilter = filter;
            for (int i = 0; i < filters.Length; i++) filters[i].Active = i == filter;
            FilterChanged();
        }

        private void FilterChanged()
        {
            grid.CurrentCell = null;
            RenderNodes();
            if (grid.Visible && grid.Rows.Count > 0) grid.FirstDisplayedScrollingRowIndex = 0;
        }

        private void DrawLogEntry(object sender, DrawItemEventArgs args)
        {
            if (args.Index < 0 || args.Index >= eventList.Items.Count) return;
            bool selected = (args.State & DrawItemState.Selected) != 0;
            Color color = ink;
            if (args.Index < last.Events.Length)
            {
                MonitorEvent item = last.Events[args.Index];
                if (item.Kind == MonitorEventKind.WfpError || item.Kind == MonitorEventKind.Avoided) color = red;
                else if (item.Kind == MonitorEventKind.Stutter) color = accent;
                else if (item.Quality == Quality.Poor) color = amber;
            }
            using (var fill = new SolidBrush(selected ? selection : args.Index % 2 == 0 ? DashboardTheme.Raised : DashboardTheme.Surface))
                args.Graphics.FillRectangle(fill, args.Bounds);
            var bounds = new Rectangle(args.Bounds.X + 10, args.Bounds.Y, args.Bounds.Width - 10, args.Bounds.Height);
            TextRenderer.DrawText(args.Graphics, eventList.Items[args.Index].ToString(), Font, bounds, color,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                TextFormatFlags.PreserveGraphicsClipping);
            args.DrawFocusRectangle();
        }

        private void TranslateDashboard()
        {
            brand.Text = T("抖音連線", "抖音连接", "Douyin");
            nav[0].Text = T("連線總覽", "连接概览", "Overview");
            nav[2].Text = T("設定", "设置", "Settings");
            UpdatePageTitle();
            systemHeading.Text = T("監看設定", "监测设置", "Monitoring preferences");
            learningHeading.Text = T("本機紀錄與維護", "本机记录与维护", "Local history and maintenance");
            searchLabel.Text = T("找 IP", "找 IP", "Find IP");
            search.AccessibleName = searchLabel.Text;
            copyLog.Text = T("複製全部紀錄", "复制全部记录", "Copy full log");
            logHint.Text = T("最新事件在最上方", "最新事件在最上方", "Newest events first");
            metricLabels[0].Text = T("活躍節點", "活跃节点", "Active nodes");
            metricLabels[1].Text = T("暫時封鎖", "临时阻止", "Blocked");
            metricLabels[2].Text = T("等待處理", "等待处理", "Waiting");
            metricLabels[3].Text = T("TCP 接收速率", "TCP 接收速率", "TCP receive rate");
            trend.AccessibleName = metricLabels[3].Text + T("最近 60 秒", "最近 60 秒", " over 60 seconds");
            readOnlyAdmin.Text = T("管理員監看（不封鎖）", "管理员监测（不阻止）", "Monitor only as admin");
            readOnlyAdmin.Visible = !elevated;
            UpdateActionText();
            string[] labels = { T("全部", "全部", "All"), T("連線中", "连接中", "Active"), T("不良", "不良", "Poor"),
                T("封鎖", "阻止", "Blocked"), T("未連線", "未连接", "Idle") };
            for (int i = 0; i < filters.Length; i++) filters[i].Text = labels[i];
            SelectFilter(activeFilter);
        }

        private void RenderDashboard()
        {
            Node[] nodes = last.Nodes;
            UpdateSummary(nodes);
            sampleTime.Text = last.SampledAt == DateTime.MinValue ?
                T("等待取樣", "等待采样", "Awaiting sample") :
                T("更新於 ", "更新于 ", "Updated ") + last.SampledAt.ToLocalTime().ToString("HH:mm:ss");
            status.ForeColor = last.Error != null || last.WfpError != null ? red :
                last.HasProcess ? DashboardTheme.Mint : secondary;
        }

        private IEnumerable<Node> FilterNodes(IEnumerable<Node> nodes)
        {
            string query = search.Text.Trim();
            return nodes.Where(node => MatchesFilter(node) &&
                (query.Length == 0 || node.Endpoint.ToString().IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        private bool MatchesFilter(Node node)
        {
            bool blocked = node.AvoidUntil != DateTime.MinValue;
            switch (activeFilter)
            {
                case 1: return node.IsObserved && !blocked;
                case 2: return node.IsObserved && !blocked && node.Quality == Quality.Poor;
                case 3: return blocked;
                case 4: return !node.IsObserved && !blocked;
                default: return true;
            }
        }

        private void RenderNodeEmptyState(int count)
        {
            displayed.Text = count + " / " + last.Nodes.Length;
            empty.Visible = count == 0;
            if (count != 0) return;
            if (last.Nodes.Length > 0)
                empty.Text = T("沒有符合篩選條件的節點", "没有符合筛选条件的节点", "No nodes match these filters");
            else if (!WindowsTcp.ValidPath(settings.Path))
                empty.Text = T("請到「設定」選擇抖音程式路徑", "请到「设置」选择抖音程序路径", "Choose the Douyin executable in Settings.");
            else if (!monitoring)
                empty.Text = T("開始監看後，播放抖音影片即可看到節點", "开始监测后，播放抖音视频即可看到节点",
                    "Start monitoring and play a video in Douyin to see nodes");
            else if (!last.HasProcess)
                empty.Text = T("請開啟抖音電腦版並播放影片", "请打开抖音电脑版并播放视频", "Open Douyin and play a video.");
            else
                empty.Text = T("尚未觀察到抖音直連的 TCP 443 節點。代理通道或 QUIC 流量可能無法顯示。",
                    "尚未观察到抖音直连的 TCP 443 节点。代理通道或 QUIC 流量可能无法显示。",
                    "No direct TCP 443 endpoints yet. Proxied or QUIC traffic may not appear.");
        }

        private void PaintNodeStatus(object sender, DataGridViewCellPaintingEventArgs args)
        {
            if (args.RowIndex < 0 || args.ColumnIndex != 1) return;
            var node = grid.Rows[args.RowIndex].Tag as Node;
            if (node == null || args.FormattedValue == null) return;
            string caption = args.FormattedValue.ToString();
            Color color = node.AvoidUntil != DateTime.MinValue ? red : !node.IsObserved ? secondary :
                node.Quality == Quality.Poor ? amber : node.Quality == Quality.Good ? DashboardTheme.Mint : accent;
            bool selected = (args.State & DataGridViewElementStates.Selected) != 0;
            args.PaintBackground(args.ClipBounds, selected);
            Size size = TextRenderer.MeasureText(caption, args.CellStyle.Font, Size.Empty, TextFormatFlags.NoPadding);
            int width = Math.Max(0, Math.Min(size.Width + 16, args.CellBounds.Width - 16));
            var pill = new Rectangle(args.CellBounds.X + 8, args.CellBounds.Y + (args.CellBounds.Height - 23) / 2, width, 23);
            var fill = Color.FromArgb(255, (4 * DashboardTheme.Surface.R + color.R) / 5,
                (4 * DashboardTheme.Surface.G + color.G) / 5, (4 * DashboardTheme.Surface.B + color.B) / 5);
            DashboardTheme.Shape(args.Graphics, pill, 7, fill, Color.Transparent);
            TextRenderer.DrawText(args.Graphics, caption, args.CellStyle.Font, Rectangle.Inflate(pill, -7, 0), color,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            args.Paint(args.ClipBounds, DataGridViewPaintParts.Border | DataGridViewPaintParts.Focus);
            args.Handled = true;
        }
    }
}
