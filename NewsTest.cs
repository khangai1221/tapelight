// Checks the calendar readers against saved copies of the real agency files: NewsTest.exe <folder>
using System; using System.Collections.Generic; using System.IO; using System.Linq;
namespace Tapelight { static class NewsTest {
  static int fail; static void Ok(string n, bool c) { Console.WriteLine((c ? "PASS " : "FAIL ") + n); if (!c) fail++; }
  static bool Throws(Action a) { try { a(); return false; } catch (Exception) { return true; } }
  static int Main(string[] a) {
    Func<string, string> R = f => File.ReadAllText(Path.Combine(a[0], f)); var et = TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
    Func<NewsEvent, string> E = e => TimeZoneInfo.ConvertTime(e.Local, et).ToString("yyyy-MM-dd HH:mm");
    List<NewsEvent> fed = News.ReadFed(R("fed.json")), bea = News.ReadBea(R("bea.ics")), cen = News.ReadCensus(R("census.html")), bi = News.BuiltIn();
    Ok("built-in count is 12+12+12+12+4 Labor and 7x2 Fed", bi.Count == 66);
    Ok("no built-in date falls on a weekend", bi.All(e => { var d = TimeZoneInfo.ConvertTime(e.Local, et).DayOfWeek; return d != DayOfWeek.Saturday && d != DayOfWeek.Sunday; }));
    Ok("October strategy meeting is not a decision", !bi.Any(e => e.Title == "Fed rate decision" && E(e).StartsWith("2027-10")));
    Ok("winter: jobs report 8 Jan is 13:30 UTC", bi.Any(e => e.Title == "US jobs report" && e.Local.ToUniversalTime() == new DateTime(2027, 1, 8, 13, 30, 0)));
    Ok("summer: CPI 14 Jul is 12:30 UTC", bi.Any(e => e.Title.Contains("CPI") && e.Local.ToUniversalTime() == new DateTime(2027, 7, 14, 12, 30, 0)));
    Ok("Fed: minutes 30 Dec 2026 14:00 ET", fed.Any(e => e.Title == "Fed meeting minutes" && E(e) == "2026-12-30 14:00"));
    Ok("Fed: industrial production 16 Dec 2027 09:15 ET", fed.Any(e => e.Title == "Industrial production" && E(e) == "2027-12-16 09:15"));
    Ok("BEA: first GDP 28 Jan 08:30 ET, high", bea.Any(e => e.Title == "US GDP, first estimate" && E(e) == "2027-01-28 08:30" && e.Impact == "High"));
    Ok("BEA: 12 months of PCE in 2027: " + bea.Count(e => e.Title.StartsWith("PCE") && e.Local.Year == 2027), bea.Count(e => e.Title.StartsWith("PCE") && e.Local.Year == 2027) >= 11);
    Ok("Census: retail sales 15 Jan 08:30 ET", cen.Any(e => e.Title == "US retail sales" && E(e) == "2027-01-15 08:30"));
    Ok("Census: durable goods 27 Jan", cen.Any(e => e.Title == "Durable goods orders" && E(e) == "2027-01-27 08:30"));
    var d0 = bi.First(e => e.Title == "Fed rate decision"); var moved = new NewsEvent { Title = d0.Title, Impact = "High", Local = d0.Local.AddDays(2) };
    var m = News.Merge(new[] { moved }, bi).Where(e => e.Title == d0.Title).ToList(); Ok("a moved Fed meeting replaces the built-in date", m.Count == 7 && m.Contains(moved) && !m.Contains(d0));
    Ok("blocked or changed pages are rejected", Throws(() => News.ReadFed("<html>denied</html>")) && Throws(() => News.ReadBea("<html>")) && Throws(() => News.ReadCensus("<html>")) && Throws(() => News.ReadFed("{\"events\":[]}")));
    var future = cen.Where(e => e.Local > DateTime.Now.AddDays(-7)).ToList(); var back = News.Unpack(News.Pack(cen).ToArray(), "x"); Ok("saved copy reads back the same (" + back.Count + ")", back.Count == future.Count && back.Zip(future, (x, y) => x.Title == y.Title && x.Local == y.Local && x.Impact == y.Impact).All(x => x));
    foreach (var e in News.Merge(fed.Concat(bea).Concat(cen), bi).Where(e => e.Local > new DateTime(2026, 12, 31) && e.Local < new DateTime(2027, 1, 30)).OrderBy(e => e.Local)) Console.WriteLine("  " + E(e) + " ET  " + e.Impact.PadRight(7) + e.Title);
    Console.WriteLine(fail + " failed"); return fail; } } }
