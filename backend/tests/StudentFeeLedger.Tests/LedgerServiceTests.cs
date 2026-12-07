using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using StudentFeeLedger.Api.Contracts;
using StudentFeeLedger.Api.Data;
using StudentFeeLedger.Api.Services;

namespace StudentFeeLedger.Tests;

internal sealed class FakeCacheService : ICacheService
{
    private readonly ConcurrentDictionary<string, object> _store = new();
    private readonly ConcurrentDictionary<string, CachedIdempotencyResult> _idem = new();
    private readonly ConcurrentDictionary<string, bool> _inFlight = new();

    public int SetCount { get; private set; }
    public int RemoveCount { get; private set; }

    public Task<T?> GetAsync<T>(string key, CancellationToken ct = default)
    {
        if (_store.TryGetValue(key, out var val) && val is T typed)
        {
            return Task.FromResult<T?>(typed);
        }
        return Task.FromResult<T?>(default);
    }

    public Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct = default)
    {
        if (value is not null)
        {
            _store[key] = value;
            SetCount++;
        }
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string key, CancellationToken ct = default)
    {
        _store.TryRemove(key, out _);
        RemoveCount++;
        return Task.CompletedTask;
    }

    public Task<bool> TryAcquireInFlightAsync(string key, TimeSpan ttl)
        => Task.FromResult(_inFlight.TryAdd(key, true));

    public Task ReleaseInFlightAsync(string key)
    {
        _inFlight.TryRemove(key, out _);
        return Task.CompletedTask;
    }

    public Task<CachedIdempotencyResult?> GetIdempotencyResultAsync(string key)
        => Task.FromResult(_idem.TryGetValue(key, out var res) ? res : null);

    public Task SetIdempotencyResultAsync(string key, CachedIdempotencyResult result, TimeSpan ttl)
    {
        _idem[key] = result;
        return Task.CompletedTask;
    }
}

public class LedgerServiceTests
{
    private static (AppDbContext Db, FakeCacheService Cache, LedgerService Service, DbContextOptions<AppDbContext> Options) CreateHarness()
    {
        var dbName = $"LedgerTest_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;

        var db = new AppDbContext(options);
        db.Database.EnsureCreated();
        var cache = new FakeCacheService();
        var service = new LedgerService(db, cache, NullLogger<LedgerService>.Instance);
        return (db, cache, service, options);
    }

    [Fact]
    public async Task CourseFeeUpdate_DoesNotAffectAlreadyEnrolledStudent()
    {
        var (db, _, service, _) = CreateHarness();
        await using var _ = db;

        var branch = await service.CreateBranchAsync(new CreateBranchRequest("Dhaka Main"));
        var program = await service.CreateProgramAsync(new CreateProgramRequest(
            "Web Development - Spring 2027",
            new List<CreateProgramCourseItem>
            {
                new("Frontend", 10000),
                new("Backend", 12000)
            }));

        var frontendId = program.Courses.First(c => c.Name == "Frontend").Id;
        var backendId = program.Courses.First(c => c.Name == "Backend").Id;

        var studentBefore = await service.AdmitStudentAsync(new AdmitStudentRequest(
            "Rahim", "01711111111", program.Id, new List<Guid> { frontendId, backendId }, 15m, branch.Id));

        Assert.Equal(22000, studentBefore.TotalFee);
        Assert.Equal(3300, studentBefore.TotalDiscount);
        Assert.Equal(18700, studentBefore.TotalPayable);

        // Increase Frontend fee from 10000 to 15000
        await service.UpdateCourseFeeAsync(frontendId, new UpdateCourseFeeRequest(15000));

        // Existing student numbers remain frozen
        var fetchedOld = await service.GetStudentDetailsAsync(studentBefore.Id);
        Assert.Equal(22000, fetchedOld.TotalFee);
        Assert.Equal(18700, fetchedOld.TotalPayable);
        Assert.Equal(18700, fetchedOld.Due);

        // New student gets the updated fee
        var studentAfter = await service.AdmitStudentAsync(new AdmitStudentRequest(
            "Karim", "01722222222", program.Id, new List<Guid> { frontendId }, 0m, branch.Id));
        Assert.Equal(15000, studentAfter.TotalPayable);
    }

