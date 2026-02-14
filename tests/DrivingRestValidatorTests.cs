using Taskr.DrivingRest;

namespace Taskr.DrivingRest.Tests;

public class DrivingRestValidatorTests
{
    private static readonly DateTime BaseTimeUtc = new(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc); // Monday

    [Fact]
    public void Validate_ReturnsNoViolations_ForCompliantLog()
    {
        var driver = new DriverLogBuilder(BaseTimeUtc)
            .RestHours(11)
            .DriveHours(4.5)
            .BreakMinutes(45)
            .DriveHours(4)
            .RestHours(11)
            .DriveHours(4.5)
            .BreakMinutes(45)
            .DriveHours(3.5)
            .RestHours(11)
            .Build();

        var result = DrivingRestValidator.Validate(driver);

        Assert.Empty(result);
    }

    [Fact]
    public void Validate_ReturnsNoViolations_WhenDriverWorksWeekend_AndHasTueWedWeeklyRest()
    {
        var driver = new DriverLogBuilder(BaseTimeUtc.AddDays(3)) // Thursday
            .RestHours(24) // weekly rest
            .DriveHours(4.5)
            .BreakMinutes(45)
            .DriveHours(4)
            .RestHours(11) // Friday
            .DriveHours(4.5)
            .BreakMinutes(45)
            .DriveHours(4)
            .RestHours(11) // Saturday
            .DriveHours(4.5)
            .BreakMinutes(45)
            .DriveHours(4)
            .RestHours(11) // Sunday
            .DriveHours(4.5)
            .BreakMinutes(45)
            .DriveHours(4)
            .RestHours(11) // Monday
            .DriveHours(4.5)
            .BreakMinutes(45)
            .DriveHours(4)
            .RestHours(11) // Tuesday
            .RestHours(45) // Tuesday + Wednesday weekly rest
            .Build();

        var result = DrivingRestValidator.Validate(driver);

        Assert.Empty(result);
    }

    [Fact]
    public void Validate_ReturnsArticle7Violation_WhenDrivingExceeds4h30WithoutBreak()
    {
        var driver = new DriverLogBuilder(BaseTimeUtc)
            .RestHours(11)
            .DriveHours(5)
            .RestHours(11)
            .Build();

        var result = DrivingRestValidator.Validate(driver);

        AssertHasCode(result, "561/2006-ART7");
    }

    [Fact]
    public void Validate_DoesNotReturnArticle7Violation_WhenUsing15Plus30SplitBreak()
    {
        var driver = new DriverLogBuilder(BaseTimeUtc)
            .RestHours(11)
            .DriveHours(2.5)
            .BreakMinutes(15)
            .DriveHours(2)
            .BreakMinutes(30)
            .DriveHours(2)
            .RestHours(11)
            .Build();

        var result = DrivingRestValidator.Validate(driver);

        AssertDoesNotHaveCode(result, "561/2006-ART7");
    }

    [Fact]
    public void Validate_DoesNotReturnArticle7Violation_WhenUsing20Plus25SplitBreak()
    {
        var driver = new DriverLogBuilder(BaseTimeUtc)
            .RestHours(11)
            .DriveHours(2.5)
            .BreakMinutes(20)
            .DriveHours(2)
            .BreakMinutes(25)
            .DriveHours(2)
            .RestHours(11)
            .Build();

        var result = DrivingRestValidator.Validate(driver);

        AssertDoesNotHaveCode(result, "561/2006-ART7");
    }

    [Fact]
    public void Validate_ReturnsDailyDrivingViolation_WhenDrivingExceeds10Hours()
    {
        var driver = new DriverLogBuilder(BaseTimeUtc)
            .RestHours(6)
            .DriveHours(4.5)
            .BreakMinutes(45)
            .DriveHours(4.5)
            .BreakMinutes(45)
            .DriveHours(2.5)
            .RestHours(11)
            .Build();

        var result = DrivingRestValidator.Validate(driver);

        AssertHasCode(result, "561/2006-ART6-DAILY");
    }

    [Fact]
    public void Validate_ReturnsDailyDrivingViolation_WhenDrivingPeriodCrossesMidnightWithoutDailyRest()
    {
        var driver = new DriverLogBuilder(BaseTimeUtc.AddHours(8))
            .RestHours(11)
            .DriveHours(4.5)
            .BreakMinutes(45)
            .DriveHours(4.5)
            .BreakMinutes(45)
            .DriveHours(2)
            .RestHours(11)
            .Build();

        var result = DrivingRestValidator.Validate(driver);

        AssertHasCode(result, "561/2006-ART6-DAILY");
    }

    [Fact]
    public void Validate_ReturnsWeeklyDrivingViolation_WhenDrivingExceeds56Hours()
    {
        var activities = new List<DriverActivity>();
        for (var day = 0; day < 6; day++)
        {
            var start = BaseTimeUtc.AddDays(day).AddHours(8);
            activities.Add(new DriverActivity
            {
                Type = DriverActivityType.Driving,
                Start = start,
                End = start.AddHours(10)
            });
        }

        var driver = new DriverActivityLog
        {
            DriverId = "driver-1",
            Activities = activities
        };

        var result = DrivingRestValidator.Validate(driver);

        AssertHasCode(result, "561/2006-ART6-WEEKLY");
    }

