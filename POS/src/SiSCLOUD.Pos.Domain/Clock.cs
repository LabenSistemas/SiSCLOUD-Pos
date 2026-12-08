namespace SiSCLOUD.Pos.Domain;

public interface IClock
{
    DateTime Now { get; }
}

public sealed class ArgentinaClock : IClock
{
    private static readonly TimeZoneInfo Zone = Resolve();

    public DateTime Now => DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Zone), DateTimeKind.Unspecified);

    private static TimeZoneInfo Resolve()
    {
        foreach (var id in new[] { "America/Argentina/Buenos_Aires", "Argentina Standard Time" })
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

        return TimeZoneInfo.Utc;
    }
}

public sealed class FixedClock : IClock
{
    public FixedClock(DateTime now) => Now = now;

    public DateTime Now { get; }
}
