using System.Globalization;
using System.Text;

namespace Tools.Core.Toolkit;

/// <summary>Dates, times, time zones and Unix timestamps.</summary>
public static class DateTools
{
    public const string Category = "Date and time";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The current time. Tests replace it.</summary>
    public static Func<DateTimeOffset> Now { get; set; } = () => DateTimeOffset.UtcNow;

    private static readonly string[] DateFormats =
    [
        "yyyy-MM-dd", "yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy/MM/dd", "dd/MM/yyyy", "d/M/yyyy",
        "dd-MM-yyyy", "d MMM yyyy", "d MMMM yyyy", "MMM d, yyyy", "MMMM d, yyyy", "yyyyMMdd",
    ];

    /// <summary>A date as typed: ISO (2026-12-06), day first (06/12/2026), "6 Dec 2026", "today", "tomorrow".</summary>
    public static DateTime Date(string text, string what = "date")
    {
        var t = text.Trim();
        var today = Now().UtcDateTime.Date;
        switch (t.ToLowerInvariant())
        {
            case "" or "today": return today;
            case "tomorrow": return today.AddDays(1);
            case "yesterday": return today.AddDays(-1);
        }
        if (DateTime.TryParseExact(t, DateFormats, Inv, DateTimeStyles.AllowWhiteSpaces, out var exact)) return exact;
        if (DateTime.TryParse(t, Inv, DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AdjustToUniversal, out var any)) return any;
        throw new ToolException($"The {what} \"{text}\" isn't a date I can read. Use 2026-12-31.");
    }

