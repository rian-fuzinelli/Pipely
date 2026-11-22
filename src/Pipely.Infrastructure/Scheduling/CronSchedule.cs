using System.Text.RegularExpressions;
using Quartz;

namespace Pipely.Infrastructure.Scheduling;

/// <summary>
/// Users write classic 5-field cron (<c>min hour dom month dow</c>, Sunday = 0). Quartz wants seconds first,
/// exactly one of day-of-month/day-of-week as "?", and Sunday = 1. This translates and validates.
/// </summary>
public static partial class CronSchedule
{
    [GeneratedRegex(@"\d+")]
    private static partial Regex Number();

    public static bool TryParse(string? cron, string? timeZoneId, out CronExpression? expression, out string? error)
    {
        expression = null;
        error = null;

        var fields = (cron ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length != 5)
        {
            error = "Use 5 cron fields: minute hour day-of-month month day-of-week.";
            return false;
        }

        var (minute, hour, dom, month, dow) = (fields[0], fields[1], fields[2], fields[3], fields[4]);
        if (dow == "*")
        {
            dow = "?";
        }
        else if (dom == "*")
        {
            dom = "?";
            dow = Number().Replace(dow, m => (int.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture) % 7 + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        else
        {
            error = "Restrict either day-of-month or day-of-week, not both.";
            return false;
        }

        TimeZoneInfo zone;
        try
        {
            zone = TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(timeZoneId) ? "UTC" : timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            error = $"Unknown time zone '{timeZoneId}'.";
            return false;
        }

        try
        {
            expression = new CronExpression($"0 {minute} {hour} {dom} {month} {dow}", zone);
            return true;
        }
        catch (FormatException)
        {
            error = $"'{cron}' is not a valid cron expression.";
            return false;
        }
    }

    public static IReadOnlyList<DateTimeOffset> NextOccurrences(CronExpression expression, DateTimeOffset after, int count)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var result = new List<DateTimeOffset>(count);
        var cursor = after;
        while (result.Count < count && expression.GetNextValidTimeAfter(cursor) is { } next)
        {
            result.Add(next);
            cursor = next;
        }

        return result;
    }
}
