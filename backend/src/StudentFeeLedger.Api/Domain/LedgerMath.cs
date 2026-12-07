namespace StudentFeeLedger.Api.Domain;

public record CourseFeeInput(Guid CourseId, string CourseName, long Fee);

public record CourseAllocation(
    Guid CourseId,
    string CourseName,
    long FeeAtEnrollment,
    long AllocatedDiscount,
    long NetPayable);

public static class LedgerMath
{
    public static readonly TimeZoneInfo BangladeshTimeZone = ResolveBangladeshTimeZone();

    private static TimeZoneInfo ResolveBangladeshTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Dhaka");
        }
        catch (TimeZoneNotFoundException)
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("Bangladesh Standard Time");
            }
            catch (TimeZoneNotFoundException)
            {
                return TimeZoneInfo.CreateCustomTimeZone(
                    "Asia/Dhaka",
                    TimeSpan.FromHours(6),
                    "Bangladesh Standard Time",
                    "BDT");
            }
        }
    }

    public static bool IsValidDiscountPercent(decimal discountPercent)
    {
        if (discountPercent < 0m || discountPercent > 100m)
        {
            return false;
        }

        return decimal.Round(discountPercent, 2) == discountPercent;
    }

    /// <summary>
    /// Computes total discount in whole BDT using standard half-up rounding (.5 rounds away from zero, e.g., 87.5 -> 88).
    /// </summary>
    public static long CalculateTotalDiscount(long totalFee, decimal discountPercent)
    {
        if (totalFee <= 0 || discountPercent <= 0m)
        {
            return 0;
        }

        decimal rawDiscount = (totalFee * discountPercent) / 100m;
        return (long)Math.Round(rawDiscount, 0, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Allocates totalDiscount across selected courses using largest-remainder rounding
    /// so sum(AllocatedDiscount) == totalDiscount and sum(NetPayable) == totalFee - totalDiscount.
    /// </summary>
    public static List<CourseAllocation> AllocateCourseWiseAmounts(
        IReadOnlyList<CourseFeeInput> courses,
        decimal discountPercent)
    {
        long totalFee = courses.Sum(c => c.Fee);
        long totalDiscount = CalculateTotalDiscount(totalFee, discountPercent);

        if (courses.Count == 0)
        {
            return new List<CourseAllocation>();
        }

        var rawItems = courses.Select((course, index) =>
        {
            decimal exact = (course.Fee * discountPercent) / 100m;
            long floorDiscount = (long)Math.Floor(exact);
            decimal remainder = exact - floorDiscount;
            return (Index: index, Course: course, FloorDiscount: floorDiscount, Remainder: remainder);
        }).ToList();

        long allocatedSum = rawItems.Sum(x => x.FloorDiscount);
        long remaining = totalDiscount - allocatedSum;

        var discounts = rawItems.Select(x => x.FloorDiscount).ToArray();

        if (remaining > 0)
        {
            foreach (var item in rawItems.OrderByDescending(x => x.Remainder).ThenBy(x => x.Index))
            {
                if (remaining <= 0) break;
                if (discounts[item.Index] < item.Course.Fee)
                {
                    discounts[item.Index]++;
                    remaining--;
                }
            }
        }
        else if (remaining < 0)
        {
            foreach (var item in rawItems.OrderBy(x => x.Remainder).ThenByDescending(x => x.Index))
            {
                if (remaining >= 0) break;
                if (discounts[item.Index] > 0)
                {
                    discounts[item.Index]--;
                    remaining++;
                }
            }
        }

        var result = new List<CourseAllocation>(courses.Count);
        for (int i = 0; i < courses.Count; i++)
        {
            var c = courses[i];
            long d = discounts[i];
            result.Add(new CourseAllocation(c.CourseId, c.CourseName, c.Fee, d, c.Fee - d));
        }

        return result;
    }

    public static string FormatReceiptNumber(int branchPrefix, long sequence)
    {
        if (branchPrefix < 1 || branchPrefix > 999)
        {
            throw new ArgumentOutOfRangeException(nameof(branchPrefix), "Branch prefix must be between 1 and 999.");
        }

        if (sequence < 1 || sequence > 9_999_999)
        {
            throw new ArgumentOutOfRangeException(nameof(sequence), "Receipt sequence must be between 1 and 9,999,999.");
        }

        return $"{branchPrefix:D3}{sequence:D7}";
    }

    /// <summary>
    /// Returns [StartUtc, EndUtc) corresponding to the calendar day in Asia/Dhaka (UTC+06:00).
    /// </summary>
    public static (DateTimeOffset StartUtc, DateTimeOffset EndUtc) GetBangladeshDateRangeUtc(DateOnly date)
    {
        var startLocal = new DateTime(date.Year, date.Month, date.Day, 0, 0, 0, DateTimeKind.Unspecified);
        var endLocal = startLocal.AddDays(1);

        var offset = BangladeshTimeZone.GetUtcOffset(startLocal);
        var startUtc = new DateTimeOffset(startLocal, offset).ToUniversalTime();
        var endUtc = new DateTimeOffset(endLocal, offset).ToUniversalTime();

        return (startUtc, endUtc);
    }

    public static DateOnly TodayInBangladesh(DateTimeOffset? nowUtc = null)
    {
        var utc = nowUtc ?? DateTimeOffset.UtcNow;
        var dhakaTime = TimeZoneInfo.ConvertTime(utc, BangladeshTimeZone);
        return DateOnly.FromDateTime(dhakaTime.DateTime);
    }
}
