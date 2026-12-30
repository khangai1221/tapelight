using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Tapelight
{
    /// The markets offered first, in the order people see them.
    static class Popular
    {
        static readonly string[] Rows = {
            "BTC/USD XBTUSD 1", "ETH/USD ETHUSD 2", "PAXG/USD PAXGUSD 2", "EUR/USD EURUSD 5", "GBP/USD GBPUSD 5", "AUD/USD AUDUSD 5", "USD/CAD USDCAD 5", "AUD/CAD - 5",
            "SPYx/USD SPYxUSD 2", "NVDAx/USD NVDAxUSD 2", "USD/CHF USDCHF 5", "EUR/GBP EURGBP 5", "GBP/CAD - 5", "GBP/AUD - 5", "EUR/AUD - 5", "EUR/CAD - 5", "EUR/CHF EURCHF 5",
            "AUD/CHF - 5", "GBP/CHF - 5", "CAD/CHF - 5", "SOL/USD SOLUSD 2", "XRP/USD XRPUSD 5", "DOGE/USD XDGUSD 7", "QQQx/USD QQQxUSD 2", "TSLAx/USD TSLAxUSD 2", "AAPLx/USD AAPLxUSD 2" };
        public static readonly List<PairInfo> All = Rows.Select(r => r.Split(' ')).Select(p => new PairInfo { Symbol = p[0], Rest = p[1] == "-" ? "" : p[1], Decimals = int.Parse(p[2]) }).ToList();
        /// What a new desk starts with.
        public static IEnumerable<PairInfo> Start { get { return All.Take(10); } }
        public static Market Make(PairInfo p) { var m = new Market { Symbol = p.Symbol, Rest = p.Rest, Decimals = p.Decimals }; Names.Apply(m); return m; }
    }

    /// Currency pairs with no busy market of their own on Kraken, worked out from two dollar pairs that are busy.
    static class Cross
    {
        public static readonly string[] All = { "AUD/CAD", "GBP/CAD", "GBP/AUD", "EUR/AUD", "EUR/CAD", "AUD/CHF", "GBP/CHF", "CAD/CHF" };
        public static bool Is(string symbol) { return Array.IndexOf(All, symbol) >= 0; }
        static bool Flipped(string leg) { return leg.StartsWith("USD/"); }
        public static string[] Legs(string symbol) { return symbol.Split('/').Select(c => c == "CAD" || c == "CHF" ? "USD/" + c : c + "/USD").ToArray(); }

        /// Price and 24-hour change from the two legs. False until both have prices.
        public static bool Price(Market m, Market a, Market b)
        {
            if (!a.HasPrice || !b.HasPrice) return false;
            bool fa = Flipped(a.Symbol), fb = Flipped(b.Symbol); double ca = 1 + a.ChangePct / 100, cb = 1 + b.ChangePct / 100;
            double last = Math.Round((fa ? 1 / a.Last : a.Last) / (fb ? 1 / b.Last : b.Last), m.Decimals);
            m.ChangePct = ((fa ? 1 / ca : ca) / (fb ? 1 / cb : cb) - 1) * 100; m.Thin = a.Thin || b.Thin;
            m.High = m.Closes.Count > 0 ? Math.Max(last, m.Closes.Max()) : last; m.Low = m.Closes.Count > 0 ? Math.Min(last, m.Closes.Min()) : last;
            if (!m.HasPrice || last != m.Last) { m.Last = last; m.HasPrice = true; m.Dirty = true; }
            return true;
        }

        /// 15-minute history: matched by time, because a quiet leg can skip a quarter of an hour.
        public static void History(Market m, Market a, Market b)
        {
            KeyValuePair<long, double>[] x = a.Hist, y = b.Hist; if (x == null || y == null || x.Length == 0 || y.Length == 0) return;
            bool fa = Flipped(a.Symbol), fb = Flipped(b.Symbol); var o = new List<double>(); int j = -1;
            foreach (var p in x)
            {
                while (j + 1 < y.Length && y[j + 1].Key <= p.Key) j++;
                if (j >= 0) o.Add(Math.Round((fa ? 1 / p.Value : p.Value) / (fb ? 1 / y[j].Value : y[j].Value), m.Decimals));
            }
            if (o.Count > 1) { m.Closes = o; m.Dirty = true; }
        }
    }

    /// Where "Open in ..." takes a market. Only the symbol goes into the link.
    static class Platforms
    {
        public static readonly string[] All = { "TradingView", "MetaTrader 5", "Binance", "Kraken Pro", "Yahoo Finance" };

        /// The chosen platform, or TradingView when the chosen one does not list this market.
        public static string For(string platform, string symbol) { return platform == "MetaTrader 5" || Link(platform, symbol) != null ? platform : "TradingView"; }

        public static string Link(string platform, string symbol)
        {
            string[] p = symbol.Split('/'); string b = p[0], q = p[1]; bool gold = b == "PAXG" || b == "XAUT", fx = Names.IsForex(symbol), stock = Names.IsStock(symbol);
            string s = null;
            if (platform == "TradingView") s = "https://www.tradingview.com/chart/?symbol=" + Uri.EscapeDataString(gold && q == "USD" ? "OANDA:XAUUSD" : fx ? "OANDA:" + b + q : stock ? b.TrimEnd('x') : "KRAKEN:" + b + q);
            else if (platform == "Binance" && !fx && !stock && b != "XAUT" && (q == "USD" || q == "USDT")) s = "https://www.binance.com/en/trade/" + Uri.EscapeDataString(b) + "_USDT";
            else if (platform == "Kraken Pro" && !stock && !Cross.Is(symbol)) s = "https://pro.kraken.com/app/trade/" + Uri.EscapeDataString((b + "-" + q).ToLowerInvariant());
            else if (platform == "Yahoo Finance") s = gold && q == "USD" ? "https://finance.yahoo.com/quote/GC=F" : "https://finance.yahoo.com/quote/" + Uri.EscapeDataString(fx ? b + q + "=X" : stock ? b.TrimEnd('x').Replace('.', '-') : b + "-" + q);
            return s;
        }

        /// MetaTrader has no links to a single market, so Tapelight opens the installed program, or its web version.
        public static string MetaTrader()
        {
            foreach (Environment.SpecialFolder f in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
                try { foreach (string d in Directory.GetDirectories(Environment.GetFolderPath(f))) { string e = Path.Combine(d, "terminal64.exe"); if (File.Exists(e)) return e; } }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            return "https://web.metatrader.app/terminal";
        }
    }
}