    [Fact]
    public async Task FailedPayment_Overpayment_Returns422_AndDoesNotSkipReceiptNumber()
    {
        var (db, _, service, _) = CreateHarness();
        await using var _ = db;

        var branch = await service.CreateBranchAsync(new CreateBranchRequest("Chattogram"));
        var program = await service.CreateProgramAsync(new CreateProgramRequest(
            "Full Stack", new List<CreateProgramCourseItem> { new("Core", 5000) }));

        var student = await service.AdmitStudentAsync(new AdmitStudentRequest(
            "Nadia", "01811111111", program.Id, new List<Guid> { program.Courses[0].Id }, 0m, branch.Id));

        var p1 = await service.TakePaymentAsync(student.Id, new TakePaymentRequest(branch.Id, 2000));
        Assert.Equal("0010000001", p1.ReceiptNumber);

        // Attempt overpayment (remaining due is 3000)
        await Assert.ThrowsAsync<UnprocessableEntityException>(() =>
            service.TakePaymentAsync(student.Id, new TakePaymentRequest(branch.Id, 3500)));

        // Next valid payment MUST get 0010000002 (no gap!)
        var p2 = await service.TakePaymentAsync(student.Id, new TakePaymentRequest(branch.Id, 3000));
        Assert.Equal("0010000002", p2.ReceiptNumber);

        var details = await service.GetStudentDetailsAsync(student.Id);
        Assert.Equal(5000, details.TotalPaid);
        Assert.Equal(0, details.Due);
    }

    [Fact]
    public async Task Reversal_RestoresDue_PreventsDoubleReversal409_AndNeverReusesReceiptNumber()
    {
        var (db, _, service, _) = CreateHarness();
        await using var _ = db;

        var branch = await service.CreateBranchAsync(new CreateBranchRequest("Rajshahi"));
        var program = await service.CreateProgramAsync(new CreateProgramRequest(
            "Data Science", new List<CreateProgramCourseItem> { new("Python", 4000) }));

        var student = await service.AdmitStudentAsync(new AdmitStudentRequest(
            "Tariq", "01911111111", program.Id, new List<Guid> { program.Courses[0].Id }, 0m, branch.Id));

        var p1 = await service.TakePaymentAsync(student.Id, new TakePaymentRequest(branch.Id, 4000));
        Assert.Equal("0010000001", p1.ReceiptNumber);

        var reversed = await service.ReversePaymentAsync(p1.Id, new ReversePaymentRequest("Wrong amount entered"));
        Assert.True(reversed.IsReversed);
        Assert.Equal("Wrong amount entered", reversed.ReversalReason);

        // Second reversal must throw 409 Conflict
        await Assert.ThrowsAsync<ConflictException>(() =>
            service.ReversePaymentAsync(p1.Id, new ReversePaymentRequest("Retry")));

        // Subsequent payment gets 0010000002 (never reuses 0010000001)
        var p2 = await service.TakePaymentAsync(student.Id, new TakePaymentRequest(branch.Id, 2500));
        Assert.Equal("0010000002", p2.ReceiptNumber);

        var details = await service.GetStudentDetailsAsync(student.Id);
        Assert.Equal(2500, details.TotalPaid);
        Assert.Equal(1500, details.Due);
    }

    [Fact]
    public async Task FutureReceivedAt_IsRejected()
    {
        var (db, _, service, _) = CreateHarness();
        await using var _ = db;

        var branch = await service.CreateBranchAsync(new CreateBranchRequest("Sylhet"));
        var program = await service.CreateProgramAsync(new CreateProgramRequest(
            "Cloud", new List<CreateProgramCourseItem> { new("AWS", 6000) }));
        var student = await service.AdmitStudentAsync(new AdmitStudentRequest(
            "Sadia", "01611111111", program.Id, new List<Guid> { program.Courses[0].Id }, 0m, branch.Id));

        await Assert.ThrowsAsync<BadRequestException>(() =>
            service.TakePaymentAsync(student.Id, new TakePaymentRequest(branch.Id, 1000, DateTimeOffset.UtcNow.AddMinutes(5))));
    }

    [Fact]
    public async Task DailyCollectionReport_UsesBangladeshDay_AndKeepsPriorDayImmutableOnLaterReversal()
    {
        var (db, _, service, _) = CreateHarness();
        await using var _ = db;

        var branch = await service.CreateBranchAsync(new CreateBranchRequest("Khulna"));
        var program = await service.CreateProgramAsync(new CreateProgramRequest(
            "Security", new List<CreateProgramCourseItem> { new("AppSec", 5000) }));
        var student = await service.AdmitStudentAsync(new AdmitStudentRequest(
            "Farhan", "01511111111", program.Id, new List<Guid> { program.Courses[0].Id }, 0m, branch.Id));

        // 2026-12-01 23:30:00 +06:00 == 2026-12-01 17:30:00 UTC (must belong to 2026-12-01 in Asia/Dhaka)
        var day1Timestamp = new DateTimeOffset(2026, 12, 1, 23, 30, 0, TimeSpan.FromHours(6));
        var p1 = await service.TakePaymentAsync(student.Id, new TakePaymentRequest(branch.Id, 1500, day1Timestamp));

        // Reverse today (different calendar day from 2026-12-01)
        await service.ReversePaymentAsync(p1.Id, new ReversePaymentRequest("Bank mismatch"));

        var dec1Report = await service.GetDailyCollectionReportAsync(branch.Id, new DateOnly(2026, 12, 1));
        Assert.Equal(1500, dec1Report.TotalCollected);
        Assert.Equal(0, dec1Report.TotalReversed);
        Assert.Equal(1500, dec1Report.NetCollection);

        var todayBd = student.CreatedAt.ToOffset(TimeSpan.FromHours(6));
        var todayReport = await service.GetDailyCollectionReportAsync(branch.Id, DateOnly.FromDateTime(todayBd.DateTime));
        Assert.Equal(0, todayReport.TotalCollected);
        Assert.Equal(1500, todayReport.TotalReversed);
        Assert.Equal(-1500, todayReport.NetCollection);
    }

