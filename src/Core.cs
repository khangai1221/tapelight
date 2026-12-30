using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Tapelight
{
    /// Small JSON reader/writer, so the app needs no extra libraries.
    static class Json
    {
        public static object Parse(string s) { int i = 0; object v = Value(s, ref i); return v; }

        static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        static object Value(string s, ref int i)
        {
            Ws(s, ref i);
            if (i >= s.Length) throw new FormatException("Unexpected end of JSON");
            char c = s[i];
            if (c == '{')
            {
                var d = new Dictionary<string, object>(); i++; Ws(s, ref i);
                if (s[i] == '}') { i++; return d; }
                while (true)
                {
                    Ws(s, ref i); string k = Str(s, ref i); Ws(s, ref i);
                    if (s[i++] != ':') throw new FormatException("Expected :");
                    d[k] = Value(s, ref i); Ws(s, ref i);
                    char n = s[i++];
                    if (n == '}') return d;
                    if (n != ',') throw new FormatException("Expected ,");
                }
            }
            if (c == '[')
            {
                var l = new List<object>(); i++; Ws(s, ref i);
                if (s[i] == ']') { i++; return l; }
                while (true)
                {
                    l.Add(Value(s, ref i)); Ws(s, ref i);
                    char n = s[i++];
                    if (n == ']') return l;
                    if (n != ',') throw new FormatException("Expected ,");
                }
            }
            if (c == '"') return Str(s, ref i);
            int st = i;
            while (i < s.Length && ",]} \t\r\n".IndexOf(s[i]) < 0) i++;
            string t = s.Substring(st, i - st);
            if (t == "true") return true;
            if (t == "false") return false;
            if (t == "null") return null;
            return double.Parse(t, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        static string Str(string s, ref int i)
        {
            if (s[i] != '"') throw new FormatException("Expected string");
            i++; var b = new StringBuilder();
            while (s[i] != '"')
            {
                char c = s[i++];
                if (c != '\\') { b.Append(c); continue; }
                c = s[i++];
                if (c == 'n') b.Append('\n'); else if (c == 't') b.Append('\t'); else if (c == 'r') b.Append('\r');
                else if (c == 'b') b.Append('\b'); else if (c == 'f') b.Append('\f');
                else if (c == 'u') { b.Append((char)Convert.ToInt32(s.Substring(i, 4), 16)); i += 4; }
                else b.Append(c);
            }
            i++; return b.ToString();
        }

        public static string Quote(string s)
        {
            var b = new StringBuilder("\"");
            foreach (char c in s)
                if (c == '"' || c == '\\') b.Append('\\').Append(c);
                else if (c < 32) b.Append("\\u").Append(((int)c).ToString("x4"));
                else b.Append(c);
            return b.Append('"').ToString();
        }

        public static Dictionary<string, object> Obj(object o) { return o as Dictionary<string, object>; }
        public static List<object> Arr(object o) { return o as List<object>; }
        public static object Get(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) ? v : null; }
        public static double Num(object o, double fallback)
        {
            if (o is double) return (double)o;
            double v; return o is string && double.TryParse((string)o, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }
    }

    class Market
    {
        public string Symbol, Name, Sub, Rest;
        public int Decimals = 2;
        public double Last, ChangePct, High, Low;
        public bool HasPrice, Thin;                       // Thin: few buyers and sellers here, so the price can lag the wider market
        public List<double> Closes = new List<double>();   // 15-minute closes, last 24 hours
        public KeyValuePair<long, double>[] Hist;          // the same closes with their times
        public List<double> Alerts = new List<double>();
        public volatile bool Dirty;
        public double Pulse, Armed; public int PulseDir;          // UI only
        public string Fmt(double v) { return v.ToString("N" + Decimals, CultureInfo.InvariantCulture); }
    }

    class NewsEvent { public string Title, Impact, Source; public DateTime Local; public bool Notified; }

    class PairInfo { public string Symbol, Rest; public int Decimals; }

    static class Names
    {
        static readonly Dictionary<string, string> Known = new Dictionary<string, string> {
            {"BTC","Bitcoin"},{"ETH","Ethereum"},{"SOL","Solana"},{"XRP","XRP"},{"DOGE","Dogecoin"},{"ADA","Cardano"},{"LTC","Litecoin"},
            {"LINK","Chainlink"},{"DOT","Polkadot"},{"AVAX","Avalanche"},{"TRX","Tron"},{"BNB","BNB"},{"SUI","Sui"},{"TON","Toncoin"},{"XMR","Monero"},
            {"BCH","Bitcoin Cash"},{"XLM","Stellar"},{"UNI","Uniswap"},{"AAVE","Aave"},{"PEPE","Pepe"},{"SHIB","Shiba Inu"},{"HYPE","Hyperliquid"},
            {"PAXG","Gold"},{"XAUT","Gold (Tether)"},{"USDT","Tether"},{"USDC","USD Coin"},
            {"EUR","Euro"},{"GBP","Pound"},{"USD","Dollar"},{"JPY","Yen"},{"CHF","Franc"},{"CAD","Canadian dollar"},{"AUD","Aussie dollar"},{"AED","Dirham"},
            {"SPYx","S&P 500 fund"},{"QQQx","Nasdaq 100 fund"},{"NVDAx","Nvidia"},{"TSLAx","Tesla"},{"AAPLx","Apple"},{"AMZNx","Amazon"},{"MSFTx","Microsoft"},{"GOOGLx","Alphabet"},
            {"METAx","Meta"},{"AMDx","AMD"},{"COINx","Coinbase"},{"MSTRx","Strategy"},{"GLDx","Gold fund"},{"SLVx","Silver fund"}};
        static readonly HashSet<string> Fiat = new HashSet<string> { "EUR", "GBP", "USD", "JPY", "CHF", "CAD", "AUD", "AED" };

        /// Kraken's stock tokens end in a small x: they follow a share's price but are not the share.
        public static bool IsStock(string symbol) { string b = symbol.Split('/')[0]; return b.Length > 1 && b.EndsWith("x", StringComparison.Ordinal); }
        public static bool IsForex(string symbol) { return symbol.Split('/').All(Fiat.Contains); }
        public static void Apply(Market m)
        {
            string[] p = m.Symbol.Split('/');
            string b = Known.ContainsKey(p[0]) ? Known[p[0]] : p[0];
            if (Fiat.Contains(p[0]) && p.Length > 1 && Known.ContainsKey(p[1])) { m.Name = m.Symbol; m.Sub = (p[0] == "AUD" && p[1] == "CAD" ? "Aussie" : b) + " to " + (p[1] == "CAD" ? "Canadian dollar" : Known[p[1]].ToLowerInvariant()); }
            else if (IsStock(m.Symbol)) { m.Name = b == p[0] ? b.TrimEnd('x') : b; m.Sub = m.Symbol + " token"; }
            else if (p[0] == "PAXG" || p[0] == "XAUT") { m.Name = b; m.Sub = m.Symbol + " token, 1 oz"; }
            else { m.Name = b; m.Sub = m.Symbol; }
        }
        public static string Of(string symbol) { var m = new Market { Symbol = symbol }; Apply(m); return m.Name; }
    }

    class Settings
    {
        public static string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tapelight");
        static string FilePath { get { return Path.Combine(Dir, "settings.json"); } }
        public List<Market> Markets = new List<Market>();
        public bool OnTop = true, Sound = true, NewsAlerts = true, Compact, Toured;
        public string Platform = Platforms.All[0];
        public double Left = double.NaN, Top = double.NaN, Height = 640;

        static Market Make(string sym, string rest, int dec) { var m = new Market { Symbol = sym, Rest = rest, Decimals = dec }; Names.Apply(m); return m; }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                var d = Json.Obj(Json.Parse(File.ReadAllText(FilePath)));
                foreach (object o in Json.Arr(Json.Get(d, "markets")))
                {
                    var md = Json.Obj(o);
                    var m = Make((string)md["symbol"], (string)md["rest"], (int)Json.Num(md["decimals"], 2));
                    foreach (object a in Json.Arr(Json.Get(md, "alerts"))) m.Alerts.Add(Json.Num(a, 0));
                    s.Markets.Add(m);
                }
                s.Toured = true.Equals(Json.Get(d, "toured")); string pf = Json.Get(d, "platform") as string; if (Array.IndexOf(Platforms.All, pf) >= 0) s.Platform = pf;
                // A desk from before the tutorial existed also gets the markets added since.
                if (Json.Get(d, "toured") == null) foreach (PairInfo p in Popular.Start) if (s.Markets.All(m => m.Symbol != p.Symbol)) s.Markets.Add(Popular.Make(p));
                s.OnTop = !false.Equals(Json.Get(d, "onTop")); s.Sound = !false.Equals(Json.Get(d, "sound"));
                s.NewsAlerts = !false.Equals(Json.Get(d, "newsAlerts")); s.Compact = true.Equals(Json.Get(d, "compact"));
                s.Left = Json.Num(Json.Get(d, "left"), double.NaN); s.Top = Json.Num(Json.Get(d, "top"), double.NaN);
                s.Height = Json.Num(Json.Get(d, "height"), 640);
                return s;
            }
            catch (IOException) { }
            catch (Exception ex) { Log.Write("Settings unreadable, using defaults", ex); try { File.Copy(FilePath, FilePath + ".bad", true); } catch (IOException) { } }
            s = new Settings();
            foreach (PairInfo p in Popular.Start) s.Markets.Add(Popular.Make(p));
            return s;
        }

        static string N(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? "null" : v.ToString("R", CultureInfo.InvariantCulture); }

        public void Save()
        {
            var b = new StringBuilder("{\"markets\":[");
            for (int i = 0; i < Markets.Count; i++)
            {
                Market m = Markets[i];
                b.Append(i > 0 ? "," : "").Append("{\"symbol\":").Append(Json.Quote(m.Symbol)).Append(",\"rest\":").Append(Json.Quote(m.Rest))
                 .Append(",\"decimals\":").Append(m.Decimals).Append(",\"alerts\":[").Append(string.Join(",", m.Alerts.Select(N))).Append("]}");
            }
            b.Append("],\"platform\":").Append(Json.Quote(Platform)).Append(",\"toured\":").Append(Toured ? "true" : "false").Append(",\"onTop\":").Append(OnTop ? "true" : "false").Append(",\"sound\":").Append(Sound ? "true" : "false")
             .Append(",\"newsAlerts\":").Append(NewsAlerts ? "true" : "false").Append(",\"compact\":").Append(Compact ? "true" : "false")
             .Append(",\"left\":").Append(N(Left)).Append(",\"top\":").Append(N(Top)).Append(",\"height\":").Append(N(Height)).Append("}");
            try
            {
                Directory.CreateDirectory(Dir);
                string tmp = FilePath + ".tmp"; File.WriteAllText(tmp, b.ToString());
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
            }
            catch (Exception ex) { Log.Write("Could not save settings", ex); }
        }
    }

    static class Log
    {
        public static void Write(string what, Exception ex)
        {
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                string f = Path.Combine(Settings.Dir, "log.txt");
                if (File.Exists(f) && new FileInfo(f).Length > 200000) File.Delete(f);
                File.AppendAllText(f, DateTime.Now.ToString("s") + " " + what + ": " + ex.GetType().Name + " " + ex.Message + Environment.NewLine);
            }
            catch (Exception) { }
        }
    }

    /// Live prices, history and pair list from Kraken's public market data.
    class Feed
    {
        const string Rest = "https://api.kraken.com/0/public/";
        readonly object gate = new object();
        List<Market> markets = new List<Market>(), legs = new List<Market>(); readonly HashSet<string> sent = new HashSet<string>();
        CancellationTokenSource stop = new CancellationTokenSource(), session;
        ClientWebSocket socket;
        readonly SemaphoreSlim sending = new SemaphoreSlim(1);
        public volatile bool Live;
        public List<PairInfo> Pairs = new List<PairInfo>();

        public static async Task<string> Http(string url)
        {
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "Tapelight/1.0"; r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            Task<WebResponse> t = r.GetResponseAsync();
            if (await Task.WhenAny(t, Task.Delay(20000)).ConfigureAwait(false) != t)
            {
                r.Abort(); var unused = t.ContinueWith(x => { var ignored = x.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                throw new TimeoutException("No reply from " + r.RequestUri.Host);
            }
            using (WebResponse w = await t.ConfigureAwait(false))
            using (var sr = new StreamReader(w.GetResponseStream(), Encoding.UTF8)) return await sr.ReadToEndAsync().ConfigureAwait(false);
        }

        /// Follows these markets, plus the hidden dollar pairs that calculated pairs need.
        public void SetMarkets(IEnumerable<Market> m)
        {
            lock (gate)
            {
                var before = markets.Concat(legs).ToList(); List<Market> now = m.ToList();
                foreach (Market x in now)
                {
                    // Already streaming as a hidden leg: Kraken will not send a new first price, so carry it over.
                    Market old = legs.FirstOrDefault(l => l.Symbol == x.Symbol && l != x); if (old == null || !old.HasPrice) continue;
                    x.ChangePct = old.ChangePct; x.High = old.High; x.Low = old.Low; x.Thin = old.Thin; x.Closes = old.Closes; x.Hist = old.Hist; x.Last = old.Last; x.HasPrice = x.Dirty = true;
                }
                markets = now;
                legs = now.Where(x => Cross.Is(x.Symbol)).SelectMany(x => Cross.Legs(x.Symbol)).Distinct().Where(l => now.All(x => x.Symbol != l))
                    .Select(l => before.FirstOrDefault(x => x.Symbol == l) ?? Popular.Make(Popular.All.First(p => p.Symbol == l))).ToList();
            }
            Task.Run((Func<Task>)Sync);
        }
        /// Everything Kraken streams to us.
        List<Market> Snapshot() { lock (gate) return markets.Where(m => !Cross.Is(m.Symbol)).Concat(legs).ToList(); }
        void Crosses(Action<Market, Market, Market> with)
        {
            List<Market> all; lock (gate) all = markets.Concat(legs).ToList();
            foreach (Market m in all.Where(x => Cross.Is(x.Symbol)))
            {
                string[] l = Cross.Legs(m.Symbol); Market a = all.FirstOrDefault(x => x.Symbol == l[0]), b = all.FirstOrDefault(x => x.Symbol == l[1]);
                if (a != null && b != null) with(m, a, b);
            }
        }
        /// Brings the live subscriptions in line with the markets we follow.
        async Task Sync()
        {
            List<string> want = Snapshot().Select(m => m.Symbol).Distinct().ToList(), add, drop; ClientWebSocket ws = socket;
            lock (sent) { if (ws == null || ws.State != WebSocketState.Open) return; add = want.Except(sent).ToList(); drop = sent.Except(want).ToList(); sent.Clear(); sent.UnionWith(want); }
            await Send("unsubscribe", drop).ConfigureAwait(false); await Send("subscribe", add).ConfigureAwait(false);
        }

        public void Start() { Task.Run((Func<Task>)Run); Task.Run((Func<Task>)HistoryLoop); }
        public void Stop() { stop.Cancel(); }

        /// Called after the PC wakes from sleep.
        public void Reconnect() { CancellationTokenSource s = session; if (s != null) try { s.Cancel(); } catch (ObjectDisposedException) { } }

        async Task Run()
        {
            int wait = 1;
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    using (session = CancellationTokenSource.CreateLinkedTokenSource(stop.Token))
                    using (var ws = new ClientWebSocket())
                    {
                        CancellationToken ct = session.Token;
                        using (var connect = CancellationTokenSource.CreateLinkedTokenSource(ct))
                        {
                            connect.CancelAfter(15000);
                            await ws.ConnectAsync(new Uri("wss://ws.kraken.com/v2"), connect.Token).ConfigureAwait(false);
                        }
                        lock (sent) { sent.Clear(); socket = ws; }
                        await Sync().ConfigureAwait(false);
                        var buf = new ArraySegment<byte>(new byte[16384]); var ms = new MemoryStream();
                        while (ws.State == WebSocketState.Open)
                        {
                            WebSocketReceiveResult r;
                            // Kraken sends a heartbeat every second; silence means the link is dead.
                            using (var quiet = CancellationTokenSource.CreateLinkedTokenSource(ct))
                            {
                                quiet.CancelAfter(20000);
                                r = await ws.ReceiveAsync(buf, quiet.Token).ConfigureAwait(false);
                            }
                            if (r.MessageType == WebSocketMessageType.Close) break;
                            ms.Write(buf.Array, 0, r.Count);
                            if (!r.EndOfMessage) continue;
                            string text = Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length); ms.SetLength(0);
                            if (text.StartsWith("{\"channel\":\"heartbeat\"", StringComparison.Ordinal)) continue;
                            if (Handle(text)) { Live = true; wait = 1; }
                        }
                    }
                }
                catch (Exception ex) { if (!(ex is OperationCanceledException)) Log.Write("Price feed", ex); }
                socket = null; Live = false;
                if (stop.IsCancellationRequested) return;
                await Task.Delay(wait * 1000).ConfigureAwait(false);
                wait = Math.Min(wait * 2, 30);
            }
        }

        bool Handle(string text)
        {
            var d = Json.Obj(Json.Parse(text));
            if (!"ticker".Equals(Json.Get(d, "channel"))) return false;
            List<Market> ms = Snapshot();
            foreach (object o in Json.Arr(Json.Get(d, "data")) ?? new List<object>())
            {
                var t = Json.Obj(o); string sym = Json.Get(t, "symbol") as string;
                foreach (Market m in ms)
                    if (m.Symbol == sym)
                    {
                        double last = Json.Num(Json.Get(t, "last"), 0);
                        if (last <= 0) continue;
                        m.ChangePct = Json.Num(Json.Get(t, "change_pct"), 0);
                        m.High = Json.Num(Json.Get(t, "high"), last); m.Low = Json.Num(Json.Get(t, "low"), last);
                        double bid = Json.Num(Json.Get(t, "bid"), 0), ask = Json.Num(Json.Get(t, "ask"), 0);
                        m.Thin = bid <= 0 || ask <= 0 || (ask - bid) / ask > (Names.IsForex(sym) ? 0.002 : 0.01);
                        m.Last = last; m.HasPrice = true; m.Dirty = true;
                    }
            }
            Crosses((m, a, b) => Cross.Price(m, a, b));
            return true;
        }

        async Task Send(string method, IEnumerable<string> symbols)
        {
            ClientWebSocket ws = socket; string list = string.Join(",", symbols.Select(Json.Quote));
            if (ws == null || ws.State != WebSocketState.Open || list == "") return;
            byte[] b = Encoding.UTF8.GetBytes("{\"method\":\"" + method + "\",\"params\":{\"channel\":\"ticker\",\"symbol\":[" + list + "]}}");
            await sending.WaitAsync().ConfigureAwait(false);
            try { await ws.SendAsync(new ArraySegment<byte>(b), WebSocketMessageType.Text, true, CancellationToken.None).ConfigureAwait(false); }
            catch (Exception ex) { Log.Write("Subscribe", ex); }
            finally { sending.Release(); }
        }

        public void Added(Market m) { Task.Run(async () => { foreach (Market x in Snapshot().Where(x => x == m || (Cross.Is(m.Symbol) && x.Hist == null))) await History(x); Crosses(Cross.History); }); }

        async Task HistoryLoop()
        {
            while (!stop.IsCancellationRequested)
            {
                bool missing = false;
                foreach (Market m in Snapshot())
                {
                    if (!await History(m).ConfigureAwait(false)) missing = true;
                    Crosses(Cross.History);
                    await Task.Delay(400).ConfigureAwait(false);   // stay well inside the public rate limit
                }
                await Task.Delay(missing ? 20000 : 300000).ConfigureAwait(false);
            }
        }

        async Task<bool> History(Market m)
        {
            try
            {
                var d = Json.Obj(Json.Parse(await Http(Rest + "OHLC?interval=15&pair=" + Uri.EscapeDataString(m.Rest) + (Names.IsStock(m.Symbol) ? "&asset_class=tokenized_asset" : "")).ConfigureAwait(false)));
                foreach (var kv in Json.Obj(Json.Get(d, "result")) ?? new Dictionary<string, object>())
                {
                    var rows = Json.Arr(kv.Value); if (rows == null) continue;
                    m.Hist = rows.Skip(Math.Max(0, rows.Count - 96)).Select(x => new KeyValuePair<long, double>((long)Json.Num(Json.Arr(x)[0], 0), Json.Num(Json.Arr(x)[4], 0))).Where(v => v.Value > 0).ToArray();
                    m.Closes = m.Hist.Select(v => v.Value).ToList();
                    m.Dirty = true; return true;
                }
            }
            catch (Exception ex) { Log.Write("History " + m.Symbol, ex); }
            return false;
        }

        public async Task LoadPairs()
        {
            if (Pairs.Count > 0) return;
            Task<string> main = Http(Rest + "AssetPairs"), stocks = Http(Rest + "AssetPairs?aclass_base=tokenized_asset"); var list = new List<PairInfo>();
            foreach (string text in new[] { await main.ConfigureAwait(false), await stocks.ConfigureAwait(false) })
                foreach (var kv in Json.Obj(Json.Obj(Json.Parse(text))["result"]))
                {
                    var p = Json.Obj(kv.Value); string ws = Json.Get(p, "wsname") as string;
                    if (ws == null || !"online".Equals(Json.Get(p, "status")) || ws.EndsWith("SPV/USD", StringComparison.Ordinal)) continue;
                    string[] s = ws.Split('/');
                    for (int i = 0; i < s.Length; i++) if (s[i] == "XBT") s[i] = "BTC"; else if (s[i] == "XDG") s[i] = "DOGE";
                    string sym = string.Join("/", s); if (!Cross.Is(sym)) list.Add(new PairInfo { Symbol = sym, Rest = (string)p["altname"], Decimals = (int)Json.Num(p["pair_decimals"], 2) });
                }
            list.AddRange(Popular.All.Where(p => Cross.Is(p.Symbol)));
            Pairs = list;
        }
    }
}
