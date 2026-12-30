using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Tapelight
{
    /// Darkens the window except for one spot.
    class Dim : FrameworkElement
    {
        public Rect? Hole;
        protected override void OnRender(DrawingContext dc)
        {
            Geometry g = new RectangleGeometry(new Rect(RenderSize));
            if (Hole != null) g = new CombinedGeometry(GeometryCombineMode.Exclude, g, new RectangleGeometry(Hole.Value, 8, 8));
            dc.DrawGeometry(Ink.B(Ink.Alpha(Ink.C("#0A0D18"), Hole == null ? 0.94 : 0.8)), null, g);
            if (Hole != null) dc.DrawRoundedRectangle(null, new Pen(Ink.Signal, 1.5), Hole.Value, 8, 8);
        }
    }

    /// First-run tutorial, the platform choice, and the legal pages.
    partial class Desk
    {
        class Step { public string Title, Text; public Func<FrameworkElement[]> At; public Action Before; public Func<UIElement> Extra; }
        readonly Dim dim = new Dim(); Border card; Grid cover; List<Step> steps; int at; FrameworkElement[] lit; double heightBefore; bool compactBefore;

        void MakeCover()
        {
            cover = F<Grid>("Cover"); card = new Border { Background = Ink.B(Ink.RaisedC), BorderBrush = Ink.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(18, 16, 18, 14), Margin = new Thickness(14), VerticalAlignment = VerticalAlignment.Top };
            KeyboardNavigation.SetTabNavigation(card, KeyboardNavigationMode.Cycle); KeyboardNavigation.SetControlTabNavigation(card, KeyboardNavigationMode.Cycle);
            cover.Children.Add(dim); cover.Children.Add(card);
            dim.MouseLeftButtonDown += (s, e) => { if (e.GetPosition(dim).Y < 44 && e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            cover.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { if (steps != null) EndTour(); else Uncover(); e.Handled = true; } };
            root.LayoutUpdated += (s, e) => { if (cover.Visibility == Visibility.Visible) Aim(); };
        }
        void Covered(bool on) { cover.Visibility = on ? Visibility.Visible : Visibility.Collapsed; F<FrameworkElement>("Desk").IsEnabled = !on; }
        void Uncover() { lit = null; Covered(false); F<Button>("SettingsBtn").Focus(); }

        static TextBlock Para(string s, double size, Brush b) { return new TextBlock { Text = s, FontSize = size, Foreground = b, TextWrapping = TextWrapping.Wrap }; }

        // ---------- platform ----------
        UIElement PlatformPicker(string group)
        {
            var w = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (string p in Platforms.All)
            {
                string name = p; var b = new RadioButton { Content = p, GroupName = group, IsChecked = p == cfg.Platform, Style = (Style)Application.Current.Resources["Pick"] };
                b.Checked += (s, e) => { if (cfg.Platform == name) return; cfg.Platform = name; cfg.Save(); foreach (Row r in rows) NamePlatform(r); ShowPlatforms(); }; w.Children.Add(b);
            }
            return w;
        }
        void ShowPlatforms() { var h = F<Border>("PlatformHost"); h.Child = PlatformPicker("settings"); }
        void NamePlatform(Row r)
        {
            string p = Platforms.For(cfg.Platform, r.M.Symbol); r.Go.Content = "Open in " + p;
            r.Go.ToolTip = p != cfg.Platform ? cfg.Platform + " does not list this market, so it opens in TradingView." : p == "MetaTrader 5" ? "Opens MetaTrader. Choose " + r.M.Symbol.Replace("/", "") + " there." : "Opens this market in your browser";
        }
        void OpenPlatform(Row r)
        {
            string p = Platforms.For(cfg.Platform, r.M.Symbol), link = p == "MetaTrader 5" ? Platforms.MetaTrader() : Platforms.Link(p, r.M.Symbol);
            try { if (Program.Profile != "") File.AppendAllText(Path.Combine(Settings.Dir, "opened.txt"), link + "\n"); else Process.Start(link); }
            catch (Exception ex) { Log.Write("Open " + p, ex); r.Hint.Text = "Could not open " + p + ". Check that this PC has a default browser."; r.Hint.Visibility = Visibility.Visible; }
        }

        // ---------- markets to follow ----------
        UIElement MarketPicker()
        {
            var w = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (PairInfo p in Popular.All)
            {
                PairInfo pair = p; Market m = Popular.Make(p);
                var b = new ToggleButton { Content = m.Name, ToolTip = m.Sub, IsChecked = cfg.Markets.Any(x => x.Symbol == p.Symbol), Style = (Style)Application.Current.Resources["Pick"] }; AutomationProperties.SetName(b, "Follow " + m.Name);
                b.Checked += (s, e) => { if (cfg.Markets.All(x => x.Symbol != pair.Symbol)) AddMarket(pair); };
                b.Unchecked += (s, e) => { Row r = rows.FirstOrDefault(x => x.M.Symbol == pair.Symbol); if (r != null) Remove(r); }; w.Children.Add(b);
            }
            return new ScrollViewer { Content = w, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        }

        // ---------- tutorial ----------
        static FrameworkElement[] On(params FrameworkElement[] e) { return e; }
        List<Step> Steps()
        {
            Func<Row> first = () => rows[0]; Action shut = () => { Expand(null); scroll.ScrollToTop(); }, openFirst = () => Expand(first());
            var l = new List<Step> {
                new Step { Title = "Welcome to Tapelight", Text = "Live prices, alerts and US news in one small window. First, which platform do you trade or read charts on? Tapelight will open markets there. Prices in this window always come from Kraken.", Before = shut, Extra = () => PlatformPicker("tour") },
                new Step { Title = "Pick your markets", Text = "Select a market to follow it, or select it again to remove it. You can search for hundreds more later.", Before = shut, Extra = MarketPicker },
                new Step { Title = "The light strip", Text = "One light for each market. Green is up over 24 hours, red is down, and a brighter light means a bigger move. The strip turns amber when an alert fires.", At = () => On(F<FrameworkElement>("StripMark")) },
                new Step { Title = "Next big US news", Text = "Counts down to the next important release, such as the jobs report. Click it to see everything coming up. Tapelight warns you 10 minutes before big news.", Before = shut, At = () => On(F<Button>("NextBtn")) },
                new Step { Title = "Trading hours", Text = "When Tokyo, London and New York are open, in your own time. The white line is now. An amber dot is big news, and a grey dot is smaller news.", At = () => On(F<FrameworkElement>("RailHost")) } };
            if (rows.Count > 0) l.AddRange(new[] {
                new Step { Title = "A market", Text = "The name, the last 24 hours as a line, the price now and the 24-hour change. Click a market to open it, and click again to close it.", Before = shut, At = () => On(first().Head) },
                new Step { Title = "The chart", Text = "Click anywhere on the chart to set an alert at that price. An amber line marks it.", Before = openFirst, At = () => On(first().Chart) },
                new Step { Title = "Alerts", Text = "Or type a price and choose \"Set alert\". Your alerts appear below as amber tags. Click a tag to remove it. Alerts work only while Tapelight is running.", Before = openFirst, At = () => On((FrameworkElement)first().Input.Parent) },
                new Step { Title = "Open, move or remove", Text = "\"Open in\" takes this market to your platform. \"Move up\" changes the order. \"Remove\" stops following it.", Before = openFirst, At = () => On(first().Tools) } });
            l.AddRange(new[] {
                new Step { Title = "Add market", Text = "Shows the popular markets first. Type a name or code, such as SOL or GBPCAD, to search the rest, then press Enter.", Before = shut, At = () => On(F<Button>("AddBtn")) },
                new Step { Title = "Connection", Text = "Shows that prices are live and which cities are open. It turns amber while Tapelight is reconnecting.", At = () => On(status) },
                new Step { Title = "Settings", Text = "Change your platform, sounds, news warnings, and whether Tapelight stays on top or starts with Windows. You can replay this tutorial and delete your data here too.", At = () => On(F<Button>("SettingsBtn")) },
                new Step { Title = "Shrink", Text = "Shrinks Tapelight to the light strip and your first six markets. Click it again for the full window. Double-clicking the top bar does the same.", At = () => On(F<Button>("CompactBtn")) },
                new Step { Title = "Minimise and close", Text = "The line hides Tapelight in the taskbar. The cross closes it. If you have alerts set, it keeps watching from the tray by the clock. Right-click its icon there to quit.", At = () => On(F<Button>("MinBtn"), F<Button>("CloseBtn")) },
                new Step { Title = "You're ready", Text = "Prices can be late or differ from your broker, so check there before you trade. Tapelight shows information only, not financial advice. The terms and privacy notice are in Settings." } });
            return l;
        }

        void StartTour()
        {
            compactBefore = cfg.Compact; if (cfg.Compact) SetCompact(false); heightBefore = Height; if (Height < 640) Height = 640;
            setPanel.Visibility = newsList.Visibility = searchPanel.Visibility = Visibility.Collapsed; Expand(null);
            steps = Steps(); Covered(true); Go(0);
        }
        void EndTour()
        {
            steps = null; lit = null; Expand(null); scroll.ScrollToTop(); Covered(false); Height = heightBefore; if (compactBefore) SetCompact(true);
            if (shot == null) { cfg.Toured = true; cfg.Save(); } F<Button>("AddBtn").Focus();
        }
        void Go(int i)
        {
            if (i >= steps.Count) { EndTour(); return; }
            at = i; if (i == 2) { List<Step> again = Steps(); steps = again; }   // the markets may have changed
            Step s = steps[i]; if (s.Before != null) s.Before(); lit = s.At == null ? null : s.At();
            var p = new StackPanel(); TextBlock h = Para(s.Title, 16, Ink.Text); h.FontWeight = FontWeights.SemiBold; p.Children.Add(h);
            TextBlock t = Para(s.Text, 13, Ink.Text); t.Margin = new Thickness(0, 6, 0, 0); t.LineHeight = 19; p.Children.Add(t); if (s.Extra != null) p.Children.Add(s.Extra());
            var bar = new DockPanel { Margin = new Thickness(-8, 14, 0, 0), LastChildFill = false };
            bool last = i == steps.Count - 1; Button next = Btn(last ? "Finish" : "Next", "Primary", () => Go(at + 1)); next.Height = 30; next.IsDefault = true; DockPanel.SetDock(next, Dock.Right); bar.Children.Add(next);
            if (i > 0) { Button back = Btn("Back", "Quiet", () => Go(at - 1)); back.Margin = new Thickness(0, 0, 6, 0); DockPanel.SetDock(back, Dock.Right); bar.Children.Add(back); }
            if (!last) bar.Children.Add(Btn("Skip tutorial", "Quiet", EndTour));
            TextBlock n = Txt((i + 1) + " of " + steps.Count, 12, Ink.Muted); n.Margin = new Thickness(last ? 8 : 6, 0, 0, 0); bar.Children.Add(n); p.Children.Add(bar);
            card.Child = p; AutomationProperties.SetName(next, (last ? "Finish" : "Next") + ". " + s.Title + ". " + s.Text);
            root.UpdateLayout(); Aim(); Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => next.Focus()));
        }

        /// Puts the bright spot on the thing being explained and the card beside it.
        void Aim()
        {
            Rect? hole = null;
            if (lit != null)
                foreach (FrameworkElement e in lit.Where(x => x.IsVisible && x.ActualWidth > 0))
                { Rect r = e.TransformToAncestor(root).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight)); hole = hole == null ? r : Rect.Union(hole.Value, r); }
            if (hole != null) { Rect r = hole.Value; r.Inflate(4, 4); r.Intersect(new Rect(3, 3, Math.Max(1, root.ActualWidth - 6), Math.Max(1, root.ActualHeight - 6))); hole = r.IsEmpty ? (Rect?)null : r; }
            if (dim.Hole != hole) { dim.Hole = hole; dim.InvalidateVisual(); }
            double ch = card.ActualHeight, h = root.ActualHeight, top = hole == null ? Math.Max(0, (h - ch - 28) / 2) : hole.Value.Bottom + ch + 28 < h ? hole.Value.Bottom : Math.Max(0, hole.Value.Top - ch - 28);
            var m = new Thickness(14, 14 + Math.Round(top), 14, 14); if (card.Margin != m) card.Margin = m;
        }

        // ---------- terms, privacy, delete ----------
        static string Doc(string name) { using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) using (var r = new StreamReader(s)) return r.ReadToEnd(); }
        void ShowDoc(string name)
        {
            steps = null; lit = null; var body = new StackPanel(); bool first = true; string who = Doc("publisher.txt").Trim();
            foreach (string line in (Doc(name) + (who == "" ? "" : "\n# Who publishes Tapelight\n" + who)).Split('\n').Select(x => x.Trim()).Where(x => x != ""))
            {
                bool head = line.StartsWith("# "); TextBlock t = Para(head ? line.Substring(2) : line, first ? 16 : 13, Ink.Text);
                if (head) { t.FontWeight = FontWeights.SemiBold; t.Margin = new Thickness(0, first ? 0 : 14, 0, 0); } else { t.Margin = new Thickness(0, 4, 0, 0); t.LineHeight = 19; }
                body.Children.Add(t); first = false;
            }
            var p = new DockPanel(); Button done = Btn("Done", "Primary", Uncover); done.Height = 30; done.HorizontalAlignment = HorizontalAlignment.Right; done.Margin = new Thickness(0, 14, 0, 0); DockPanel.SetDock(done, Dock.Bottom); p.Children.Add(done);
            var sv = new ScrollViewer { Content = body, Focusable = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Math.Max(200, ActualHeight - 120), Padding = new Thickness(0, 0, 10, 0) }; AutomationProperties.SetName(sv, name == "terms.md" ? "Terms of use" : "Privacy notice"); p.Children.Add(sv);
            card.Child = p; Covered(true); Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => sv.Focus()));
        }
        void AskDelete()
        {
            steps = null; lit = null; var p = new StackPanel(); TextBlock h = Para("Delete my data?", 16, Ink.Text); h.FontWeight = FontWeights.SemiBold; p.Children.Add(h);
            TextBlock t = Para("This removes your markets, alerts, settings, saved calendar and error log from this PC, and turns off \"Start with Windows\". Tapelight then closes. You cannot undo it.", 13, Ink.Text); t.Margin = new Thickness(0, 6, 0, 0); t.LineHeight = 19; p.Children.Add(t);
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            Button del = Btn("Delete and close", "Quiet", DeleteAll), keep = Btn("Keep my data", "Primary", Uncover); keep.Height = 30; del.Margin = new Thickness(0, 0, 6, 0); del.Foreground = Ink.B(Ink.DownC); bar.Children.Add(del); bar.Children.Add(keep); p.Children.Add(bar);
            card.Child = p; Covered(true); Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => keep.Focus()));
        }
        void DeleteAll()
        {
            timer.Stop(); feed.Stop(); if (tray != null) tray.Dispose();
            try
            {
                SetStartup(false);
                // Only files Tapelight writes; the folder goes too once it is empty.
                foreach (string n in new[] { "settings.json", "settings.json.tmp", "settings.json.bad", "news.json", "news-fed.txt", "news-bea.txt", "news-census.txt", "log.txt", "opened.txt" }) File.Delete(Path.Combine(Settings.Dir, n));
                if (Directory.Exists(Settings.Dir) && !Directory.EnumerateFileSystemEntries(Settings.Dir).Any()) Directory.Delete(Settings.Dir);
            }
            catch (Exception ex) { MessageBox.Show("Some files could not be deleted: " + ex.Message + "\n\nYou can delete them yourself in " + Settings.Dir, "Tapelight"); }
            Environment.Exit(0);
        }
    }
}