    public static TimeZoneInfo Zone(string id)
    {
        var t = id.Trim();
        if (t.Length == 0 || t.Equals("utc", StringComparison.OrdinalIgnoreCase) || t == "Z") return TimeZoneInfo.Utc;
        if (t.Equals("local", StringComparison.OrdinalIgnoreCase)) return TimeZoneInfo.Local;
        try { return TimeZoneInfo.FindSystemTimeZoneById(t); }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            throw new ToolException($"Unknown time zone \"{id}\". Use names like Asia/Karachi, Europe/London, America/New_York or UTC.");
        }
    }

    /// <summary>Whole years, months and days from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static (int Years, int Months, int Days) Span(DateTime from, DateTime to)
    {
        if (to < from) (from, to) = (to, from);
        var months = (to.Year - from.Year) * 12 + to.Month - from.Month;
        if (from.AddMonths(months) > to) months--;
        var days = (to - from.AddMonths(months)).Days;
        return (months / 12, months % 12, days);
    }

    public static int WorkingDays(DateTime from, DateTime to, ISet<DateTime>? holidays = null)
    {
        if (to < from) (from, to) = (to, from);
        var n = 0;
        for (var d = from.Date; d <= to.Date; d = d.AddDays(1))
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && holidays?.Contains(d) != true) n++;
        return n;
    }

    public static DateTime AddWorkingDays(DateTime date, int days)
    {
        var step = Math.Sign(days);
        var d = date;
        for (var left = Math.Abs(days); left > 0;)
        {
            d = d.AddDays(step);
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) left--;
        }
        return d;
    }

    public static string Relative(DateTimeOffset when, DateTimeOffset reference)
    {
        var diff = when - reference;
        var past = diff < TimeSpan.Zero;
        var s = Math.Abs(diff.TotalSeconds);
        string Unit(double v, string u) { var n = (long)Math.Round(v); return $"{n} {u}{(n == 1 ? "" : "s")}"; }
        var text = s switch
        {
            < 45 => "a few seconds",
            < 2700 => Unit(s / 60, "minute"),
            < 79200 => Unit(s / 3600, "hour"),
            < 2160000 => Unit(s / 86400, "day"),
            < 29808000 => Unit(s / 2629746, "month"),
            _ => Unit(s / 31556952, "year"),
        };
        return past ? $"{text} ago" : $"in {text}";
    }

    private static string Long(DateTime d) => d.ToString("dddd, d MMMM yyyy", Inv);

    public static IEnumerable<ITool> All()
    {
        yield return new GeneratorTool("age-calculator", "Age calculator", Category, a =>
        {
            var born = Date(a.Text("birth"), "birth date");
            var on = Date(a.Text("on"));
            if (on < born) throw new ToolException("The birth date is after the other date.");
            var (y, m, d) = Span(born, on);
            var next = born.AddYears(y + 1);
            if (born.AddYears(y) == on) next = on;
            return Fmt.Report(("Age", $"{y} years, {m} months, {d} days"), ("In months", ((y * 12) + m).ToString(Inv)),
                ("In weeks", Fmt.N((on - born).TotalDays / 7, 1)), ("In days", Fmt.N((on - born).TotalDays, 0)),
                ("Born on a", born.DayOfWeek.ToString()), ("Next birthday", next == on ? "today" : $"{Long(next)} (in {(next - on).Days} days)"));
        }, new ToolParam("birth", "Birth date", ParamType.Text, "1990-05-15"), new ToolParam("on", "Age on (blank = today)"));

        yield return new GeneratorTool("date-difference", "Days between dates", Category, a =>
        {
            DateTime from = Date(a.Text("from"), "start date"), to = Date(a.Text("to"), "end date");
            var (y, m, d) = Span(from, to);
            var total = Math.Abs((to - from).TotalDays);
            return Fmt.Report(("Difference", $"{y} years, {m} months, {d} days"), ("Total days", Fmt.N(total, 2)),
                ("Weeks", $"{(int)(total / 7)} weeks and {Fmt.N(total % 7, 2)} days"), ("Hours", Fmt.N(total * 24, 0)),
                ("Working days (Mon to Fri, both dates counted)", WorkingDays(from, to).ToString(Inv)));
        }, new ToolParam("from", "From", ParamType.Text, "2026-01-01"), new ToolParam("to", "To (blank = today)"));

        yield return new GeneratorTool("add-days", "Add or subtract days", Category, a =>
        {
            var date = Date(a.Text("date"));
            var n = a.Int("amount");
            var result = a.Choice("unit") switch
            {
                "working days" => AddWorkingDays(date, n),
                "weeks" => date.AddDays(7 * n),
                "months" => date.AddMonths(n),
                "years" => date.AddYears(n),
                _ => date.AddDays(n),
            };
            return Fmt.Report(("Result", result.ToString("yyyy-MM-dd", Inv)), ("Day", Long(result)));
        }, new ToolParam("date", "Start date (blank = today)"), new ToolParam("amount", "Add (negative to subtract)", ParamType.Number, "30", Min: -100000, Max: 100000),
           new ToolParam("unit", "Unit", ParamType.Choice, "days", ["days", "working days", "weeks", "months", "years"]));

        yield return new TextTool("working-days", "Working days between dates", Category, (t, a) =>
        {
            DateTime from = Date(a.Text("from"), "start date"), to = Date(a.Text("to"), "end date");
            var holidays = TextTools.SplitLines(t).Where(l => l.Trim().Length > 0).Select(l => Date(l, "holiday")).ToHashSet();
            var all = WorkingDays(from, to);
            var with = WorkingDays(from, to, holidays);
            return Fmt.Report(("Working days", with.ToString(Inv)), ("Weekdays before holidays", all.ToString(Inv)),
                ("Holidays on weekdays", (all - with).ToString(Inv)), ("Calendar days", ((int)Math.Abs((to - from).TotalDays) + 1).ToString(Inv)));
        }, new ToolParam("from", "From", ParamType.Text, "2026-12-01"), new ToolParam("to", "To", ParamType.Text, "2026-12-31"));

        yield return new GeneratorTool("week-number", "Week number", Category, a =>
        {
            var d = Date(a.Text("date"));
            return Fmt.Report(("ISO week", $"{ISOWeek.GetWeekOfYear(d)} ({ISOWeek.GetYear(d)}-W{ISOWeek.GetWeekOfYear(d):D2}-{((int)d.DayOfWeek + 6) % 7 + 1})"),
                ("Day of the year", d.DayOfYear.ToString(Inv)), ("Quarter", $"Q{(d.Month - 1) / 3 + 1}"), ("Day", Long(d)),
                ("Days left in the year", (new DateTime(d.Year, 12, 31) - d).Days.ToString(Inv)));
        }, new ToolParam("date", "Date (blank = today)"));

        foreach (var (id, name) in new[] { ("timestamp-converter", "Timestamp converter"), ("unix-timestamp", "Unix timestamp") })
            yield return new GeneratorTool(id, name, Category, a => Timestamp(a.Text("value"), Zone(a.Text("zone"))),
                new ToolParam("value", "Unix time (seconds or ms) or a date (blank = now)"), new ToolParam("zone", "Show in time zone", ParamType.Text, "UTC"));

        yield return new GeneratorTool("iso-8601-formatter", "ISO 8601 formatter", Category, a =>
        {
            var zone = Zone(a.Text("zone"));
            var moment = Moment(a.Text("value"), zone);
            var local = TimeZoneInfo.ConvertTime(moment, zone);
            return Fmt.Report(("Date", local.ToString("yyyy-MM-dd", Inv)), ("Date and time (UTC)", moment.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Inv)),
                ("With offset", local.ToString("yyyy-MM-dd'T'HH:mm:sszzz", Inv)), ("With milliseconds", moment.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", Inv)),
                ("Week date", $"{ISOWeek.GetYear(local.DateTime)}-W{ISOWeek.GetWeekOfYear(local.DateTime):D2}-{((int)local.DayOfWeek + 6) % 7 + 1}"),
                ("Ordinal date", $"{local.Year}-{local.DayOfYear:D3}"), ("Basic format", moment.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", Inv)),
                ("RFC 1123 (HTTP)", moment.ToString("R", Inv)));
        }, new ToolParam("value", "Date and time (blank = now)"), new ToolParam("zone", "Time zone of that date", ParamType.Text, "UTC"));

        yield return new GeneratorTool("relative-time", "Relative time", Category, a =>
        {
            var when = Moment(a.Text("date"), TimeZoneInfo.Utc);
            var reference = a.Text("from").Trim().Length == 0 ? Now() : Moment(a.Text("from"), TimeZoneInfo.Utc);
            return Relative(when, reference);
        }, new ToolParam("date", "Date", ParamType.Text, "2027-01-01"), new ToolParam("from", "Compared with (blank = now)"));

        yield return new GeneratorTool("timezone-converter", "Time zone converter", Category, a =>
        {
            var from = Zone(a.Text("from"));
            var moment = Moment(a.Text("time"), from);
            var targets = a.Text("to").Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var sb = new StringBuilder();
            foreach (var z in targets.Prepend(a.Text("from").Trim().Length == 0 ? "UTC" : a.Text("from").Trim()))
            {
                var t = TimeZoneInfo.ConvertTime(moment, Zone(z));
                sb.Append(CultureInfo.InvariantCulture, $"{z}: {t:yyyy-MM-dd HH:mm} ({t:ddd}, UTC{t:zzz})\n");
            }
            return sb.ToString().TrimEnd();
        }, new ToolParam("time", "Date and time (blank = now)"), new ToolParam("from", "In time zone", ParamType.Text, "Asia/Karachi"),
           new ToolParam("to", "Convert to (comma separated)", ParamType.Text, "Europe/London, America/New_York, Asia/Dubai"));

        yield return new TextTool("world-clock", "World clock", Category, (t, _) =>
        {
            var zones = t.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (zones.Length == 0) zones = ["UTC", "America/Los_Angeles", "America/New_York", "Europe/London", "Europe/Paris", "Asia/Dubai", "Asia/Karachi", "Asia/Kolkata", "Asia/Tokyo", "Australia/Sydney"];
            var now = Now();
            return string.Join("\n", zones.Select(z => { var l = TimeZoneInfo.ConvertTime(now, Zone(z)); return FormattableString.Invariant($"{z}: {l:HH:mm} {l:ddd d MMM} (UTC{l:zzz})"); }));
        });

        yield return new GeneratorTool("duration-calculator", "Duration between times", Category, a =>
        {
            var start = Moment(a.Text("start"), TimeZoneInfo.Utc);
            var end = Moment(a.Text("end"), TimeZoneInfo.Utc);
            var span = end - start;
            if (span < TimeSpan.Zero && IsTimeOnly(a.Text("end"))) span += TimeSpan.FromDays(1); // 22:00 to 06:00 crosses midnight
            return Fmt.Report(("Duration", Words(span)), ("Hours", Fmt.N(span.TotalHours, 2)), ("Minutes", Fmt.N(span.TotalMinutes, 0)));
        }, new ToolParam("start", "Start (time or date and time)", ParamType.Text, "09:00"), new ToolParam("end", "End", ParamType.Text, "17:30"));

        yield return new TextTool("time-calculator", "Add and subtract times", Category, (t, _) =>
        {
            var total = TimeSpan.Zero;
            foreach (var raw in t.Replace("+", "\n+").Replace("-", "\n-").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var sign = raw.StartsWith('-') ? -1 : 1;
                var part = raw.TrimStart('+', '-').Trim();
                if (part.Length == 0) continue;
                total += TimeSpan.FromSeconds(sign * Clock(part));
            }
            return Fmt.Report(("Total", $"{(total < TimeSpan.Zero ? "-" : "")}{(int)Math.Abs(total.TotalHours)}:{Math.Abs(total.Minutes):D2}:{Math.Abs(total.Seconds):D2}"),
                ("In words", Words(total.Duration())), ("Decimal hours", Fmt.N(total.TotalHours, 4)));
        });
    }

    private static bool IsTimeOnly(string text) => TimeOnly.TryParse(text.Trim(), Inv, out _);

    /// <summary>"1:30" is 1 h 30 min; "1:30:15" adds seconds; "90m", "2h", "45s" also work.</summary>
    public static double Clock(string text)
    {
        var t = text.Trim().ToLowerInvariant();
        if (t.EndsWith('h') || t.EndsWith('m') || t.EndsWith('s'))
        {
            var unit = t[^1] switch { 'h' => 3600, 'm' => 60, _ => 1 };
            if (double.TryParse(t[..^1], NumberStyles.Float, Inv, out var v)) return v * unit;
        }
        var parts = t.Split(':');
        if (parts.Length is < 1 or > 3) throw new ToolException($"\"{text}\" is not a time.");
        double total = 0;
        foreach (var p in parts)
        {
            if (!double.TryParse(p, NumberStyles.Float, Inv, out var v) || v < 0) throw new ToolException($"\"{text}\" is not a time. Use h:mm or h:mm:ss.");
            total = total * 60 + v;
        }
        return parts.Length == 1 ? total * 60 : parts.Length == 2 ? total * 60 : total; // "45" = 45 minutes, "1:30" = 1h30
    }

    private static string Words(TimeSpan s)
    {
        var parts = new List<string>();
        if (s.Days > 0) parts.Add($"{s.Days} day{(s.Days == 1 ? "" : "s")}");
        if (s.Hours > 0) parts.Add($"{s.Hours} hour{(s.Hours == 1 ? "" : "s")}");
        if (s.Minutes > 0) parts.Add($"{s.Minutes} minute{(s.Minutes == 1 ? "" : "s")}");
        if (s.Seconds > 0 || parts.Count == 0) parts.Add($"{s.Seconds} second{(s.Seconds == 1 ? "" : "s")}");
        return string.Join(", ", parts);
    }

    /// <summary>A moment in time. A time with no offset is read in <paramref name="zone"/>; blank means now.</summary>
    public static DateTimeOffset Moment(string text, TimeZoneInfo zone)
    {
        var t = text.Trim();
        if (t.Length == 0 || t.Equals("now", StringComparison.OrdinalIgnoreCase)) return Now();
        if (DateTimeOffset.TryParse(t, Inv, DateTimeStyles.AllowWhiteSpaces, out var withOffset) && HasOffset(t)) return withOffset;
        DateTime local;
        if (TimeOnly.TryParse(t, Inv, out var timeOnly))
        {
            var today = TimeZoneInfo.ConvertTime(Now(), zone).Date;
            local = today.Add(timeOnly.ToTimeSpan());
        }
        else local = Date(t);
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    private static bool HasOffset(string t) =>
        t.EndsWith('Z') || t.EndsWith('z') || System.Text.RegularExpressions.Regex.IsMatch(t, @"[+-]\d{2}:?\d{2}$") || t.Contains("GMT", StringComparison.OrdinalIgnoreCase);

    public static string Timestamp(string value, TimeZoneInfo zone)
    {
        var t = value.Trim();
        DateTimeOffset moment;
        if (t.Length > 0 && double.TryParse(t, NumberStyles.Float, Inv, out var number))
        {
            var ms = Math.Abs(number) >= 1e11 ? number : number * 1000; // 13 digits are milliseconds
            moment = DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Round(ms));
        }
        else moment = Moment(t, zone);
        var local = TimeZoneInfo.ConvertTime(moment, zone);
        return Fmt.Report(("Unix seconds", moment.ToUnixTimeSeconds().ToString(Inv)), ("Unix milliseconds", moment.ToUnixTimeMilliseconds().ToString(Inv)),
            ("UTC", moment.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", Inv)), ($"In {zone.Id}", local.ToString("yyyy-MM-dd HH:mm:ss zzz", Inv)),
            ("Day", local.ToString("dddd, d MMMM yyyy", Inv)), ("RFC 1123", moment.ToString("R", Inv)), ("Relative", Relative(moment, Now())));
    }
}
