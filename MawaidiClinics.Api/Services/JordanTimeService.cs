namespace MawaidiClinics.Api.Services;

/// <summary>
/// Centralized provider for Jordan local wall-clock time (Asia/Amman / Jordan Standard Time)
/// and UTC timestamp generation. Ensures no fixed-offset (+3) arithmetic or host-local assumptions.
/// </summary>
public interface IJordanTimeProvider
{
    TimeZoneInfo JordanTimeZone { get; }
    DateTime UtcNow { get; }
    DateTime JordanNow { get; }
    DateOnly JordanToday { get; }
    TimeSpan JordanTimeOfDay { get; }
    DateTime ToJordanLocal(DateTime utcDateTime);
    DateTime ToUtcFromJordan(DateOnly date, TimeSpan time);
    bool IsPastSlot(DateOnly date, TimeSpan slotStartTime, TimeSpan? slotEndTime = null, bool allowInProgress = false);
}

public sealed class JordanTimeService : IJordanTimeProvider
{
    private static readonly string[] CandidateIds = { "Asia/Amman", "Jordan Standard Time" };
    private static readonly Lazy<TimeZoneInfo> CachedTimeZone = new(ResolveJordanTimeZoneCore);

    private readonly Func<DateTime> _utcNowProvider;

    public JordanTimeService() : this(() => DateTime.UtcNow)
    {
    }

    public JordanTimeService(Func<DateTime> utcNowProvider)
    {
        _utcNowProvider = utcNowProvider ?? throw new ArgumentNullException(nameof(utcNowProvider));
    }

    public static TimeZoneInfo ResolveJordanTimeZone() => CachedTimeZone.Value;

    public TimeZoneInfo JordanTimeZone => CachedTimeZone.Value;

    public DateTime UtcNow
    {
        get
        {
            var now = _utcNowProvider();
            return now.Kind == DateTimeKind.Utc
                ? now
                : DateTime.SpecifyKind(now, DateTimeKind.Utc);
        }
    }

    public DateTime JordanNow => TimeZoneInfo.ConvertTimeFromUtc(UtcNow, JordanTimeZone);

    public DateOnly JordanToday => DateOnly.FromDateTime(JordanNow);

    public TimeSpan JordanTimeOfDay => JordanNow.TimeOfDay;

    public DateTime ToJordanLocal(DateTime utcDateTime)
    {
        var utc = utcDateTime.Kind == DateTimeKind.Utc
            ? utcDateTime
            : DateTime.SpecifyKind(utcDateTime, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(utc, JordanTimeZone);
    }

    public DateTime ToUtcFromJordan(DateOnly date, TimeSpan time)
    {
        var unspecifiedLocal = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.FromTimeSpan(time)), DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(unspecifiedLocal, JordanTimeZone);
    }

    public bool IsPastSlot(DateOnly date, TimeSpan slotStartTime, TimeSpan? slotEndTime = null, bool allowInProgress = false)
    {
        var jordanNow = JordanNow;
        var today = DateOnly.FromDateTime(jordanNow);
        if (date < today) return true;
        if (date > today) return false;

        if (allowInProgress && slotEndTime.HasValue)
            return slotEndTime.Value <= jordanNow.TimeOfDay;

        return slotStartTime <= jordanNow.TimeOfDay;
    }

    private static TimeZoneInfo ResolveJordanTimeZoneCore()
    {
        foreach (var id in CandidateIds)
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        throw new TimeZoneNotFoundException(
            "Unable to resolve the Jordan time zone ('Asia/Amman' or 'Jordan Standard Time') on this host.");
    }
}
