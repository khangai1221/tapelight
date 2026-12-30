using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("Tapelight")]
[assembly: AssemblyProduct("Tapelight")]
[assembly: AssemblyDescription("A small live trading desk for Windows")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace Tapelight
{
    static class Program
    {
        public static string Profile = "";
        [STAThread]
        static void Main(string[] args)
        {
            int shot = Array.IndexOf(args, "--shot");
            // --profile name: separate settings and a separate running copy, used by the tests.
            int prof = Array.IndexOf(args, "--profile"); string id = prof >= 0 && prof + 1 < args.Length ? "." + args[prof + 1] : "";
            Profile = id; if (id != "") Settings.Dir += id;
            bool first; var one = new Mutex(true, "Tapelight.SingleInstance" + id, out first);
            var wake = new EventWaitHandle(false, EventResetMode.AutoReset, "Tapelight.Show" + id);
            if (!first && shot < 0) { wake.Set(); return; }
            // A window this small draws faster and lighter without loading the graphics driver.
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            app.DispatcherUnhandledException += (s, e) => { Log.Write("Unhandled", e.Exception); e.Handled = shot < 0; };
            app.Resources = (ResourceDictionary)Load("Theme.xaml");
            var w = new Desk(shot >= 0 ? args.Skip(shot + 1).ToArray() : null);
            if (shot < 0) ThreadPool.RegisterWaitForSingleObject(wake, (o, t) => w.Dispatcher.BeginInvoke((Action)w.Reveal), null, -1, false);
            app.Run(w); GC.KeepAlive(one);
        }
        public static object Load(string name) { using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) return XamlReader.Load(s); }
    }

    class Row
    {
        public Market M; public double Seen; public StackPanel Root = new StackPanel(); public ToggleButton Head; public TextBlock Price, Pct, Bell, Sub; public Spark Spark;
        public Border Body; public Chart Chart; public WrapPanel Chips; public Button Go; public Panel Tools; public TextBox Input; public TextBlock Range, Hint;
    }

    partial class Desk : Window
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);

        readonly Settings cfg = Settings.Load(); readonly Feed feed = new Feed(); readonly News news = new News();
        readonly List<Row> rows = new List<Row>(); readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
        readonly LightStrip strip = new LightStrip(); readonly DayRail rail = new DayRail();
        readonly string[] shot; Forms.NotifyIcon tray; bool quitting; int beat; Row open; List<NewsEvent> shownNews;
        FrameworkElement root; StackPanel list; TextBlock nextTitle, nextWhen, nextMeta, status; Panel searchPanel, newsList, setPanel; TextBox search; ListBox results; ScrollViewer scroll; UniformGrid mini;

        T F<T>(string n) where T : class { return root.FindName(n) as T; }

        public Desk(string[] shotArgs)
        {
            shot = shotArgs;
            Title = "Tapelight"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanResize; Background = Ink.Ground; Foreground = Ink.Text;
            FontFamily = Ink.Words; FontSize = 13; UseLayoutRounding = true; Width = 392; MinWidth = 340; MaxWidth = 620; MinHeight = 380; Height = Math.Max(380, cfg.Height);
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico")) Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0) });
            root = (FrameworkElement)Program.Load("Desk.xaml"); Content = root;
            F<Border>("StripHost").Child = strip; F<Border>("RailHost").Child = rail; strip.IsHitTestVisible = false;
            list = F<StackPanel>("List"); nextTitle = F<TextBlock>("NextTitle"); nextWhen = F<TextBlock>("NextWhen"); nextMeta = F<TextBlock>("NextMeta"); status = F<TextBlock>("Status");
            searchPanel = F<Panel>("SearchPanel"); newsList = F<Panel>("NewsList"); setPanel = F<Panel>("SettingsPanel"); search = F<TextBox>("Search"); results = F<ListBox>("Results");
            scroll = F<ScrollViewer>("Scroll"); mini = F<UniformGrid>("Mini");

            F<Border>("TitleBar").MouseLeftButtonDown += (s, e) => { if (e.ClickCount == 2) SetCompact(!cfg.Compact); else if (e.ButtonState == MouseButtonState.Pressed) { DragMove(); KeepPlace(); } };
            F<Button>("CloseBtn").Click += (s, e) => Close();
            F<Button>("MinBtn").Click += (s, e) => WindowState = WindowState.Minimized;
            F<Button>("CompactBtn").Click += (s, e) => SetCompact(!cfg.Compact);
            F<Button>("SettingsBtn").Click += (s, e) => { if (cfg.Compact) { SetCompact(false); setPanel.Visibility = Visibility.Collapsed; } Toggle(setPanel); };
            F<Button>("NextBtn").Click += (s, e) => { Toggle(newsList); shownNews = null; RenderNews(); };
            F<Button>("AddBtn").Click += async (s, e) => await OpenSearch();
            search.TextChanged += (s, e) => Find();
            search.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) CloseSearch();
                else if (e.Key == Key.Enter) AddSelected();
                else if (e.Key == Key.Down && results.Items.Count > 0) { results.SelectedIndex = Math.Min(results.Items.Count - 1, results.SelectedIndex + 1); results.ScrollIntoView(results.SelectedItem); e.Handled = true; }
                else if (e.Key == Key.Up && results.SelectedIndex > 0) { results.SelectedIndex--; results.ScrollIntoView(results.SelectedItem); e.Handled = true; }
            };
            results.PreviewMouseLeftButtonUp += (s, e) => { if (ItemsControl.ContainerFromElement(results, e.OriginalSource as DependencyObject) != null) AddSelected(); };

            Check("TopBox", cfg.OnTop, v => { cfg.OnTop = v; Topmost = v; });
            Check("SoundBox", cfg.Sound, v => cfg.Sound = v);
            Check("NewsBox", cfg.NewsAlerts, v => cfg.NewsAlerts = v);
            Check("StartBox", StartsWithWindows(), SetStartup);

            F<Button>("TourBtn").Click += (s, e) => StartTour(); F<Button>("TermsBtn").Click += (s, e) => ShowDoc("terms.md"); F<Button>("PrivacyBtn").Click += (s, e) => ShowDoc("privacy.md"); F<Button>("DeleteBtn").Click += (s, e) => AskDelete();
            MakeCover(); ShowPlatforms();
            foreach (Market m in cfg.Markets) AddRow(m);
            if (!cfg.Toured && shot == null) ContentRendered += (s, e) => { if (!cfg.Toured && steps == null) StartTour(); };
            Topmost = cfg.OnTop && shot == null; Place(); SetCompact(cfg.Compact);
            SourceInitialized += (s, e) => { int round = 2, dark = 1; IntPtr h = new WindowInteropHelper(this).Handle; DwmSetWindowAttribute(h, 33, ref round, 4); DwmSetWindowAttribute(h, 20, ref dark, 4); };
            Closing += OnClosing; Closed += (s, e) => { feed.Stop(); if (tray != null) tray.Dispose(); };
            feed.SetMarkets(cfg.Markets); feed.Start(); Task.Run((Func<Task>)news.Loop);
            timer.Interval = TimeSpan.FromMilliseconds(200); timer.Tick += (s, e) => Tick(); timer.Start(); RenderNews();
            if (shot == null) { MakeTray(); SystemEvents.PowerModeChanged += (s, e) => { if (e.Mode == PowerModes.Resume) feed.Reconnect(); }; }
            else { ShowInTaskbar = false; ShowActivated = false; Left = -4000; Top = 0; Loaded += async (s, e) => await Shoot(); }
        }

        // ---------- window ----------
        void Place()
        {
            var v = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            WindowStartupLocation = WindowStartupLocation.Manual;
            if (!double.IsNaN(cfg.Left) && !double.IsNaN(cfg.Top) && v.Contains(new Point(cfg.Left + 60, cfg.Top + 20))) { Left = cfg.Left; Top = cfg.Top; }
            else { Left = SystemParameters.WorkArea.Right - Width - 24; Top = SystemParameters.WorkArea.Top + 24; }
        }
        void KeepPlace() { if (WindowState == WindowState.Normal && shot == null) { cfg.Left = Left; cfg.Top = Top; cfg.Save(); } }

        void SetCompact(bool on)
        {
            if (on && !cfg.Compact) cfg.Height = ActualHeight;
            cfg.Compact = on;
            F<FrameworkElement>("Full").Visibility = on ? Visibility.Collapsed : Visibility.Visible; mini.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            var b = F<Button>("CompactBtn"); b.ToolTip = on ? "Show the full desk" : "Shrink to the light strip"; AutomationProperties.SetName(b, (string)b.ToolTip); b.Content = on ? "\uE740" : "\uE73F";
            MinHeight = on ? 88 : 380; MaxHeight = on ? 88 : double.PositiveInfinity; Height = on ? 88 : Math.Max(380, cfg.Height);
            if (shot == null) cfg.Save();
        }

        public void Reveal() { Show(); if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); }

        void MakeTray()
        {
            Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico");
            tray = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(s, 16, 16), Text = "Tapelight", Visible = true };
            var menu = new Forms.ContextMenu();
            menu.MenuItems.Add("Open Tapelight", (o, e) => Reveal());
            menu.MenuItems.Add("Quit", (o, e) => { quitting = true; Close(); });
            tray.ContextMenu = menu; tray.MouseClick += (o, e) => { if (e.Button == Forms.MouseButtons.Left) Reveal(); }; tray.BalloonTipClicked += (o, e) => Reveal();
        }

        void OnClosing(object s, CancelEventArgs e)
        {
            if (shot != null) return;
            if (!cfg.Compact) cfg.Height = ActualHeight;
            KeepPlace(); cfg.Save();
            // With alerts set, closing the window keeps watching from the tray.
            if (!quitting && cfg.Markets.Any(m => m.Alerts.Count > 0)) { e.Cancel = true; Hide(); Notify("Still watching your alerts", "Tapelight is in the tray. Right-click its icon to quit."); }
        }

        void Notify(string title, string text) { if (tray != null) tray.ShowBalloonTip(8000, title, text, Forms.ToolTipIcon.None); }

        void Check(string name, bool on, Action<bool> set) { var c = F<CheckBox>(name); c.IsChecked = on; RoutedEventHandler h = (s, e) => { set(c.IsChecked == true); cfg.Save(); }; c.Checked += h; c.Unchecked += h; }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static bool StartsWithWindows() { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("Tapelight" + Program.Profile) != null; }
        static void SetStartup(bool on)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                if (on) k.SetValue("Tapelight" + Program.Profile, "\"" + Assembly.GetExecutingAssembly().Location + "\""); else k.DeleteValue("Tapelight" + Program.Profile, false);
        }

        void Toggle(Panel p)
        {
            bool show = p.Visibility != Visibility.Visible;
            setPanel.Visibility = newsList.Visibility = Visibility.Collapsed; p.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (show) scroll.ScrollToTop();
        }

        // ---------- markets ----------
        static TextBlock Txt(string s, double size, Brush b) { return new TextBlock { Text = s, FontSize = size, Foreground = b, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }; }
        Button Btn(string text, string style, Action a) { var b = new Button { Content = text, Style = (Style)Application.Current.Resources[style] }; b.Click += (s, e) => a(); return b; }

        void AddRow(Market m)
        {
            var r = new Row { M = m };
            var g = new Grid { Height = 56 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(106) });
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var nm = new StackPanel { Orientation = Orientation.Horizontal }; TextBlock n = Txt(m.Name, 14.5, Ink.Text); n.FontWeight = FontWeights.SemiBold; nm.Children.Add(n);
            r.Bell = new TextBlock { Text = "\uEA8F", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 10, Foreground = Ink.Signal, Margin = new Thickness(6, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center }; nm.Children.Add(r.Bell);
            left.Children.Add(nm); r.Sub = Txt(m.Sub, 11.5, Ink.Muted); left.Children.Add(r.Sub); g.Children.Add(left);
            r.Spark = new Spark { M = m, Height = 26, Margin = new Thickness(6, 0, 10, 0) }; Grid.SetColumn(r.Spark, 1); g.Children.Add(r.Spark);
            var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            r.Price = Txt("", 17, Ink.Text); r.Price.FontFamily = Ink.Figures; r.Price.HorizontalAlignment = HorizontalAlignment.Right;
            r.Pct = Txt("", 12, Ink.Muted); r.Pct.FontFamily = Ink.Figures; r.Pct.HorizontalAlignment = HorizontalAlignment.Right; r.Pct.Margin = new Thickness(0, 1, 0, 0);
            right.Children.Add(r.Price); right.Children.Add(r.Pct); Grid.SetColumn(right, 2); g.Children.Add(right);
            r.Head = new ToggleButton { Content = g, Style = (Style)Application.Current.Resources["RowHead"] };
            r.Head.Checked += (s, e) => { if (open != r) Expand(r); }; r.Head.Unchecked += (s, e) => { if (open == r) Expand(null); };
            r.Root.Children.Add(r.Head);

            r.Body = new Border { Visibility = Visibility.Collapsed, Padding = new Thickness(20, 4, 20, 16) }; var body = new StackPanel(); r.Body.Child = body;
            r.Chart = new Chart { M = m, Height = 132 }; r.Chart.Picked += p => AddAlert(r, p); body.Children.Add(r.Chart);
            r.Range = Txt("", 11.5, Ink.Muted); r.Range.Margin = new Thickness(0, 6, 0, 10); body.Children.Add(r.Range);
            var line = new DockPanel(); Button set = Btn("Set alert", "Primary", () => ReadAlert(r)); set.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(set, Dock.Right); line.Children.Add(set);
            r.Input = new TextBox { Style = (Style)Application.Current.Resources["Field"], Tag = "Alert price, or click the chart", FontFamily = Ink.Words }; AutomationProperties.SetName(r.Input, "Alert price for " + m.Name);
            r.Input.KeyDown += (s, e) => { if (e.Key == Key.Enter) ReadAlert(r); }; line.Children.Add(r.Input); body.Children.Add(line);
            r.Hint = Txt("", 11.5, Ink.Down); r.Hint.Margin = new Thickness(0, 6, 0, 0); r.Hint.Visibility = Visibility.Collapsed; r.Hint.TextWrapping = TextWrapping.Wrap; body.Children.Add(r.Hint);
            r.Chips = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) }; body.Children.Add(r.Chips);
            r.Go = Btn("", "Quiet", () => OpenPlatform(r)); r.Go.Foreground = Ink.Text; NamePlatform(r);
            var tools = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-8, 4, 0, 0) };
            r.Tools = tools; tools.Children.Add(r.Go); tools.Children.Add(Btn("Move up", "Quiet", () => MoveUp(r))); tools.Children.Add(Btn("Remove", "Quiet", () => Remove(r))); body.Children.Add(tools);
            r.Root.Children.Add(r.Body); rows.Add(r); list.Children.Add(r.Root); Chips(r); Paint(r); Rebuild();
        }

        void Rebuild()
        {
            strip.Markets = cfg.Markets.ToList(); strip.InvalidateVisual();
            mini.Children.Clear(); mini.Columns = Math.Max(1, Math.Min(6, cfg.Markets.Count));
            foreach (Market m in cfg.Markets.Take(6))
            {
                var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                TextBlock a = Txt(m.Symbol.StartsWith("PAXG") ? "Gold" : m.Name == m.Symbol ? m.Symbol.Replace("/", "") : m.Symbol.Split('/')[0].TrimEnd('x'), 11, Ink.Muted), b = Txt("", 13.5, Ink.Muted);
                a.HorizontalAlignment = b.HorizontalAlignment = HorizontalAlignment.Center; b.FontFamily = Ink.Figures; s.Children.Add(a); s.Children.Add(b); s.Tag = m; mini.Children.Add(s);
            }
            PaintMini(); F<TextBlock>("Empty").Visibility = cfg.Markets.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        void PaintMini() { foreach (StackPanel s in mini.Children) { var m = (Market)s.Tag; var b = (TextBlock)s.Children[1]; b.Text = m.HasPrice ? Ink.Pct(m.ChangePct) : "\u2013"; b.Foreground = Ink.Side(m.ChangePct); } }

        void Expand(Row r)
        {
            open = r;
            foreach (Row x in rows) { bool on = x == r; x.Head.IsChecked = on; x.Body.Visibility = on ? Visibility.Visible : Visibility.Collapsed; x.Hint.Visibility = Visibility.Collapsed; }
            if (r != null) { Paint(r); r.Root.UpdateLayout(); r.Root.BringIntoView(); }
        }

        void Paint(Row r)
        {
            Market m = r.M;
            r.Price.Text = m.HasPrice ? m.Fmt(m.Last) : "\u2013"; r.Pct.Text = m.HasPrice ? Ink.Pct(m.ChangePct) : "Waiting"; r.Pct.Foreground = m.HasPrice ? Ink.Side(m.ChangePct) : Ink.Muted;
            r.Bell.Visibility = m.Alerts.Count > 0 ? Visibility.Visible : Visibility.Collapsed; r.Spark.InvalidateVisual();
            r.Sub.Text = m.Thin ? "Thinly traded, may be off" : m.Sub; r.Sub.Foreground = m.Thin ? Ink.Signal : Ink.Muted;
            r.Sub.ToolTip = m.Thin ? "Few people trade this pair on Kraken, so its price can lag the wider market." : null;
            AutomationProperties.SetName(r.Head, m.Name + ", " + r.Price.Text + ", " + r.Pct.Text + " in 24 hours" + (m.Thin ? ", thinly traded" : ""));
            if (r == open) { r.Chart.InvalidateVisual(); r.Range.Text = m.HasPrice ? "24-hour low " + m.Fmt(m.Low) + ", high " + m.Fmt(m.High) + (Cross.Is(m.Symbol) ? ", from " + string.Join(" and ", Cross.Legs(m.Symbol)) : "") : ""; AutomationProperties.SetName(r.Chart, m.Name + " chart, last 24 hours. " + r.Range.Text); }
        }

        void Chips(Row r)
        {
            r.Chips.Children.Clear(); r.Chips.Visibility = r.M.Alerts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (double a in r.M.Alerts.OrderByDescending(x => x))
            {
                double p = a; Button b = Btn(r.M.Fmt(p) + "   \u00D7", "Chip", () => { r.M.Alerts.Remove(p); cfg.Save(); Chips(r); Paint(r); });
                b.ToolTip = "Remove this alert"; AutomationProperties.SetName(b, "Remove alert at " + r.M.Fmt(p)); r.Chips.Children.Add(b);
            }
        }

        void ReadAlert(Row r)
        {
            double v; string t = r.Input.Text.Replace(" ", "").Replace(",", "");
            if (!double.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) || v <= 0)
            { r.Hint.Text = "Type a price such as " + r.M.Fmt(r.M.HasPrice ? r.M.Last : 100) + "."; r.Hint.Visibility = Visibility.Visible; return; }
            AddAlert(r, v);
        }
        void AddAlert(Row r, double p)
        {
            if (p <= 0) return;
            r.Hint.Visibility = Visibility.Collapsed; r.Input.Text = ""; if (!r.M.Alerts.Contains(p)) r.M.Alerts.Add(p);
            r.M.Armed = r.M.HasPrice ? r.M.Last : 0; cfg.Save(); Chips(r); Paint(r);
        }
        void MoveUp(Row r)
        {
            int i = rows.IndexOf(r); if (i < 1) return;
            rows.RemoveAt(i); rows.Insert(i - 1, r); list.Children.Remove(r.Root); list.Children.Insert(i - 1, r.Root);
            cfg.Markets = rows.Select(x => x.M).ToList(); cfg.Save(); Rebuild();
        }
        void Remove(Row r)
        {
            if (open == r) open = null;
            rows.Remove(r); list.Children.Remove(r.Root); cfg.Markets.Remove(r.M); cfg.Save(); feed.SetMarkets(cfg.Markets); Rebuild();
        }

        // ---------- add a market ----------
        async Task OpenSearch()
        {
            if (searchPanel.Visibility == Visibility.Visible) { CloseSearch(); return; }
            searchPanel.Visibility = Visibility.Visible; search.Text = ""; search.Focus(); var note = F<TextBlock>("SearchNote"); note.Text = "Loading markets"; note.Visibility = Visibility.Visible;
            try { await feed.LoadPairs(); Find(); } catch (Exception ex) { Log.Write("Pairs", ex); note.Text = "Could not load the market list. Check your connection, then open this again."; }
        }
        void CloseSearch() { searchPanel.Visibility = Visibility.Collapsed; F<Button>("AddBtn").Focus(); }
        void Find()
        {
            if (feed.Pairs.Count == 0) return;
            string q = search.Text.Trim(), flat = q.Replace("/", "");
            var hits = feed.Pairs.Where(p => cfg.Markets.All(m => m.Symbol != p.Symbol))
                .Select(p => new { p, n = Names.Of(p.Symbol), f = p.Symbol.Replace("/", "") })
                .Where(x => x.f.IndexOf(flat, StringComparison.OrdinalIgnoreCase) >= 0 || x.n.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(x => x.f.StartsWith(flat, StringComparison.OrdinalIgnoreCase) || x.n.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(x => x.p.Symbol.EndsWith("/USD") ? 0 : 1).ThenBy(x => x.p.Symbol.Length).ThenBy(x => x.p.Symbol).Take(30).ToList();
            results.Items.Clear();
            if (q == "") hits = Popular.All.Where(p => cfg.Markets.All(m => m.Symbol != p.Symbol)).Select(p => new { p, n = Names.Of(p.Symbol), f = "" }).ToList();
            foreach (var h in hits) results.Items.Add(new ListBoxItem { Tag = h.p, Content = h.n == h.p.Symbol ? h.n : h.n + "   " + h.p.Symbol });
            if (hits.Count > 0) results.SelectedIndex = 0;
            var note = F<TextBlock>("SearchNote"); note.Text = "No market matches. Try a code such as SOL or GBPCAD."; note.Visibility = hits.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        void AddMarket(PairInfo p) { Market m = Popular.Make(p); cfg.Markets.Add(m); cfg.Save(); feed.SetMarkets(cfg.Markets); AddRow(m); feed.Added(m); }
        void AddSelected()
        {
            var i = results.SelectedItem as ListBoxItem; if (i == null) return; AddMarket((PairInfo)i.Tag); CloseSearch(); rows.Last().Root.UpdateLayout(); rows.Last().Root.BringIntoView();
        }

        // ---------- heartbeat ----------
        void Tick()
        {
            beat++; bool lights = false;
            if (strip.Signal > 0) { strip.Signal = Math.Max(0, strip.Signal - 0.05); lights = true; }
            foreach (Row r in rows)
            {
                Market m = r.M;
                if (m.Dirty && beat % 3 == 0)
                {
                    m.Dirty = false; double was = r.Seen, now = m.Last;
                    if (m.HasPrice) { if (was > 0 && now != was) { m.Pulse = 1; m.PulseDir = now > was ? 1 : -1; } TestAlerts(r, now); r.Seen = now; }
                    if (IsVisible) { Paint(r); lights = true; if (cfg.Compact) PaintMini(); }
                }
                if (m.Pulse > 0)
                {
                    m.Pulse = Math.Max(0, m.Pulse - 0.34); lights = true;
                    r.Price.Foreground = m.Pulse == 0 ? Ink.Text : Ink.B(Ink.Mix(Ink.TextC, m.PulseDir > 0 ? Ink.UpC : Ink.DownC, m.Pulse));
                }
            }
            if (lights && IsVisible) strip.InvalidateVisual();
            if (beat % 5 == 0) RenderNews();
        }

        void TestAlerts(Row r, double now)
        {
            Market m = r.M; double from = m.Armed > 0 ? m.Armed : r.Seen; m.Armed = 0;
            if (from <= 0 || m.Alerts.Count == 0) return;
            foreach (double a in m.Alerts.Where(x => (from < x && now >= x) || (from > x && now <= x)).ToList())
            {
                m.Alerts.Remove(a); cfg.Save(); Chips(r); strip.Signal = 1;
                Notify(m.Name + " reached " + m.Fmt(a), "Now at " + m.Fmt(now) + ", " + Ink.Pct(m.ChangePct) + " in 24 hours.");
                if (cfg.Sound) System.Media.SystemSounds.Exclamation.Play();
            }
        }

        static string In(TimeSpan t) { return t.TotalMinutes < 1 ? "now" : t.TotalHours < 1 ? "in " + (int)t.TotalMinutes + "m" : t.TotalDays < 1 ? "in " + (int)t.TotalHours + "h " + t.Minutes + "m" : "in " + (int)t.TotalDays + "d " + t.Hours + "h"; }
        static string Set(TextBlock t, string s) { if (t.Text != s) t.Text = s; return s; }

        void RenderNews()
        {
            DateTime now = DateTime.Now; List<NewsEvent> all = news.Events;
            NewsEvent next = all.FirstOrDefault(e => e.Impact == "High" && e.Local > now.AddMinutes(-1)) ?? all.FirstOrDefault(e => e.Impact == "Medium" && e.Local > now.AddMinutes(-1));
            if (next != null)
            {
                Set(nextTitle, next.Title); Set(nextWhen, In(next.Local - now)); nextWhen.Foreground = next.Local - now < TimeSpan.FromMinutes(15) ? Ink.Signal : Ink.Text;
                Set(nextMeta, (next.Impact == "High" ? "High impact, " : "Medium impact, ") + next.Local.ToString(next.Local.Date < now.Date.AddDays(6) ? "dddd HH:mm" : "ddd d MMM, HH:mm", CultureInfo.InvariantCulture) + (news.Missing != "" ? ". Not loaded: " + news.Missing : ""));
            }
            else { Set(nextTitle, all.Count > 0 ? "No more releases on the calendar" : "Loading the US calendar"); Set(nextWhen, ""); Set(nextMeta, all.Count > 0 ? "Get the latest Tapelight for new dates" : ""); }
            AutomationProperties.SetName(F<Button>("NextBtn"), "Next US release: " + nextTitle.Text + ", " + nextWhen.Text + ". " + nextMeta.Text);
            if (cfg.NewsAlerts && shot == null)
                foreach (NewsEvent e in all.Where(e => e.Impact == "High" && !e.Notified && e.Local > now && e.Local - now < TimeSpan.FromMinutes(10)))
                { e.Notified = true; Notify(e.Title + " " + In(e.Local - now), "High impact, from the " + e.Source + " calendar"); }
            List<string> cities = DayRail.OpenCities(DateTime.UtcNow);
            Set(status, (feed.Live ? "Live from Kraken" : "Reconnecting to Kraken") + (cities.Count > 0 ? ". " + string.Join(" and ", cities) + " open" : "")); status.Foreground = feed.Live ? Ink.Muted : Ink.Signal;
            if (beat % 150 == 0 || rail.Events != all) { rail.Events = all; rail.Now = now; rail.InvalidateVisual(); AutomationProperties.SetName(rail, "Trading hours. " + (cities.Count > 0 ? string.Join(" and ", cities) + " open now" : "Tokyo, London and New York are closed now")); AutomationProperties.SetName(strip, "One light per market, coloured by its 24-hour change"); }
            if (newsList.Visibility == Visibility.Visible && (shownNews != all || beat % 300 == 0))
            {
                shownNews = all; newsList.Children.Clear(); string day = null;
                foreach (NewsEvent e in all.Where(e => e.Local > now && (e.Impact == "High" || e.Impact == "Medium")).Take(12))
                {
                    string d = e.Local.Date == now.Date ? "Today" : e.Local.Date == now.Date.AddDays(1) ? "Tomorrow" : e.Local.ToString(e.Local.Date < now.Date.AddDays(6) ? "dddd" : "dddd d MMMM", CultureInfo.InvariantCulture);
                    if (d != day) { TextBlock h = Txt(d, 12, Ink.Muted); h.Margin = new Thickness(0, day == null ? 0 : 8, 0, 2); newsList.Children.Add(h); day = d; }
                    var g = new Grid { Height = 24 }; foreach (double cw in new double[] { 52, -1 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = cw < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(cw) });
                    TextBlock[] c = { Txt(e.Local.ToString("HH:mm"), 12.5, Ink.Text), Txt(e.Title, 12.5, e.Impact == "High" ? Ink.Signal : Ink.Text) };
                    c[0].FontFamily = Ink.Figures; c[1].ToolTip = "From the " + e.Source + " calendar";
                    for (int i = 0; i < 2; i++) { Grid.SetColumn(c[i], i); g.Children.Add(c[i]); }
                    newsList.Children.Add(g);
                }
                if (newsList.Children.Count == 0) newsList.Children.Add(Txt("Nothing left on the calendar.", 12.5, Ink.Muted));
            }
        }

        // ---------- --shot out.png scale state[:arg] ... : saves pictures of the real window, for testing and the ad ----------
        async Task Shoot()
        {
            try
            {
                double scale = double.Parse(shot[1], CultureInfo.InvariantCulture);
                for (int i = 0; i < 100 && !(rows.All(r => r.M.HasPrice && r.M.Closes.Count > 1) && news.Events.Count > 0); i++) await Task.Delay(200);
                await Task.Delay(900);
                foreach (string st in shot.Skip(2))
                {
                    string[] p = st.Split(':'); SetCompact(p[0] == "compact"); Expand(null); setPanel.Visibility = newsList.Visibility = searchPanel.Visibility = Visibility.Collapsed; scroll.ScrollToTop(); if (cover.Visibility == Visibility.Visible) { steps = null; Uncover(); }
                    if (p[0] != "compact" && p.Length > 2) Height = double.Parse(p[2]);
                    if (p[0] == "ready" || p[0] == "open" || p[0] == "fire") { Row r = rows[int.Parse(p[1])]; if (p.Length > 3) { r.M.Alerts.Clear(); double lo = r.M.Closes.Min(), hi = r.M.Closes.Max(); r.M.Alerts.Add(Math.Round(lo + (hi - lo) * double.Parse(p[3], CultureInfo.InvariantCulture), r.M.Decimals)); Chips(r); } Expand(r); }
                    if (p[0] == "news") { Toggle(newsList); shownNews = null; RenderNews(); }
                    if (p[0] == "settings") Toggle(setPanel);
                    if (p[0].StartsWith("tour")) { StartTour(); Go(int.Parse(p[0].Substring(4)) - 1); }
                    if (p[0] == "terms" || p[0] == "privacy") ShowDoc(p[0] + ".md");
                    if (p[0] == "delete") AskDelete();
                    if (p[0] == "search") { await OpenSearch(); search.Text = p[1]; }
                    if (p[0] == "fire") strip.Signal = 0.9;
                    timer.Stop(); foreach (Row r in rows) { r.M.Pulse = 0; r.Price.Foreground = Ink.Text; Paint(r); } PaintMini(); strip.InvalidateVisual();
                    await Task.Delay(500); UpdateLayout();
                    var rt = new RenderTargetBitmap((int)Math.Round(root.ActualWidth * scale), (int)Math.Round(root.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); rt.Render(root);
                    var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rt)); using (FileStream f = File.Create(Path.Combine(shot[0], p[0] + ".png"))) enc.Save(f);
                    strip.Signal = 0; timer.Start();
                }
            }
            catch (Exception ex) { File.WriteAllText(Path.Combine(shot[0], "error.txt"), ex.ToString()); }
            quitting = true; Close();
        }
    }
}
