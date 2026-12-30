// Checks calculated pairs, names and platform links.
using System; using System.Collections.Generic; using System.Linq;
namespace Tapelight { static class PlatformTest {
  static int fail; static void Eq(object a, object b, string n) { bool ok = Equals(a, b); Console.WriteLine((ok ? "PASS " : "FAIL ") + n + (ok ? "" : ": " + a + " not " + b)); if (!ok) fail++; }
  static Market M(string s, double last, double pct, int dec, params double[] h) { return new Market { Symbol = s, Last = last, ChangePct = pct, HasPrice = true, Decimals = dec, Hist = h.Select((v, i) => new KeyValuePair<long, double>(i * 900, v)).ToArray() }; }
  static int Main() {
    Func<string, string, string> L = Platforms.Link;
    Eq(L("TradingView", "AUD/CAD"), "https://www.tradingview.com/chart/?symbol=OANDA%3AAUDCAD", "TradingView currency"); Eq(L("TradingView", "PAXG/USD"), "https://www.tradingview.com/chart/?symbol=OANDA%3AXAUUSD", "TradingView gold");
    Eq(L("TradingView", "SOL/USD"), "https://www.tradingview.com/chart/?symbol=KRAKEN%3ASOLUSD", "TradingView crypto"); Eq(L("TradingView", "TSLAx/USD"), "https://www.tradingview.com/chart/?symbol=TSLA", "TradingView stock");
    Eq(L("Binance", "BTC/USD"), "https://www.binance.com/en/trade/BTC_USDT", "Binance crypto"); Eq(Platforms.For("Binance", "EUR/USD"), "TradingView", "Binance has no currencies: falls back"); Eq(Platforms.For("Kraken Pro", "AUD/CAD"), "TradingView", "Kraken has no AUD/CAD: falls back");
    Eq(L("Kraken Pro", "GBP/USD"), "https://pro.kraken.com/app/trade/gbp-usd", "Kraken Pro currency"); Eq(L("Yahoo Finance", "BRK.Bx/USD"), "https://finance.yahoo.com/quote/BRK-B", "Yahoo share class"); Eq(Platforms.For("MetaTrader 5", "EUR/USD"), "MetaTrader 5", "MetaTrader");
    foreach (string p in Platforms.All) foreach (PairInfo i in Popular.All) { string f = Platforms.For(p, i.Symbol); if (f != "MetaTrader 5" && L(f, i.Symbol) == null) Eq(f, "a link", p + " " + i.Symbol); }
    foreach (string c in Cross.All) Eq(Cross.Legs(c).All(x => Popular.All.Any(p => p.Symbol == x)), true, c + " has both legs");
    Market a = M("AUD/USD", 0.65, -1, 5, 0.66, 0.655, 0.65), b = M("USD/CAD", 1.44, 2, 5, 1.40, 1.42), m = new Market { Symbol = "AUD/CAD", Decimals = 5 };
    Cross.History(m, a, b); Eq(string.Join(" ", m.Closes.Select(x => x.ToString("F4"))), "0.9240 0.9301 0.9230", "history lines up when a leg skips a quarter hour"); Eq(Cross.Price(m, a, b), true, "price"); Eq(m.Last, 0.936, "0.65 x 1.44"); Eq(Math.Round(m.ChangePct, 4), Math.Round((0.99 * 1.02 - 1) * 100, 4), "24-hour change"); Eq(m.High, 0.936, "high includes the price now");
    Market gc = new Market { Symbol = "GBP/CHF", Decimals = 5 }, g = M("GBP/USD", 1.25, 0, 5), ch = M("USD/CHF", 0.88, 0, 5), cc = new Market { Symbol = "CAD/CHF", Decimals = 5 }; Cross.Price(gc, g, ch); Eq(gc.Last, 1.1, "GBP/CHF"); Cross.Price(cc, b, ch); Eq(cc.Last, Math.Round(0.88 / 1.44, 5), "CAD/CHF");
    Eq(Cross.Price(new Market { Symbol = "AUD/CAD" }, new Market { Symbol = "AUD/USD" }, b), false, "no price until both legs have one"); Eq(Names.Of("TSLAx/USD"), "Tesla", "stock name"); Eq(Names.Of("ARMx/USD"), "ARM", "other stock name"); Eq(Names.IsStock("BTC/USD") || Names.IsStock("TRX/USD"), false, "crypto is not a stock");
    Console.WriteLine(fail + " failed"); return fail; } } }
