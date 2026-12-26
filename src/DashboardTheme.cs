using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace DouyinPlayback
{
    internal static class DashboardTheme
    {
        public static readonly Color Canvas = Color.FromArgb(15, 17, 24);
        public static readonly Color Sidebar = Color.FromArgb(20, 22, 31);
        public static readonly Color Surface = Color.FromArgb(24, 27, 38);
        public static readonly Color Raised = Color.FromArgb(34, 37, 51);
        public static readonly Color Stroke = Color.FromArgb(46, 51, 68);
        public static readonly Color Text = Color.FromArgb(238, 240, 250);
        public static readonly Color Muted = Color.FromArgb(164, 173, 196);
        public static readonly Color Accent = Color.FromArgb(184, 168, 255);
        public static readonly Color Mint = Color.FromArgb(112, 232, 191);
        public static readonly Color Rose = Color.FromArgb(255, 156, 171);
        public static readonly Color Amber = Color.FromArgb(244, 193, 122);

        public static GraphicsPath Rounded(Rectangle bounds, int radius)
        {
            int diameter = Math.Max(1, Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height)));
            var path = new GraphicsPath();
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void Shape(Graphics graphics, Rectangle bounds, int radius, Color color, Color border)
        {
            if (bounds.Width < 2 || bounds.Height < 2) return;
            SmoothingMode previous = graphics.SmoothingMode;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Rounded(bounds, radius))
            using (var brush = new SolidBrush(color))
            {
                graphics.FillPath(brush, path);
                if (border != Color.Transparent)
                    using (var pen = new Pen(border)) graphics.DrawPath(pen, path);
            }
            graphics.SmoothingMode = previous;
        }
    }

    internal enum NavigationIcon { None, Overview, Log, Settings }

    internal sealed class DashboardButton : Button
    {
        private bool hover, down, active;
        public bool Primary { get; set; }
        public bool Quiet { get; set; }
        public bool LeftAligned { get; set; }
        public NavigationIcon Icon { get; set; }
        public bool Active
        {
            get { return active; }
            set { if (active != value) { active = value; Invalidate(); } }
        }

        public DashboardButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = e.Button == MouseButtons.Left; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            Color fill = !Enabled || down || hover || active ? DashboardTheme.Raised :
                Primary ? DashboardTheme.Accent : Quiet ? BackColor : DashboardTheme.Surface;
            Color stroke = Focused && ShowFocusCues ? DashboardTheme.Accent :
                Quiet && !active && !hover ? Color.Transparent : DashboardTheme.Stroke;
            Color text = !Enabled ? DashboardTheme.Muted :
                Primary && !hover && !down ? DashboardTheme.Canvas : active || Primary ? DashboardTheme.Accent : DashboardTheme.Text;
            DashboardTheme.Shape(e.Graphics, bounds, 8, fill, stroke);
            var inset = Rectangle.Inflate(bounds, LeftAligned ? -13 : -7, 0);
            if (Icon != NavigationIcon.None)
            {
                PaintIcon(e.Graphics, inset.X + 9, Height / 2, text);
                inset.X += 28;
                inset.Width -= 28;
            }
            TextRenderer.DrawText(e.Graphics, Text, Font, inset, text, TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                (LeftAligned ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter));
        }

        private void PaintIcon(Graphics graphics, int x, int y, Color text)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(text, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                switch (Icon)
                {
                    case NavigationIcon.Overview:
                        graphics.DrawRectangle(pen, x - 7, y - 6, 14, 12);
                        graphics.DrawLine(pen, x - 3, y + 2, x - 3, y - 1);
                        graphics.DrawLine(pen, x, y + 2, x, y - 3);
                        graphics.DrawLine(pen, x + 3, y + 2, x + 3, y);
                        break;
                    case NavigationIcon.Log:
                        for (int row = -5; row <= 5; row += 5)
                        {
                            graphics.DrawLine(pen, x - 7, y + row, x - 6, y + row);
                            graphics.DrawLine(pen, x - 2, y + row, x + 7, y + row);
                        }
                        break;
                    case NavigationIcon.Settings:
                        for (int row = -5; row <= 5; row += 5)
                        {
                            int handle = x + (row == 0 ? 2 : -2);
                            graphics.DrawLine(pen, x - 7, y + row, handle - 2, y + row);
                            graphics.DrawLine(pen, handle + 2, y + row, x + 7, y + row);
                            graphics.DrawEllipse(pen, handle - 2, y + row - 2, 4, 4);
                        }
                        break;
                }
            }
        }
    }

    internal sealed class BrandMark : Control
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            DashboardTheme.Shape(e.Graphics, new Rectangle(0, 0, Width - 1, Height - 1), 10,
                DashboardTheme.Accent, Color.Transparent);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(DashboardTheme.Canvas, Math.Max(1.5f, Width / 17f)))
            {
                pen.LineJoin = LineJoin.Round;
                e.Graphics.DrawLines(pen, new[] { new PointF(Width * .2f, Height * .54f),
                    new PointF(Width * .37f, Height * .54f), new PointF(Width * .47f, Height * .31f),
                    new PointF(Width * .6f, Height * .7f), new PointF(Width * .71f, Height * .48f),
                    new PointF(Width * .8f, Height * .48f) });
            }
        }
    }

    internal sealed class ReceiveTrend : Control
    {
        private const int Seconds = 60;
        private const TextFormatFlags CaptionFlags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;

        private sealed class Marker
        {
            public DateTime Time;
            public string Text;
            public Color Color;
        }

        private readonly SortedDictionary<DateTime, double?> samples = new SortedDictionary<DateTime, double?>();
        private readonly List<Marker> markers = new List<Marker>();
        private DateTime latest;
        private string emptyText = "";
        private int hoverX = -1;

        public string EmptyText
        {
            get { return emptyText; }
            set
            {
                if (emptyText == value) return;
                emptyText = value ?? "";
                Invalidate();
            }
        }

        public ReceiveTrend()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            Font = new Font("Segoe UI", 8.5f);
        }

        public void Add(DateTime time, double? rate)
        {
            double? current;
            if (time == latest && samples.TryGetValue(time, out current) && current == rate) return;
            if (time == DateTime.MinValue || time < latest)
            {
                samples.Clear();
                markers.Clear();
            }
            latest = time;
            if (time != DateTime.MinValue)
            {
                samples[time] = rate;
                foreach (DateTime expired in samples.Keys.TakeWhile(key => (time - key).TotalSeconds > Seconds).ToArray())
                    samples.Remove(expired);
                markers.RemoveAll(item => (time - item.Time).TotalSeconds > Seconds);
            }
            Invalidate();
        }

        public void AddMarker(DateTime time, string text, Color color)
        {
            if (time == DateTime.MinValue || String.IsNullOrWhiteSpace(text) || (latest - time).TotalSeconds > Seconds)
                return;
            if (markers.Any(item => item.Time == time && item.Text == text)) return;
            markers.Add(new Marker { Time = time, Text = text, Color = color });
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (hoverX == e.X) return;
            hoverX = e.X;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoverX = -1;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int width = ClientSize.Width, height = ClientSize.Height;
            if (width < 12 || height < 12) return;
            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int caption = height >= Font.Height * 3 + 10 ? Font.Height : 0;
            var plot = new Rectangle(5, caption + 5, width - 10, height - 2 * caption - 10);
            double? peak = samples.Values.Max();
            double scale = Math.Max(1, peak.GetValueOrDefault());
            using (var grid = new Pen(DashboardTheme.Stroke) { DashStyle = DashStyle.Dot })
                for (int i = 0; i <= 2; i++)
                {
                    int y = plot.Top + plot.Height * i / 2;
                    graphics.DrawLine(grid, plot.Left, y, plot.Right, y);
                }
            if (peak.HasValue) DrawSamples(graphics, plot, scale);
            DrawMarkers(graphics, plot);
            if (caption > 0) DrawCaptions(graphics, plot, peak, scale);
            if (!peak.HasValue && emptyText.Length > 0)
            {
                // 保留事件，不將「無權限」或等待第二筆取樣誤畫成零速率。
                var bounds = new Rectangle(0, plot.Top + (plot.Height - Font.Height) / 2, width, Font.Height);
                TextRenderer.DrawText(graphics, emptyText, Font, bounds, DashboardTheme.Muted, BackColor,
                    CaptionFlags | TextFormatFlags.HorizontalCenter);
            }
        }

        private float TimeX(DateTime time, Rectangle plot)
        {
            // 手動標記可能比最後一筆取樣稍晚，下一輪取樣前先貼齊右緣。
            return plot.Right - (float)(Math.Max(0, (latest - time).TotalSeconds) / Seconds * plot.Width);
        }

        private void DrawSamples(Graphics graphics, Rectangle plot, double scale)
        {
            var points = new List<PointF>();
            DateTime previous = DateTime.MinValue;
            foreach (var entry in samples)
            {
                // 缺少 TCP 統計時保留斷點，避免把無資料畫成零流量。
                if (!entry.Value.HasValue || entry.Key - previous > TimeSpan.FromSeconds(3))
                {
                    DrawRun(graphics, points, plot);
                    points.Clear();
                }
                if (entry.Value.HasValue)
                    points.Add(new PointF(TimeX(entry.Key, plot), plot.Bottom - (float)(entry.Value.Value / scale * plot.Height)));
                previous = entry.Key;
            }
            DrawRun(graphics, points, plot);
            if (points.Count > 0) DrawDot(graphics, points[points.Count - 1], DashboardTheme.Mint);
        }

        private static void DrawRun(Graphics graphics, List<PointF> points, Rectangle plot)
        {
            if (points.Count == 0) return;
            if (points.Count == 1)
            {
                using (var dot = new SolidBrush(DashboardTheme.Mint))
                    graphics.FillEllipse(dot, points[0].X - 2, points[0].Y - 2, 4, 4);
                return;
            }
            PointF[] line = points.ToArray();
            var area = new List<PointF>(line) { new PointF(line[line.Length - 1].X, plot.Bottom), new PointF(line[0].X, plot.Bottom) };
            using (var fill = new LinearGradientBrush(Rectangle.Inflate(plot, 1, 1), Color.FromArgb(72, DashboardTheme.Mint),
                Color.FromArgb(5, DashboardTheme.Mint), LinearGradientMode.Vertical)) graphics.FillPolygon(fill, area.ToArray());
            using (var pen = new Pen(DashboardTheme.Mint, 2) { LineJoin = LineJoin.Round }) graphics.DrawLines(pen, line);
        }

        private static void DrawDot(Graphics graphics, PointF point, Color color)
        {
            using (var halo = new SolidBrush(Color.FromArgb(55, color)))
            using (var dot = new SolidBrush(color))
            {
                graphics.FillEllipse(halo, point.X - 5, point.Y - 5, 10, 10);
                graphics.FillEllipse(dot, point.X - 2.8f, point.Y - 2.8f, 5.6f, 5.6f);
            }
        }

        private void DrawMarkers(Graphics graphics, Rectangle plot)
        {
            foreach (Marker marker in markers)
            {
                float x = TimeX(marker.Time, plot);
                using (var line = new Pen(Color.FromArgb(190, marker.Color)) { DashStyle = DashStyle.Dash })
                    graphics.DrawLine(line, x, plot.Top, x, plot.Bottom);
                using (var brush = new SolidBrush(marker.Color))
                    graphics.FillPolygon(brush, new[] { new PointF(x - 4, plot.Top - 2),
                        new PointF(x + 4, plot.Top - 2), new PointF(x, plot.Top + 4) });
            }
        }

        public void ClearMarkers() { markers.Clear(); Invalidate(); }

        public double[] RecentRates(DateTime time)
        {
            return samples.Where(pair => pair.Value.HasValue && pair.Key <= time &&
                time - pair.Key <= TimeSpan.FromSeconds(Seconds)).Select(pair => pair.Value.Value).ToArray();
        }

        public static string RateText(double? rate)
        {
            if (!rate.HasValue) return "—";
            return rate.Value >= 1024 ? (rate.Value / 1024).ToString("0.##") + " MiB/s" : rate.Value.ToString("0.#") + " KiB/s";
        }

        private string DrawCursor(Graphics graphics, Rectangle plot, double scale, Marker marker)
        {
            int x = Math.Max(plot.Left, Math.Min(plot.Right, hoverX));
            DateTime time = marker == null ? latest.AddSeconds((x - plot.Right) * (double)Seconds / plot.Width) : marker.Time;
            // 遠離任何取樣的空白區仍顯示游標時間，不跨越缺口借用別秒的數值。
            double distance = 1;
            DateTime closest = time;
            double? rate = null;
            foreach (var sample in samples)
            {
                double delta = Math.Abs((sample.Key - time).TotalSeconds);
                if (delta > distance) continue;
                distance = delta;
                closest = sample.Key;
                rate = sample.Value;
            }
            if (marker == null) time = closest;
            float cursor = TimeX(time, plot);
            using (var pen = new Pen(DashboardTheme.Muted) { DashStyle = DashStyle.Dot })
                graphics.DrawLine(pen, cursor, plot.Top, cursor, plot.Bottom);
            if (rate.HasValue)
                DrawDot(graphics, new PointF(cursor, plot.Bottom - (float)(rate.Value / scale * plot.Height)), DashboardTheme.Text);
            return time.ToLocalTime().ToString("HH:mm:ss") + "  " + RateText(rate);
        }

        private void DrawCaptions(Graphics graphics, Rectangle plot, double? peak, double scale)
        {
            var axis = new Rectangle(0, Height - Font.Height, Width, Font.Height);
            if (Width >= Font.Height * 6)
            {
                TextRenderer.DrawText(graphics, "−60 s", Font, axis, DashboardTheme.Muted, CaptionFlags);
                if (Width >= Font.Height * 10)
                    TextRenderer.DrawText(graphics, "−30 s", Font, axis, DashboardTheme.Muted, CaptionFlags | TextFormatFlags.HorizontalCenter);
                TextRenderer.DrawText(graphics, "0 s", Font, axis, DashboardTheme.Muted, CaptionFlags | TextFormatFlags.Right);
            }
            bool hover = hoverX >= 0 && latest != DateTime.MinValue;
            Marker marker = hover ? markers.Where(item => Math.Abs(TimeX(item.Time, plot) - hoverX) <= 5)
                .OrderBy(item => Math.Abs(TimeX(item.Time, plot) - hoverX)).FirstOrDefault() :
                markers.OrderByDescending(item => item.Time).FirstOrDefault();
            string heading = hover ? DrawCursor(graphics, plot, scale, marker) : peak.HasValue ? "↑ " + RateText(peak) : "";
            var header = new Rectangle(0, 0, Width, Font.Height);
            TextRenderer.DrawText(graphics, heading, Font, header, DashboardTheme.Muted, CaptionFlags);
            if (marker == null) return;
            int used = TextRenderer.MeasureText(graphics, heading, Font, Size.Empty, CaptionFlags).Width + 7;
            if (Width - used < Font.Height) return;
            var tag = new Rectangle(used, 0, Width - used, Font.Height);
            // 同一輪可能同時解除舊規則並加入新規則，標籤合併以免互相覆蓋。
            string labels = String.Join(" · ", markers.Where(item => item.Time == marker.Time).Select(item => item.Text));
            TextRenderer.DrawText(graphics, labels, Font, tag, marker.Color, CaptionFlags | TextFormatFlags.Right);
        }
    }
}
