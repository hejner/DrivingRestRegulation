namespace Taskr.DrivingRest;

/// <summary>
/// Validates driver activity logs against supported driving and rest-time constraints.
/// </summary>
public static class DrivingRestValidator
{
    /// <summary>
    /// Validates a driver's activity log and returns all detected violations.
    /// </summary>
    /// <param name="driver">Driver activity input to validate.</param>
    /// <returns>A list of violations. Empty list means no violations were found.</returns>
    public static List<DrivingRestViolation> Validate(DriverActivityLog driver)
    {
        ArgumentNullException.ThrowIfNull(driver);

        var violations = new List<DrivingRestViolation>();

        if (string.IsNullOrWhiteSpace(driver.DriverId))
        {
            violations.Add(new DrivingRestViolation
            {
                Code = "DATA-DRIVER-ID",
                Article = "Input contract",
                Description = "DriverId is required.",
                Allowed = "Non-empty driver identifier"
            });
        }

        var activities = driver.Activities ?? [];
        var structuralViolations = ValidateActivityStructure(activities);
        if (structuralViolations.Count > 0)
        {
            violations.AddRange(structuralViolations);
            return violations;
        }

        if (activities.Count == 0)
            return violations;

        ValidateDrivingBreaks(activities, violations);

        var dailyDrivingPeriods = GetDailyDrivingPeriods(activities);
        var drivingByCalendarDay = GetDrivingDurationByCalendarDay(activities);
        ValidateDailyDrivingLimits(dailyDrivingPeriods, violations);
        ValidateWeeklyAndFortnightDrivingLimits(drivingByCalendarDay, violations);

        ValidateRestRules(activities, violations);

        return violations;
    }

    private static List<DrivingRestViolation> ValidateActivityStructure(List<DriverActivity> activities)
    {
        var violations = new List<DrivingRestViolation>();
        DriverActivity? previous = null;

        for (var i = 0; i < activities.Count; i++)
        {
            var activity = activities[i];
            if (activity.End <= activity.Start)
            {
                violations.Add(new DrivingRestViolation
                {
                    Code = "DATA-ACTIVITY-DURATION",
                    Article = "Input contract",
                    Description = $"Activity at index {i} must have End strictly after Start.",
                    WindowStart = activity.Start,
                    WindowEnd = activity.End
                });
            }

            if (previous is not null)
            {
                if (activity.Start < previous.Start)
                {
                    violations.Add(new DrivingRestViolation
                    {
                        Code = "DATA-ACTIVITY-ORDER",
                        Article = "Input contract",
                        Description = $"Activity at index {i} starts before the previous activity. Activities must be chronological.",
                        WindowStart = activity.Start,
                        WindowEnd = previous.End
                    });
                }

                if (activity.Start < previous.End)
                {
                    violations.Add(new DrivingRestViolation
                    {
                        Code = "DATA-ACTIVITY-OVERLAP",
                        Article = "Input contract",
                        Description = $"Activity at index {i} overlaps with activity at index {i - 1}.",
                        WindowStart = activity.Start,
                        WindowEnd = previous.End
                    });
                }
            }

            previous = activity;
        }

        return violations;
    }

