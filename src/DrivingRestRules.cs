namespace Taskr.DrivingRest;

internal static class DrivingRestRules
{
    // Article 7
    internal static readonly TimeSpan MaxContinuousDriving = TimeSpan.FromMinutes(270);
    internal static readonly TimeSpan RequiredBreakAfterDriving = TimeSpan.FromMinutes(45);
    internal static readonly TimeSpan MinSplitBreakPart = TimeSpan.FromMinutes(15);

    // Article 6(1)
    internal static readonly TimeSpan DailyDrivingLimit = TimeSpan.FromHours(9);
    internal static readonly TimeSpan DailyDrivingExtendedLimit = TimeSpan.FromHours(10);
    internal const int MaxExtendedDrivingDaysPerWeek = 2;

    // Article 6(2)-(3)
    internal static readonly TimeSpan WeeklyDrivingLimit = TimeSpan.FromHours(56);
    internal static readonly TimeSpan FortnightDrivingLimit = TimeSpan.FromHours(90);

    // Article 8
    internal static readonly TimeSpan ReducedDailyRestLimit = TimeSpan.FromHours(9);
    internal static readonly TimeSpan RegularDailyRestLimit = TimeSpan.FromHours(11);
    internal const int MaxReducedDailyRestsBetweenWeeklyRests = 3;
    internal static readonly TimeSpan ReducedWeeklyRestLimit = TimeSpan.FromHours(24);
    internal static readonly TimeSpan MaxTimeWithoutWeeklyRest = TimeSpan.FromHours(6 * 24);
    internal static readonly TimeSpan MaxDutyBetweenDailyRests = TimeSpan.FromHours(24);
}
