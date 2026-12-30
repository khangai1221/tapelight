using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;

namespace Tapelight
{
    static class Ink
    {
        public static readonly Color GroundC = C("#161B2E"), RaisedC = C("#212841"), LineC = C("#2E3654"), TextC = C("#EEF1FA"), MutedC = C("#98A3C3"),
            UpC = C("#52E0B4"), DownC = C("#FF7D6E"), FlatC = C("#46517A"), SignalC = C("#FFC95C");
        public static readonly Brush Ground = B(GroundC), Raised = B(RaisedC), Line = B(LineC), Text = B(TextC), Muted = B(MutedC), Up = B(UpC), Down = B(DownC), Signal = B(SignalC);
        public static readonly FontFamily Words = new FontFamily("Segoe UI Variable Text, Segoe UI"), Figures = new FontFamily("Bahnschrift, Segoe UI");
        static readonly Typeface WordFace = new Typeface(Words, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        public static Color C(string h) { return (Color)ColorConverter.ConvertFromString(h); }
        public static Brush B(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        public static Color Alpha(Color c, double a) { return Color.FromArgb((byte)(Math.Max(0, Math.Min(1, a)) * 255), c.R, c.G, c.B); }
        public static Color Mix(Color a, Color b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }
        /// Flat markets stay slate; a 2% move is fully lit.
        public static Color Move(Market m)
        {
            if (!m.HasPrice) return LineC;
            double p = Math.Abs(m.ChangePct);
            return p < 0.005 ? FlatC : Mix(FlatC, m.ChangePct > 0 ? UpC : DownC, 0.45 + 0.55 * Math.Sqrt(Math.Min(1, p / 2)));
        }
        public static Brush Side(double pct) { return pct > 0.004 ? Up : pct < -0.004 ? Down : Muted; }
        public static string Pct(double p) { return (p > 0 ? "+" : p < 0 ? "\u2212" : "") + Math.Abs(p).ToString("0.00", CultureInfo.InvariantCulture) + "%"; }
        public static FormattedText Label(Visual v, string s, double size, Brush b)
        {
            return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, WordFace, size, b, VisualTreeHelper.GetDpi(v).PixelsPerDip);
        }
    }