    private static void ValidateDrivingBreaks(
        List<DriverActivity> activities,
        List<DrivingRestViolation> violations)
    {
        var drivingSinceQualifyingBreak = TimeSpan.Zero;
        var splitBreakSegments = new List<TimeSpan>(capacity: 4);
        var hasOpenArticle7Violation = false;
        var currentDrivingStretchStart = activities[0].Start;

        foreach (var activity in activities)
        {
            if (activity.Type == DriverActivityType.Driving)
            {
                if (drivingSinceQualifyingBreak == TimeSpan.Zero)
                    currentDrivingStretchStart = activity.Start;

                drivingSinceQualifyingBreak += activity.Duration;
                if (drivingSinceQualifyingBreak > DrivingRestRules.MaxContinuousDriving && !hasOpenArticle7Violation)
                {
                    violations.Add(new DrivingRestViolation
                    {
                        Code = "561/2006-ART7",
                        Article = "Article 7",
                        Description = "Driving time exceeded 4h30 without a qualifying break.",
                        WindowStart = currentDrivingStretchStart,
                        WindowEnd = activity.End,
                        Actual = FormatDuration(drivingSinceQualifyingBreak),
                        Allowed = FormatDuration(DrivingRestRules.MaxContinuousDriving)
                    });
                    hasOpenArticle7Violation = true;
                }

                continue;
            }

            if (CountsAsBreakForArticle7(activity.Type))
            {
                if (activity.Duration >= DrivingRestRules.RequiredBreakAfterDriving)
                {
                    ResetDrivingBreakState();
                    continue;
                }

                if (activity.Duration >= DrivingRestRules.MinSplitBreakPart)
                {
                    splitBreakSegments.Add(activity.Duration);
                    if (IsSplitBreakSatisfied(splitBreakSegments))
                    {
                        ResetDrivingBreakState();
                    }
                }

                continue;
            }

            // Other work/availability does not reset the driving timer,
            // and also breaks split-break accumulation for Article 7.
            splitBreakSegments.Clear();
        }

        void ResetDrivingBreakState()
        {
            drivingSinceQualifyingBreak = TimeSpan.Zero;
            splitBreakSegments.Clear();
            hasOpenArticle7Violation = false;
        }
    }

    private static bool IsSplitBreakSatisfied(List<TimeSpan> splitBreakSegments)
    {
        for (var i = 0; i < splitBreakSegments.Count; i++)
        {
            if (splitBreakSegments[i] < DrivingRestRules.MinSplitBreakPart)
                continue;

            for (var j = i + 1; j < splitBreakSegments.Count; j++)
            {
                if (splitBreakSegments[j] < DrivingRestRules.MinSplitBreakPart)
                    continue;

                if (splitBreakSegments[i] + splitBreakSegments[j] >= DrivingRestRules.RequiredBreakAfterDriving)
                    return true;
            }
        }

        return false;
    }

    private static bool CountsAsBreakForArticle7(DriverActivityType activityType)
    {
        return activityType is DriverActivityType.Break or DriverActivityType.Rest;
    }

    private sealed class DailyDrivingPeriod
    {
        public required DateTime WindowStart { get; init; }
        public required DateTime WindowEnd { get; init; }
        public required TimeSpan DrivingDuration { get; init; }
    }

    private static List<DailyDrivingPeriod> GetDailyDrivingPeriods(List<DriverActivity> activities)
    {
        var periods = new List<DailyDrivingPeriod>();
        var currentPeriodStart = activities[0].Start;
        var currentDrivingDuration = TimeSpan.Zero;

        foreach (var activity in activities)
        {
            if (activity.Type == DriverActivityType.Driving)
            {
                currentDrivingDuration += activity.Duration;
            }

            if (activity.Type == DriverActivityType.Rest && activity.Duration >= DrivingRestRules.ReducedDailyRestLimit)
            {
                if (currentDrivingDuration > TimeSpan.Zero)
                {
                    periods.Add(new DailyDrivingPeriod
                    {
                        WindowStart = currentPeriodStart,
                        WindowEnd = activity.Start,
                        DrivingDuration = currentDrivingDuration
                    });
                }

                currentPeriodStart = activity.End;
                currentDrivingDuration = TimeSpan.Zero;
            }
        }

        if (currentDrivingDuration > TimeSpan.Zero)
        {
            periods.Add(new DailyDrivingPeriod
            {
                WindowStart = currentPeriodStart,
                WindowEnd = activities[^1].End,
                DrivingDuration = currentDrivingDuration
            });
        }

        return periods;
    }

    private static Dictionary<DateOnly, TimeSpan> GetDrivingDurationByCalendarDay(List<DriverActivity> activities)
    {
        var drivingByDay = new Dictionary<DateOnly, TimeSpan>();

        foreach (var activity in activities.Where(activity => activity.Type == DriverActivityType.Driving))
        {
            foreach (var (day, duration) in SplitByCalendarDay(activity.Start, activity.End))
            {
                if (!drivingByDay.TryAdd(day, duration))
                    drivingByDay[day] += duration;
            }
        }

        return drivingByDay;
    }