    [Fact]
    public async Task IdempotencyKey_PreventsDuplicatePaymentOnDoubleClick()
    {
        var (db, _, service, _) = CreateHarness();
        await using var _ = db;

        var branch = await service.CreateBranchAsync(new CreateBranchRequest("Mirpur"));
        var program = await service.CreateProgramAsync(new CreateProgramRequest(
            "DevOps", new List<CreateProgramCourseItem> { new("Docker", 3000) }));
        var student = await service.AdmitStudentAsync(new AdmitStudentRequest(
            "Rafi", "01733333333", program.Id, new List<Guid> { program.Courses[0].Id }, 0m, branch.Id));

        var first = await service.TakePaymentAsync(student.Id, new TakePaymentRequest(branch.Id, 1000), "req-abc-123");
        var second = await service.TakePaymentAsync(student.Id, new TakePaymentRequest(branch.Id, 1000), "req-abc-123");

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(first.ReceiptNumber, second.ReceiptNumber);

        var details = await service.GetStudentDetailsAsync(student.Id);
        Assert.Single(details.Payments);
        Assert.Equal(1000, details.TotalPaid);
    }

    [Fact]
    public async Task ConcurrentPaymentsOnSameStudent_OnlyAllowsPaymentsUpToDue_WithGaplessReceipts()
    {
        var (db, cache, service, options) = CreateHarness();
        await using var _ = db;

        var branch = await service.CreateBranchAsync(new CreateBranchRequest("Banani"));
        var program = await service.CreateProgramAsync(new CreateProgramRequest(
            "AI", new List<CreateProgramCourseItem> { new("ML", 5000) }));
        var student = await service.AdmitStudentAsync(new AdmitStudentRequest(
            "Mina", "01744444444", program.Id, new List<Guid> { program.Courses[0].Id }, 0m, branch.Id));

        // 10 cashiers try to take 2000 BDT each concurrently against 5000 BDT due (only 2 can succeed!)
        var tasks = Enumerable.Range(0, 10).Select(async _ =>
        {
            await using var taskDb = new AppDbContext(options);
            var taskService = new LedgerService(taskDb, cache, NullLogger<LedgerService>.Instance);
            try
            {
                var p = await taskService.TakePaymentAsync(student.Id, new TakePaymentRequest(branch.Id, 2000));
                return (Success: true, Receipt: p.ReceiptNumber);
            }
            catch (UnprocessableEntityException)
            {
                return (Success: false, Receipt: string.Empty);
            }
        }).ToList();

        var results = await Task.WhenAll(tasks);
        var succeeded = results.Where(r => r.Success).Select(r => r.Receipt).OrderBy(x => x).ToList();
        var failedCount = results.Count(r => !r.Success);

        Assert.Equal(2, succeeded.Count);
        Assert.Equal(8, failedCount);
        Assert.Equal(new[] { "0010000001", "0010000002" }, succeeded);

        var details = await service.GetStudentDetailsAsync(student.Id);
        Assert.Equal(4000, details.TotalPaid);
        Assert.Equal(1000, details.Due);
    }

    [Fact]
    public async Task BranchDueReport_GroupsDueByProgram()
    {
        var (db, _, service, _) = CreateHarness();
        await using var _ = db;

        var branch = await service.CreateBranchAsync(new CreateBranchRequest("Uttara"));
        var p1 = await service.CreateProgramAsync(new CreateProgramRequest(
            "Web", new List<CreateProgramCourseItem> { new("React", 4000) }));
        var p2 = await service.CreateProgramAsync(new CreateProgramRequest(
            "Mobile", new List<CreateProgramCourseItem> { new("Flutter", 6000) }));

        var s1 = await service.AdmitStudentAsync(new AdmitStudentRequest(
            "A", "01700000001", p1.Id, new List<Guid> { p1.Courses[0].Id }, 0m, branch.Id));
        await service.AdmitStudentAsync(new AdmitStudentRequest(
            "B", "01700000002", p2.Id, new List<Guid> { p2.Courses[0].Id }, 0m, branch.Id));

        await service.TakePaymentAsync(s1.Id, new TakePaymentRequest(branch.Id, 1500));

        var report = await service.GetBranchDueReportAsync(branch.Id);
        Assert.Equal(2, report.TotalStudents);
        Assert.Equal(10000, report.TotalPayable);
        Assert.Equal(1500, report.TotalPaid);
        Assert.Equal(8500, report.TotalDue);
        Assert.Equal(2, report.Programs.Count);
    }
}
