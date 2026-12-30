using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Tapelight
{
    /// Scheduled US releases, taken only from the agencies that publish them. No forecasts, no other countries.
    class News
    {
        public volatile List<NewsEvent> Events = new List<NewsEvent>();
        /// Agencies whose calendar could not be loaded and has no saved copy.
        public volatile string Missing = "";
        /// The Labor Department asks programs not to download its calendar, so its published dates are built in through this day.
        public static readonly DateTime BuiltInThrough = new DateTime(2027, 12, 15);

        const string High = "High", Medium = "Medium", Labor = "Labor Department", Fed = "Federal Reserve", Bea = "Economic Analysis", Census = "Census Bureau";
        static readonly TimeZoneInfo Eastern = TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
        static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

        // bls.gov/schedule/news_release, read 31 December 2026.
        static readonly string[][] LaborDates = {
            new[] { "US jobs report", High, "08:30", "2027-01-08 2027-02-05 2027-03-05 2027-04-02 2027-05-07 2027-06-04 2027-07-02 2027-08-06 2027-09-03 2027-10-08 2027-11-05 2027-12-03" },
            new[] { "Consumer inflation (CPI)", High, "08:30", "2027-01-13 2027-02-11 2027-03-10 2027-04-13 2027-05-12 2027-06-10 2027-07-14 2027-08-11 2027-09-14 2027-10-14 2027-11-10 2027-12-10" },
            new[] { "Producer prices (PPI)", Medium, "08:30", "2027-01-14 2027-02-12 2027-03-12 2027-04-14 2027-05-13 2027-06-11 2027-07-15 2027-08-10 2027-09-10 2027-10-15 2027-11-12 2027-12-15" },
            new[] { "Job openings (JOLTS)", Medium, "10:00", "2027-01-05 2027-02-02 2027-03-09 2027-03-30 2027-05-04 2027-06-02 2027-06-29 2027-08-03 2027-08-31 2027-10-05 2027-11-02 2027-12-01" },
            new[] { "Employment cost index", Medium, "08:30", "2027-01-29 2027-04-30 2027-07-30 2027-10-29" } };
        // federalreserve.gov/monetarypolicy/fomccalendars.htm, updated 9 December 2026. The October strategy meeting is left out.
        const string FedDecisions = "2027-01-27 2027-03-17 2027-04-28 2027-06-09 2027-07-28 2027-09-15 2027-11-17";

        static NewsEvent Make(string title, string impact, string source, DateTime eastern)
        {
            DateTime utc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(eastern, DateTimeKind.Unspecified), Eastern);
            return new NewsEvent { Title = title, Impact = impact, Source = source, Local = utc.ToLocalTime() };
        }

        public static List<NewsEvent> BuiltIn()
        {
            var l = new List<NewsEvent>();
            foreach (string[] r in LaborDates)
                foreach (string d in r[3].Split(' ')) l.Add(Make(r[0], r[1], Labor, DateTime.ParseExact(d + " " + r[2], "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)));
            foreach (string d in FedDecisions.Split(' '))
            {
                DateTime t = DateTime.ParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                l.Add(Make("Fed rate decision", High, Fed, t.AddHours(14))); l.Add(Make("Fed press conference", High, Fed, t.AddHours(14.5)));
            }
            return l;
        }

        public static List<NewsEvent> ReadFed(string json)
        {
            var l = new List<NewsEvent>();
            foreach (object o in Json.Arr(Json.Get(Json.Obj(Json.Parse(json.TrimStart('\uFEFF'))), "events")))
            {
                var d = Json.Obj(o); string type = Json.Get(d, "type") as string, t = Json.Get(d, "title") as string ?? "", name = null, impact = High;
                if (type == "FOMC" && t.StartsWith("FOMC Minutes")) name = "Fed meeting minutes";
                else if (type == "FOMC" && t.StartsWith("FOMC Press")) name = "Fed press conference";
                else if (type == "FOMC" && t.StartsWith("FOMC Meeting")) name = "Fed rate decision";
                else if (type == "Beige") { name = "Fed Beige Book"; impact = Medium; }
                else if (type == "Stat" && t.StartsWith("G.17")) { name = "Industrial production"; impact = Medium; }
                if (name == null) continue;
                string clock = (Json.Get(d, "time") as string ?? "").Replace(".", "").ToUpperInvariant().Trim();
                foreach (string day in (Json.Get(d, "days") as string ?? "").Split(','))
                {
                    DateTime when;
                    if (DateTime.TryParseExact(Json.Get(d, "month") + "-" + day.Trim() + " " + clock, "yyyy-MM-d h:mm tt", Us, DateTimeStyles.None, out when)) l.Add(Make(name, impact, Fed, when));
                }
            }
            return Some(l, Fed);
        }

        public static List<NewsEvent> ReadBea(string ics)
        {
            var l = new List<NewsEvent>();
            foreach (string e in Regex.Replace(ics, "\r?\n[ \t]", "").Split(new[] { "BEGIN:VEVENT" }, StringSplitOptions.None).Skip(1))
            {
                Match s = Regex.Match(e, @"SUMMARY:([^\r\n]*)"), t = Regex.Match(e, @"DTSTART[^:\r\n]*:(\d{8}T\d{6})Z"); if (!s.Success || !t.Success) continue;
                string n = s.Groups[1].Value, name = null, impact = High;
                if (n.StartsWith("GDP (") || n.StartsWith("Gross Domestic Product\\,") || n.StartsWith("Gross Domestic Product (")) { bool first = n.Contains("Advance") || n.Contains("Initial"); name = first ? "US GDP, first estimate" : "US GDP, revised"; impact = first ? High : Medium; }
                else if (n.StartsWith("Personal Income and Outlays")) name = "PCE inflation and spending";
                else if (n.StartsWith("U.S. International Trade in Goods and Services")) { name = "US trade balance"; impact = Medium; }
                if (name == null) continue;
                DateTime utc = DateTime.ParseExact(t.Groups[1].Value, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
                l.Add(new NewsEvent { Title = name, Impact = impact, Source = Bea, Local = utc.ToLocalTime() });
            }
            return Some(l, Bea);
        }

        public static List<NewsEvent> ReadCensus(string html)
        {
            var l = new List<NewsEvent>();
            foreach (Match row in Regex.Matches(html, "<tr.*?</tr>", RegexOptions.Singleline))
            {
                Match t = Regex.Match(row.Value, "sorttable_customkey=\"(\\d{12})\""), c = Regex.Match(row.Value, "<td[^>]*>(.*?)</td>", RegexOptions.Singleline); if (!t.Success || !c.Success) continue;
                string n = WebUtility.HtmlDecode(Regex.Replace(c.Groups[1].Value, "<[^>]+>", "")).Trim(), name = null, impact = Medium; DateTime when;
                if (n.StartsWith("Advance Monthly Sales for Retail")) { name = "US retail sales"; impact = High; }
                else if (n.StartsWith("Advance Report on Durable Goods")) name = "Durable goods orders";
                else if (n.StartsWith("New Residential Construction")) name = "Housing starts";
                else if (n.StartsWith("New Residential Sales")) name = "New home sales";
                if (name != null && DateTime.TryParseExact(t.Groups[1].Value, "yyyyMMddHHmm", CultureInfo.InvariantCulture, DateTimeStyles.None, out when)) l.Add(Make(name, impact, Census, when));
            }
            return Some(l, Census);
        }

        // A page that suddenly yields nothing has changed its layout: keep the saved copy instead of showing an empty calendar.
        static List<NewsEvent> Some(List<NewsEvent> l, string who) { if (l.Count == 0) throw new FormatException("No releases found in the " + who + " calendar"); return l; }

        // Saved copies hold only the releases Tapelight shows, not the agencies' whole files.
        public static IEnumerable<string> Pack(List<NewsEvent> l) { return l.Where(e => e.Local > DateTime.Now.AddDays(-7)).Select(e => e.Local.ToUniversalTime().ToString("s", CultureInfo.InvariantCulture) + "|" + e.Impact + "|" + e.Title); }
        public static List<NewsEvent> Unpack(string[] lines, string source)
        {
            return Some(lines.Select(x => x.Split('|')).Where(p => p.Length == 3).Select(p => new NewsEvent { Impact = p[1], Title = p[2], Source = source,
                Local = DateTime.ParseExact(p[0], "s", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal).ToLocalTime() }).ToList(), source);
        }

        class Agency { public string Name, File, Url; public Func<string, List<NewsEvent>> Read; public List<NewsEvent> Events; public DateTime Next = DateTime.MinValue; }
        readonly Agency[] agencies = {
            new Agency { Name = Fed, File = "news-fed.txt", Url = "https://www.federalreserve.gov/json/calendar.json", Read = ReadFed },
            new Agency { Name = Bea, File = "news-bea.txt", Url = "https://www.bea.gov/news/schedule/ics/online-calendar-subscription.ics", Read = ReadBea },
            new Agency { Name = Census, File = "news-census.txt", Url = "https://www.census.gov/economic-indicators/calendar-listview.html", Read = ReadCensus } };

        /// An agency's live date replaces a built-in one for the same release, even when it has moved by up to ten days.
        public static List<NewsEvent> Merge(IEnumerable<NewsEvent> live, IEnumerable<NewsEvent> builtIn)
        {
            List<NewsEvent> l = live.ToList();
            return l.Concat(builtIn.Where(b => !l.Any(x => x.Title == b.Title && Math.Abs((x.Local - b.Local).TotalDays) <= 10))).ToList();
        }

        void Publish()
        {
            DateTime from = DateTime.Now.AddDays(-2); List<NewsEvent> old = Events;
            List<NewsEvent> n = Merge(agencies.Where(a => a.Events != null).SelectMany(a => a.Events), BuiltIn()).Where(e => e.Local > from)
                .GroupBy(e => e.Title + e.Local.ToString("yyyyMMdd")).Select(g => g.First()).OrderBy(e => e.Local).ThenBy(e => e.Impact == High ? 0 : 1).ToList();
            foreach (NewsEvent e in n) e.Notified = old.Any(x => x.Notified && x.Title == e.Title && x.Local == e.Local);
            Events = n; Missing = string.Join(", ", agencies.Where(a => a.Events == null && a.Next > DateTime.MinValue).Select(a => a.Name));
        }

        public async Task Loop()
        {
            foreach (Agency a in agencies)
                try
                {
                    string f = Path.Combine(Settings.Dir, a.File); if (!File.Exists(f)) continue;
                    a.Events = Unpack(File.ReadAllLines(f), a.Name); a.Next = File.GetLastWriteTimeUtc(f).AddHours(12);
                }
                catch (Exception ex) { Log.Write("Saved calendar, " + a.Name, ex); a.Events = null; }
            Publish();
            while (true)
            {
                bool fetched = false;
                foreach (Agency a in agencies.Where(x => x.Next <= DateTime.UtcNow).ToList())
                    try
                    {
                        string s = await Feed.Http(a.Url).ConfigureAwait(false); a.Events = a.Read(s); a.Next = DateTime.UtcNow.AddHours(12);
                        Directory.CreateDirectory(Settings.Dir); File.WriteAllLines(Path.Combine(Settings.Dir, a.File), Pack(a.Events)); fetched = true;
                    }
                    catch (Exception ex) { Log.Write("Calendar, " + a.Name, ex); a.Next = DateTime.UtcNow.AddMinutes(15); }
                Publish();
                if (fetched)
                {
                    // The agencies' files are up to 600 KB and are read twice a day: hand that memory back.
                    GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce; GC.Collect();
                }
                await Task.Delay(60000).ConfigureAwait(false);
            }
        }
    }
}