    private static void ValidateDailyDrivingLimits(
        List<DailyDrivingPeriod> dailyDrivingPeriods,
        List<DrivingRestViolation> violations)
    {
        var extendedDaysPerWeek = new Dictionary<DateOnly, List<DateOnly>>();

        foreach (var period in dailyDrivingPeriods.OrderBy(item => item.WindowStart))
        {
            var duration = period.DrivingDuration;
            var referenceDay = GetDailyPeriodReferenceDay(period);

            if (duration > DrivingRestRules.DailyDrivingExtendedLimit)
            {
                violations.Add(new DrivingRestViolation
                {
                    Code = "561/2006-ART6-DAILY",
                    Article = "Article 6(1)",
                    Description = $"Daily driving exceeded 10 hours in the driving period ending on {FormatDay(referenceDay)}.",
                    Actual = FormatDuration(duration),
                    Allowed = FormatDuration(DrivingRestRules.DailyDrivingExtendedLimit),
                    WindowStart = period.WindowStart,
                    WindowEnd = period.WindowEnd
                });
                continue;
            }

            if (duration > DrivingRestRules.DailyDrivingLimit)
            {
                var weekStart = GetIsoWeekStart(referenceDay);
                if (!extendedDaysPerWeek.TryGetValue(weekStart, out var days))
                {
                    days = [];
                    extendedDaysPerWeek.Add(weekStart, days);
                }

                days.Add(referenceDay);
            }
        }

        foreach (var (weekStart, extendedDays) in extendedDaysPerWeek.Where(pair => pair.Value.Count > DrivingRestRules.MaxExtendedDrivingDaysPerWeek))
        {
            violations.Add(new DrivingRestViolation
            {
                Code = "561/2006-ART6-DAILY-EXTENSIONS",
                Article = "Article 6(1)",
                Description = $"More than two extended daily driving periods in week starting {FormatDay(weekStart)}.",
                Actual = $"{extendedDays.Count} extended days ({string.Join(", ", extendedDays.Select(FormatDay))})",
                Allowed = "Maximum 2 extended days per week",
                WindowStart = weekStart.ToDateTime(TimeOnly.MinValue),
                WindowEnd = weekStart.AddDays(7).ToDateTime(TimeOnly.MinValue)
            });
        }
    }

    private static void ValidateWeeklyAndFortnightDrivingLimits(
        Dictionary<DateOnly, TimeSpan> drivingByDay,
        List<DrivingRestViolation> violations)
    {
        var drivingByWeek = new Dictionary<DateOnly, TimeSpan>();

        foreach (var (day, duration) in drivingByDay)
        {
            var weekStart = GetIsoWeekStart(day);
            if (!drivingByWeek.TryAdd(weekStart, duration))
                drivingByWeek[weekStart] += duration;
        }

        foreach (var (weekStart, duration) in drivingByWeek.OrderBy(entry => entry.Key))
        {
            if (duration <= DrivingRestRules.WeeklyDrivingLimit)
                continue;

            violations.Add(new DrivingRestViolation
            {
                Code = "561/2006-ART6-WEEKLY",
                Article = "Article 6(2)",
                Description = $"Weekly driving exceeded 56 hours in week starting {FormatDay(weekStart)}.",
                Actual = FormatDuration(duration),
                Allowed = FormatDuration(DrivingRestRules.WeeklyDrivingLimit),
                WindowStart = weekStart.ToDateTime(TimeOnly.MinValue),
                WindowEnd = weekStart.AddDays(7).ToDateTime(TimeOnly.MinValue)
            });
        }

        if (drivingByWeek.Count == 0)
            return;

        var minWeek = drivingByWeek.Keys.Min();
        var maxWeek = drivingByWeek.Keys.Max();
        var normalizedWeeks = new List<(DateOnly WeekStart, TimeSpan Duration)>();

        for (var week = minWeek; week <= maxWeek; week = week.AddDays(7))
        {
            normalizedWeeks.Add((week, drivingByWeek.GetValueOrDefault(week, TimeSpan.Zero)));
        }

        for (var i = 0; i < normalizedWeeks.Count - 1; i++)
        {
            var currentWeek = normalizedWeeks[i];
            var nextWeek = normalizedWeeks[i + 1];
            var fortnightTotal = currentWeek.Duration + nextWeek.Duration;
            if (fortnightTotal <= DrivingRestRules.FortnightDrivingLimit)
                continue;

            violations.Add(new DrivingRestViolation
            {
                Code = "561/2006-ART6-FORTNIGHT",
                Article = "Article 6(3)",
                Description = $"Driving exceeded 90 hours across consecutive weeks starting {FormatDay(currentWeek.WeekStart)} and {FormatDay(nextWeek.WeekStart)}.",
                Actual = FormatDuration(fortnightTotal),
                Allowed = FormatDuration(DrivingRestRules.FortnightDrivingLimit),
                WindowStart = currentWeek.WeekStart.ToDateTime(TimeOnly.MinValue),
                WindowEnd = nextWeek.WeekStart.AddDays(7).ToDateTime(TimeOnly.MinValue)
            });
        }
    }