    [Fact]
    public void Validate_ReturnsFortnightDrivingViolation_WhenDrivingExceeds90HoursAcrossConsecutiveWeeks()
    {
        var activities = new List<DriverActivity>();
        foreach (var day in new[] { 0, 1, 2, 3, 4, 7, 8, 9, 10, 11 })
        {
            var start = BaseTimeUtc.AddDays(day).AddHours(8);
            activities.Add(new DriverActivity
            {
                Type = DriverActivityType.Driving,
                Start = start,
                End = start.AddHours(10)
            });
        }

        var driver = new DriverActivityLog
        {
            DriverId = "driver-1",
            Activities = activities
        };

        var result = DrivingRestValidator.Validate(driver);

        AssertHasCode(result, "561/2006-ART6-FORTNIGHT");
    }

    [Fact]
    public void Validate_ReturnsExtendedDailyDrivingViolation_WhenMoreThanTwoDaysExceed9Hours()
    {
        var driver = new DriverLogBuilder(BaseTimeUtc)
            .RestHours(11)
            .DriveHours(4.5)
            .BreakMinutes(45)
            .DriveHours(4.5)
            .BreakMinutes(45)
            .DriveHours(0.5)
            .RestHours(11)
            .DriveHours(4.5)
            .BreakMinutes(45)
            .DriveHours(4.5)
            .BreakMinutes(45)
            .DriveHours(0.5)
            .RestHours(11)
            .DriveHours(4.5)
            .BreakMinutes(45)
            .DriveHours(4.5)
            .BreakMinutes(45)
            .DriveHours(0.5)
            .RestHours(11)
            .Build();

        var result = DrivingRestValidator.Validate(driver);

        AssertHasCode(result, "561/2006-ART6-DAILY-EXTENSIONS");
    }

    [Fact]
    public void Validate_ReturnsDailyRestTimingViolation_WhenGapBetweenQualifyingRestsExceeds24Hours()
    {
        var driver = new DriverLogBuilder(BaseTimeUtc)
            .RestHours(11)
            .DriveHours(25)
            .RestHours(9)
            .Build();

        var result = DrivingRestValidator.Validate(driver);

        AssertHasCode(result, "561/2006-ART8-DAILY-REST-24H");
    }

    [Fact]
    public void Validate_ReturnsReducedDailyRestViolation_WhenMoreThanThreeReducedDailyRestsOccurBetweenWeeklyRests()
    {
        var driver = new DriverLogBuilder(BaseTimeUtc)
            .RestHours(24)
            .DriveHours(15)
            .RestHours(9)
            .DriveHours(15)
            .RestHours(9)
            .DriveHours(15)
            .RestHours(9)
            .DriveHours(15)
            .RestHours(9)
            .RestHours(24)
            .Build();

        var result = DrivingRestValidator.Validate(driver);

        AssertHasCode(result, "561/2006-ART8-REDUCED-DAILY-REST");
    }

    [Fact]
    public void Validate_ReturnsWeeklyRestIntervalViolation_WhenWeeklyRestIsStartedTooLate()
    {
        var driver = new DriverLogBuilder(BaseTimeUtc)
            .RestHours(24)
            .DriveHours(145)
            .RestHours(24)
            .Build();

        var result = DrivingRestValidator.Validate(driver);

        AssertHasCode(result, "561/2006-ART8-WEEKLY-REST-INTERVAL");
    }

    private static void AssertHasCode(List<DrivingRestViolation> violations, string code)
    {
        Assert.Contains(violations, violation => violation.Code == code);
    }

    private static void AssertDoesNotHaveCode(List<DrivingRestViolation> violations, string code)
    {
        Assert.DoesNotContain(violations, violation => violation.Code == code);
    }

    private sealed class DriverLogBuilder
    {
        private readonly List<DriverActivity> _activities = [];
        private DateTime _cursor;

        public DriverLogBuilder(DateTime start)
        {
            _cursor = start;
        }

        public DriverLogBuilder DriveHours(double hours)
        {
            AddActivity(DriverActivityType.Driving, TimeSpan.FromHours(hours));
            return this;
        }

        public DriverLogBuilder BreakMinutes(int minutes)
        {
            AddActivity(DriverActivityType.Break, TimeSpan.FromMinutes(minutes));
            return this;
        }

        public DriverLogBuilder RestHours(double hours)
        {
            AddActivity(DriverActivityType.Rest, TimeSpan.FromHours(hours));
            return this;
        }

        public DriverActivityLog Build(string driverId = "driver-1")
        {
            return new DriverActivityLog
            {
                DriverId = driverId,
                Activities = [.. _activities]
            };
        }

        private void AddActivity(DriverActivityType activityType, TimeSpan duration)
        {
            var start = _cursor;
            var end = _cursor.Add(duration);

            _activities.Add(new DriverActivity
            {
                Type = activityType,
                Start = start,
                End = end
            });

            _cursor = end;
        }
    }
}
