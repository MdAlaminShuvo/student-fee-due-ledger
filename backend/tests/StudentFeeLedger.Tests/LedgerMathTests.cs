using StudentFeeLedger.Api.Domain;

namespace StudentFeeLedger.Tests;

public class LedgerMathTests
{
    [Theory]
    [InlineData(500, 17.50, 88)] // 87.5 -> 88 (half away from zero)
    [InlineData(500, 17.30, 87)] // 86.5 -> 87 (NOT 86 banker's rounding!)
    [InlineData(1000, 15.00, 150)]
    [InlineData(1000, 0, 0)]
    [InlineData(1000, 100, 1000)]
    [InlineData(333, 10.00, 33)] // 33.3 -> 33
    [InlineData(335, 10.00, 34)] // 33.5 -> 34
    public void CalculateTotalDiscount_RoundsHalfUp_AwayFromZero(long totalFee, decimal discountPercent, long expected)
    {
        long actual = LedgerMath.CalculateTotalDiscount(totalFee, discountPercent);
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(15.5, true)]
    [InlineData(15.75, true)]
    [InlineData(100, true)]
    [InlineData(-0.01, false)]
    [InlineData(100.01, false)]
    [InlineData(12.345, false)]
    public void IsValidDiscountPercent_EnforcesRangeAndTwoDecimals(decimal value, bool expected)
    {
        Assert.Equal(expected, LedgerMath.IsValidDiscountPercent(value));
    }

    [Fact]
    public void AllocateCourseWiseAmounts_PreservesExactTotalDiscountAndPayable()
    {
        var courses = new List<CourseFeeInput>
        {
            new(Guid.NewGuid(), "Frontend", 575),
            new(Guid.NewGuid(), "Backend", 575),
            new(Guid.NewGuid(), "Database", 575)
        };
        // Total = 1725, 10% = 172.5 -> 173 total discount, 1552 total payable
        var allocations = LedgerMath.AllocateCourseWiseAmounts(courses, 10m);

        Assert.Equal(3, allocations.Count);
        Assert.Equal(173, allocations.Sum(a => a.AllocatedDiscount));
        Assert.Equal(1552, allocations.Sum(a => a.NetPayable));
        Assert.All(allocations, a => Assert.Equal(a.FeeAtEnrollment - a.AllocatedDiscount, a.NetPayable));
    }

    [Theory]
    [InlineData(1, 1, "0010000001")]
    [InlineData(2, 45, "0020000045")]
    [InlineData(999, 9999999, "9999999999")]
    public void FormatReceiptNumber_Produces10DigitBranchPrefixedCode(int prefix, long seq, string expected)
    {
        string receipt = LedgerMath.FormatReceiptNumber(prefix, seq);
        Assert.Equal(10, receipt.Length);
        Assert.Equal(expected, receipt);
    }

    [Fact]
    public void GetBangladeshDateRangeUtc_MapsDhakaCalendarDayToExactUtcWindow()
    {
        var date = new DateOnly(2026, 12, 7);
        var (startUtc, endUtc) = LedgerMath.GetBangladeshDateRangeUtc(date);

        // 2026-12-07 00:00:00 +06:00 == 2026-12-06 18:00:00Z
        Assert.Equal(new DateTimeOffset(2026, 12, 6, 18, 0, 0, TimeSpan.Zero), startUtc);
        Assert.Equal(new DateTimeOffset(2026, 12, 7, 18, 0, 0, TimeSpan.Zero), endUtc);
    }
}