    private static void ValidateRestRules(
        List<DriverActivity> activities,
        List<DrivingRestViolation> violations)
    {
        var restActivities = activities
            .Where(activity => activity.Type == DriverActivityType.Rest)
            .ToList();

        var dailyQualifyingRests = restActivities
            .Where(activity => activity.Duration >= DrivingRestRules.ReducedDailyRestLimit)
            .OrderBy(activity => activity.Start)
            .ToList();

        for (var i = 1; i < dailyQualifyingRests.Count; i++)
        {
            var previousRest = dailyQualifyingRests[i - 1];
            var currentRest = dailyQualifyingRests[i];
            var dutyBetweenRests = currentRest.Start - previousRest.End;

            if (dutyBetweenRests <= DrivingRestRules.MaxDutyBetweenDailyRests)
                continue;

            violations.Add(new DrivingRestViolation
            {
                Code = "561/2006-ART8-DAILY-REST-24H",
                Article = "Article 8(2)",
                Description = "A new qualifying daily rest did not start within 24 hours from the end of the previous qualifying daily/weekly rest.",
                WindowStart = previousRest.End,
                WindowEnd = currentRest.Start,
                Actual = FormatDuration(dutyBetweenRests),
                Allowed = FormatDuration(DrivingRestRules.MaxDutyBetweenDailyRests)
            });
        }

        var reducedDailyRestCount = 0;
        var hasReachedWeeklyRestBoundary = false;
        foreach (var rest in dailyQualifyingRests)
        {
            if (rest.Duration >= DrivingRestRules.ReducedWeeklyRestLimit)
            {
                reducedDailyRestCount = 0;
                hasReachedWeeklyRestBoundary = true;
                continue;
            }

            if (!hasReachedWeeklyRestBoundary)
                continue;

            if (rest.Duration >= DrivingRestRules.RegularDailyRestLimit)
                continue;

            reducedDailyRestCount++;
            if (reducedDailyRestCount <= DrivingRestRules.MaxReducedDailyRestsBetweenWeeklyRests)
                continue;

            violations.Add(new DrivingRestViolation
            {
                Code = "561/2006-ART8-REDUCED-DAILY-REST",
                Article = "Article 8(4)",
                Description = "More than three reduced daily rests were used between weekly rests.",
                WindowStart = rest.Start,
                WindowEnd = rest.End,
                Actual = $"{reducedDailyRestCount} reduced daily rests since last weekly rest",
                Allowed = "Maximum 3 reduced daily rests between weekly rests"
            });
        }

        var weeklyRests = restActivities
            .Where(activity => activity.Duration >= DrivingRestRules.ReducedWeeklyRestLimit)
            .OrderBy(activity => activity.Start)
            .ToList();

        for (var i = 1; i < weeklyRests.Count; i++)
        {
            var previousWeeklyRest = weeklyRests[i - 1];
            var currentWeeklyRest = weeklyRests[i];
            var gapBetweenWeeklyRests = currentWeeklyRest.Start - previousWeeklyRest.End;

            if (gapBetweenWeeklyRests <= DrivingRestRules.MaxTimeWithoutWeeklyRest)
                continue;

            violations.Add(new DrivingRestViolation
            {
                Code = "561/2006-ART8-WEEKLY-REST-INTERVAL",
                Article = "Article 8(6)",
                Description = "Weekly rest was not started within six 24-hour periods from the end of the previous weekly rest.",
                WindowStart = previousWeeklyRest.End,
                WindowEnd = currentWeeklyRest.Start,
                Actual = FormatDuration(gapBetweenWeeklyRests),
                Allowed = FormatDuration(DrivingRestRules.MaxTimeWithoutWeeklyRest)
            });
        }
    }