    /// A drawing with a name, so screen readers can describe it.
    class Drawn : FrameworkElement
    {
        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this); }
        class Peer : FrameworkElementAutomationPeer { public Peer(FrameworkElement e) : base(e) { } protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.Image; } }
    }

    /// The signature: one light per market, coloured by its 24-hour move. It brightens on each trade.
    class LightStrip : Drawn
    {
        public List<Market> Markets = new List<Market>();
        public double Signal;   // 1 while an alert is firing, then fades

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight; int n = Markets.Count;
            if (n == 0 || w < 10) return;
            double gap = 3, seg = (w - gap * (n - 1)) / n;
            for (int i = 0; i < n; i++)
            {
                Market m = Markets[i]; double x = i * (seg + gap);
                Color c = Ink.Move(m); if (Signal > 0) c = Ink.Mix(c, Ink.SignalC, Signal);
                double lit = m.HasPrice ? 0.26 + 0.05 * Math.Min(3, Math.Abs(m.ChangePct)) + 0.3 * m.Pulse + 0.35 * Signal : 0.05;
                var g = new RadialGradientBrush { Center = new Point(0.5, 0), GradientOrigin = new Point(0.5, 0), RadiusX = 0.5, RadiusY = 1 };
                for (int k = 0; k <= 6; k++) { double t = k / 6.0; g.GradientStops.Add(new GradientStop(Ink.Alpha(c, lit * Math.Pow(1 - t, 2.1)), t)); }
                g.Freeze();
                dc.DrawRectangle(g, null, new Rect(x - seg * 0.55, 0, seg * 2.1, h));
                dc.DrawRectangle(Ink.B(Ink.Mix(c, Colors.White, 0.12 + 0.5 * m.Pulse)), null, new Rect(x, 0, seg, 4));
            }
        }
    }

    class Spark : FrameworkElement
    {
        public Market M;
        protected override void OnRender(DrawingContext dc)
        {
            List<double> c = M.Closes; if (c.Count < 2 || ActualWidth < 4) return;
            var v = new List<double>(c); if (M.HasPrice) v[v.Count - 1] = M.Last;
            double lo = v.Min(), hi = v.Max(), r = hi - lo; if (r <= 0) r = 1;
            var g = new StreamGeometry();
            using (StreamGeometryContext s = g.Open())
                for (int i = 0; i < v.Count; i++)
                {
                    var p = new Point(1 + (ActualWidth - 4) * i / (v.Count - 1), 2 + (ActualHeight - 4) * (1 - (v[i] - lo) / r));
                    if (i == 0) s.BeginFigure(p, false, false); else s.LineTo(p, true, true);
                }
            g.Freeze();
            dc.DrawGeometry(null, new Pen(Ink.Side(M.ChangePct), 1.5) { LineJoin = PenLineJoin.Round }, g);
        }
    }

    /// 24-hour chart. Clicking it picks an alert price.
    class Chart : Drawn
    {
        public Market M; public event Action<double> Picked;
        double lo, hi; Point? hover; const double Right = 66, Pad = 12;

        public Chart()
        {
            Cursor = System.Windows.Input.Cursors.Cross;
            MouseMove += (s, e) => { hover = e.GetPosition(this); InvalidateVisual(); };
            MouseLeave += (s, e) => { hover = null; InvalidateVisual(); };
            MouseLeftButtonUp += (s, e) => { if (hi > lo && Picked != null) Picked(Math.Round(At(e.GetPosition(this).Y), Math.Min(15, M.Decimals))); };
        }
        double At(double y) { return lo + (hi - lo) * (1 - (y - Pad) / (ActualHeight - 2 * Pad)); }
        double Y(double p) { return Pad + (ActualHeight - 2 * Pad) * (1 - (p - lo) / (hi - lo)); }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            var v = new List<double>(M.Closes);
            if (v.Count < 2) { dc.DrawText(Ink.Label(this, "Loading the last 24 hours", 12, Ink.Muted), new Point(0, ActualHeight / 2 - 8)); return; }
            if (M.HasPrice) v[v.Count - 1] = M.Last;
            lo = v.Min(); hi = v.Max(); double span = hi - lo; if (span <= 0) span = Math.Max(1e-9, hi * 0.001);
            foreach (double a in M.Alerts) if (a > lo - span * 0.6 && a < hi + span * 0.6) { lo = Math.Min(lo, a); hi = Math.Max(hi, a); }
            span = (hi - lo) * 0.06; lo -= span; hi += span; if (hi <= lo) hi = lo + 1e-9;
            double w = ActualWidth - Right, h = ActualHeight;
            Color col = M.ChangePct >= 0 ? Ink.UpC : Ink.DownC;
            StreamGeometry line = new StreamGeometry(), area = new StreamGeometry();
            using (StreamGeometryContext s = line.Open()) using (StreamGeometryContext f = area.Open())
            {
                f.BeginFigure(new Point(0, h), true, true);
                for (int i = 0; i < v.Count; i++)
                {
                    var p = new Point(w * i / (v.Count - 1), Y(v[i]));
                    if (i == 0) s.BeginFigure(p, false, false); else s.LineTo(p, true, true);
                    f.LineTo(p, false, false);
                }
                f.LineTo(new Point(w, h), false, false);
            }
            var fill = new LinearGradientBrush(Ink.Alpha(col, 0.22), Ink.Alpha(col, 0), 90); fill.Freeze();
            dc.DrawGeometry(fill, null, area);
            dc.DrawGeometry(null, new Pen(Ink.B(col), 1.75) { LineJoin = PenLineJoin.Round }, line);
            double yNow = Y(v[v.Count - 1]);
            dc.DrawEllipse(Ink.B(Ink.Alpha(col, 0.25)), null, new Point(w, yNow), 7, 7); dc.DrawEllipse(Ink.B(col), null, new Point(w, yNow), 3, 3);
            foreach (double a in M.Alerts)
            {
                double y = Y(a); if (y < 0 || y > h) continue;
                dc.DrawLine(new Pen(Ink.Signal, 1) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) }, new Point(0, y), new Point(w, y));
                Price(dc, a, y, Ink.Signal, Ink.Ground);
            }
            if (hover != null && hover.Value.Y > 2 && hover.Value.Y < h - 2)
            {
                double y = hover.Value.Y; dc.DrawLine(new Pen(Ink.Muted, 1), new Point(0, y), new Point(w, y)); Price(dc, At(y), y, Ink.Text, Ink.Ground);
            }
        }
        void Price(DrawingContext dc, double p, double y, Brush back, Brush fore)
        {
            FormattedText t = Ink.Label(this, M.Fmt(p), 11, fore); t.SetFontFamily(Ink.Figures);
            y = Math.Max(9, Math.Min(ActualHeight - 9, y));
            dc.DrawRoundedRectangle(back, null, new Rect(ActualWidth - Right + 4, y - 9, Right - 4, 18), 3, 3);
            dc.DrawText(t, new Point(ActualWidth - Right + 4 + (Right - 4 - t.Width) / 2, y - t.Height / 2));
        }
    }

    /// The next 20 hours: which trading cities are open, and when news lands.
    class DayRail : Drawn
    {
        class City { public string Name, Zone; public int Open, Close; public Color Tint; }
        static readonly City[] Cities = {
            new City { Name = "Tokyo", Zone = "Tokyo Standard Time", Open = 9, Close = 18, Tint = Ink.C("#4A5C9E") },
            new City { Name = "London", Zone = "GMT Standard Time", Open = 8, Close = 17, Tint = Ink.C("#3A6B88") },
            new City { Name = "New York", Zone = "Eastern Standard Time", Open = 8, Close = 17, Tint = Ink.C("#6A559B") } };
        public List<NewsEvent> Events = new List<NewsEvent>();
        public DateTime Now = DateTime.Now;

        public static List<string> OpenCities(DateTime utc)
        {
            var l = new List<string>();
            foreach (City c in Cities)
            {
                DateTime t = TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.FindSystemTimeZoneById(c.Zone));
                if (t.DayOfWeek != DayOfWeek.Saturday && t.DayOfWeek != DayOfWeek.Sunday && t.Hour >= c.Open && t.Hour < c.Close) l.Add(c.Name);
            }
            return l;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth; if (w < 20) return;
            DateTime now = Now, from = now.AddHours(-3); const double hours = 24;
            Func<DateTime, double> X = t => (t - from).TotalHours / hours * w;
            const double lane = 15; double railY = 3 * lane + 9;
            for (int i = 0; i < Cities.Length; i++)
            {
                City c = Cities[i]; TimeZoneInfo z = TimeZoneInfo.FindSystemTimeZoneById(c.Zone);
                DateTime there = TimeZoneInfo.ConvertTimeFromUtc(now.ToUniversalTime(), z).Date;
                for (int d = -1; d <= 1; d++)
                {
                    DateTime day = there.AddDays(d); if (day.DayOfWeek == DayOfWeek.Saturday || day.DayOfWeek == DayOfWeek.Sunday) continue;
                    DateTime a = TimeZoneInfo.ConvertTimeToUtc(day.AddHours(c.Open), z).ToLocalTime(), b = TimeZoneInfo.ConvertTimeToUtc(day.AddHours(c.Close), z).ToLocalTime();
                    double x1 = Math.Max(0, X(a)), x2 = Math.Min(w, X(b)); if (x2 - x1 < 2) continue;
                    bool open = a <= now && now < b;
                    dc.DrawRoundedRectangle(Ink.B(Ink.Alpha(c.Tint, open ? 0.95 : 0.42)), null, new Rect(x1, i * lane, x2 - x1, lane - 3), 3, 3);
                    FormattedText t = Ink.Label(this, c.Name, 9.5, open ? Ink.Text : Ink.Muted);
                    if (t.Width + 10 < x2 - x1) {
                        // Keep the name clear of the "now" line.
                        double tx = x1 + 6, line = X(now);
                        if (tx < line + 4 && tx + t.Width > line - 4) { if (line + 6 + t.Width < x2 - 4) tx = line + 6; else if (line - 6 - t.Width > x1) tx = line - 6 - t.Width; }
                        dc.DrawText(t, new Point(tx, i * lane + (lane - 3 - t.Height) / 2));
                    }
                }
            }
            dc.DrawRectangle(Ink.Line, null, new Rect(0, railY, w, 1));
            DateTime tick = from.Date.AddHours(Math.Ceiling(from.TimeOfDay.TotalHours / 4) * 4);
            for (; tick < from.AddHours(hours); tick = tick.AddHours(4))
            {
                FormattedText t = Ink.Label(this, tick.ToString("HH:mm"), 9.5, Ink.Muted); t.SetFontFamily(Ink.Figures); double x = X(tick);
                if (x - t.Width / 2 >= 0 && x + t.Width / 2 <= w) dc.DrawText(t, new Point(x - t.Width / 2, railY + 8));
            }
            foreach (NewsEvent e in Events.OrderBy(q => q.Impact == "High" ? 1 : 0))
            {
                double x = X(e.Local); if (x < 3 || x > w - 3) continue;
                bool high = e.Impact == "High"; if (!high && e.Impact != "Medium") continue;
                double r = high ? 4 : 2.75; Color c = high ? Ink.SignalC : Ink.MutedC; if (e.Local < now) c = Ink.Mix(c, Ink.GroundC, 0.6);
                dc.DrawEllipse(Ink.B(c), new Pen(Ink.Ground, 1.5), new Point(x, railY + 0.5), r, r);
            }
            double nx = X(now);
            dc.DrawRectangle(Ink.Text, null, new Rect(nx - 0.75, -2, 1.5, railY + 6));
        }
    }
}