    private static DateOnly GetDailyPeriodReferenceDay(DailyDrivingPeriod period)
    {
        if (period.WindowEnd <= period.WindowStart)
            return DateOnly.FromDateTime(period.WindowStart);

        // Midnight end points belong to the driving period that just finished.
        return DateOnly.FromDateTime(period.WindowEnd.AddTicks(-1));
    }

    private static IEnumerable<(DateOnly Day, TimeSpan Duration)> SplitByCalendarDay(DateTime start, DateTime end)
    {
        var cursor = start;

        while (cursor < end)
        {
            var nextDay = cursor.Date.AddDays(1);
            var segmentEnd = end < nextDay ? end : nextDay;
            yield return (DateOnly.FromDateTime(cursor), segmentEnd - cursor);
            cursor = segmentEnd;
        }
    }

    private static DateOnly GetIsoWeekStart(DateOnly day)
    {
        // In 561/2006, a week is Monday 00:00 through Sunday 24:00 (calendar week).
        var delta = ((int)day.DayOfWeek + 6) % 7; // Monday = 0, Sunday = 6
        return day.AddDays(-delta);
    }

    private static string FormatDuration(TimeSpan duration)
    {
        var totalMinutes = (int)Math.Round(duration.TotalMinutes, MidpointRounding.AwayFromZero);
        var hours = totalMinutes / 60;
        var minutes = totalMinutes % 60;
        return $"{hours:0}h {minutes:00}m";
    }

    private static string FormatDay(DateOnly day)
    {
        return day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// Driver activity categories used by the validator.
/// </summary>
public enum DriverActivityType
{
    /// <summary>Vehicle is being driven.</summary>
    Driving,
    /// <summary>Break period.</summary>
    Break,
    /// <summary>Rest period.</summary>
    Rest,
    /// <summary>Other working time.</summary>
    OtherWork,
    /// <summary>Period of availability.</summary>
    Availability
}

/// <summary>
/// A single chronological activity entry in the driver's log.
/// </summary>
public sealed class DriverActivity
{
    /// <summary>Type of activity.</summary>
    public required DriverActivityType Type { get; init; }
    /// <summary>Start timestamp of the activity.</summary>
    public required DateTime Start { get; init; }
    /// <summary>End timestamp of the activity.</summary>
    public required DateTime End { get; init; }

    /// <summary>Computed activity duration (<c>End - Start</c>).</summary>
    public TimeSpan Duration => End - Start;
}

/// <summary>
/// Input payload for validating a driver's activity sequence.
/// </summary>
public sealed class DriverActivityLog
{
    /// <summary>Unique driver identifier.</summary>
    public required string DriverId { get; init; }
    /// <summary>Chronological list of driver activities.</summary>
    public List<DriverActivity> Activities { get; init; } = [];
}

/// <summary>
/// A single validation finding produced by <see cref="DrivingRestValidator"/>.
/// </summary>
public sealed class DrivingRestViolation
{
    /// <summary>Stable machine-readable violation code.</summary>
    public required string Code { get; init; }
    /// <summary>Regulation article or contract reference.</summary>
    public required string Article { get; init; }
    /// <summary>Human-readable description of the violation.</summary>
    public required string Description { get; init; }
    /// <summary>Start of the affected time window, when available.</summary>
    public DateTime? WindowStart { get; init; }
    /// <summary>End of the affected time window, when available.</summary>
    public DateTime? WindowEnd { get; init; }
    /// <summary>Observed value, when the rule exposes one.</summary>
    public string? Actual { get; init; }
    /// <summary>Allowed threshold/value for the violated rule, when available.</summary>
    public string? Allowed { get; init; }
}
