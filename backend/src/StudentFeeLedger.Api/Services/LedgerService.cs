using System.Collections.Concurrent;
using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using StudentFeeLedger.Api.Contracts;
using StudentFeeLedger.Api.Data;
using StudentFeeLedger.Api.Domain;

namespace StudentFeeLedger.Api.Services;

public sealed class LedgerService
{
    private const string BranchesCacheKey = "cache:branches:v1";
    private const string ProgramsCacheKey = "cache:programs:v1";
    private static readonly TimeSpan CatalogCacheTtl = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan IdempotencyTtl = TimeSpan.FromHours(24);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    // Used only when running against EF InMemory provider in unit tests (PostgreSQL uses row-level FOR UPDATE locks).
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> InMemoryStudentLocks = new();
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> InMemoryBranchCounterLocks = new();

    private readonly AppDbContext _db;
    private readonly ICacheService _cache;
    private readonly ILogger<LedgerService> _logger;

    public LedgerService(AppDbContext db, ICacheService cache, ILogger<LedgerService> logger)
    {
        _db = db;
        _cache = cache;
        _logger = logger;
    }

    public async Task<BranchDto> CreateBranchAsync(CreateBranchRequest req, CancellationToken ct = default)
    {
        string name = req.Name.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new BadRequestException("Branch name is required.");
        }

        bool nameExists = await _db.Branches.AnyAsync(b => b.Name.ToLower() == name.ToLower(), ct);
        if (nameExists)
        {
            throw new ConflictException($"Branch '{name}' already exists.");
        }

        int prefix;
        if (!string.IsNullOrWhiteSpace(req.Code))
        {
            string trimmedCode = req.Code.Trim();
            if (!int.TryParse(trimmedCode, out prefix) || prefix < 1 || prefix > 999)
            {
                throw new BadRequestException("Branch code must be a number between 001 and 999.");
            }
        }
        else
        {
            int maxPrefix = await _db.Branches.Select(b => (int?)b.BranchPrefix).MaxAsync(ct) ?? 0;
            prefix = maxPrefix + 1;
            if (prefix > 999)
            {
                throw new UnprocessableEntityException("Maximum branch code limit (999) reached.");
            }
        }

        string code = prefix.ToString("D3");
        bool codeExists = await _db.Branches.AnyAsync(b => b.BranchPrefix == prefix || b.Code == code, ct);
        if (codeExists)
        {
            throw new ConflictException($"Branch code '{code}' is already in use.");
        }

        var now = DateTimeOffset.UtcNow;
        var branch = new Branch
        {
            Id = Guid.NewGuid(),
            Name = name,
            Code = code,
            BranchPrefix = prefix,
            CreatedAt = now,
            ReceiptCounter = new BranchReceiptCounter
            {
                LastSequence = 0
            }
        };
        branch.ReceiptCounter.BranchId = branch.Id;

        _db.Branches.Add(branch);
        await _db.SaveChangesAsync(ct);

        await _cache.RemoveAsync(BranchesCacheKey, ct);

        return new BranchDto(branch.Id, branch.Name, branch.Code, branch.BranchPrefix, branch.CreatedAt);
    }

    public async Task<List<BranchDto>> GetBranchesAsync(CancellationToken ct = default)
    {
        var cached = await _cache.GetAsync<List<BranchDto>>(BranchesCacheKey, ct);
        if (cached is not null)
        {
            return cached;
        }

        var branches = await _db.Branches
            .AsNoTracking()
            .OrderBy(b => b.BranchPrefix)
            .Select(b => new BranchDto(b.Id, b.Name, b.Code, b.BranchPrefix, b.CreatedAt))
            .ToListAsync(ct);

        await _cache.SetAsync(BranchesCacheKey, branches, CatalogCacheTtl, ct);
        return branches;
    }

    public async Task<ProgramDto> CreateProgramAsync(CreateProgramRequest req, CancellationToken ct = default)
    {
        string programName = req.Name.Trim();
        if (string.IsNullOrWhiteSpace(programName))
        {
            throw new BadRequestException("Program name is required.");
        }

        if (req.Courses is null || req.Courses.Count == 0)
        {
            throw new BadRequestException("At least one course is required for a program.");
        }

        bool programExists = await _db.Programs.AnyAsync(p => p.Name.ToLower() == programName.ToLower(), ct);
        if (programExists)
        {
            throw new ConflictException($"Program '{programName}' already exists.");
        }

        var seenCourseNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var now = DateTimeOffset.UtcNow;
        var programId = Guid.NewGuid();
        var courses = new List<Course>();

        foreach (var item in req.Courses)
        {
            string courseName = item.Name.Trim();
            if (string.IsNullOrWhiteSpace(courseName))
            {
                throw new BadRequestException("Course name cannot be empty.");
            }
            if (item.Fee < 0)
            {
                throw new BadRequestException($"Course '{courseName}' fee cannot be negative.");
            }
            if (!seenCourseNames.Add(courseName))
            {
                throw new BadRequestException($"Duplicate course name '{courseName}' within the same program.");
            }

            courses.Add(new Course
            {
                Id = Guid.NewGuid(),
                ProgramId = programId,
                Name = courseName,
                CurrentFee = item.Fee,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        var program = new ProgramEntity
        {
            Id = programId,
            Name = programName,
            CreatedAt = now,
            Courses = courses
        };

        _db.Programs.Add(program);
        await _db.SaveChangesAsync(ct);

        await _cache.RemoveAsync(ProgramsCacheKey, ct);

        return new ProgramDto(
            program.Id,
            program.Name,
            program.CreatedAt,
            program.Courses.OrderBy(c => c.Name)
                .Select(c => new CourseDto(c.Id, c.ProgramId, c.Name, c.CurrentFee, c.UpdatedAt))
                .ToList());
    }

    public async Task<List<ProgramDto>> GetProgramsAsync(CancellationToken ct = default)
    {
        var cached = await _cache.GetAsync<List<ProgramDto>>(ProgramsCacheKey, ct);
        if (cached is not null)
        {
            return cached;
        }

        var programs = await _db.Programs
            .AsNoTracking()
            .Include(p => p.Courses)
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => new ProgramDto(
                p.Id,
                p.Name,
                p.CreatedAt,
                p.Courses
                    .OrderBy(c => c.Name)
                    .Select(c => new CourseDto(c.Id, c.ProgramId, c.Name, c.CurrentFee, c.UpdatedAt))
                    .ToList()))
            .ToListAsync(ct);

        await _cache.SetAsync(ProgramsCacheKey, programs, CatalogCacheTtl, ct);
        return programs;
    }

    public async Task<CourseDto> UpdateCourseFeeAsync(Guid courseId, UpdateCourseFeeRequest req, CancellationToken ct = default)
    {
        if (req.Fee < 0)
        {
            throw new BadRequestException("Course fee cannot be negative.");
        }

        var course = await _db.Courses.FirstOrDefaultAsync(c => c.Id == courseId, ct);
        if (course is null)
        {
            throw new NotFoundException("Course not found.");
        }

        course.CurrentFee = req.Fee;
        course.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _cache.RemoveAsync(ProgramsCacheKey, ct);

        return new CourseDto(course.Id, course.ProgramId, course.Name, course.CurrentFee, course.UpdatedAt);
    }

    public async Task<StudentDetailsDto> AdmitStudentAsync(AdmitStudentRequest req, CancellationToken ct = default)
    {
        string name = req.Name.Trim();
        string mobile = req.Mobile.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new BadRequestException("Student name is required.");
        }
        if (string.IsNullOrWhiteSpace(mobile))
        {
            throw new BadRequestException("Mobile number is required.");
        }
        if (!LedgerMath.IsValidDiscountPercent(req.DiscountPercent))
        {
            throw new BadRequestException("Discount percent must be between 0 and 100 with at most 2 decimal places.");
        }

        var distinctCourseIds = req.CourseIds.Distinct().ToList();
        if (distinctCourseIds.Count == 0)
        {
            throw new BadRequestException("At least one course must be selected.");
        }

        var program = await _db.Programs
            .AsNoTracking()
            .Include(p => p.Courses)
            .FirstOrDefaultAsync(p => p.Id == req.ProgramId, ct);
        if (program is null)
        {
            throw new NotFoundException("Selected program does not exist.");
        }

        Branch? branch = null;
        if (req.BranchId.HasValue)
        {
            branch = await _db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == req.BranchId.Value, ct);
            if (branch is null)
            {
                throw new NotFoundException("Selected branch does not exist.");
            }
        }

        var programCourseMap = program.Courses.ToDictionary(c => c.Id);
        var selectedCourses = new List<CourseFeeInput>(distinctCourseIds.Count);
        foreach (var cid in distinctCourseIds)
        {
            if (!programCourseMap.TryGetValue(cid, out var course))
            {
                throw new BadRequestException($"Course '{cid}' does not belong to program '{program.Name}'.");
            }
            selectedCourses.Add(new CourseFeeInput(course.Id, course.Name, course.CurrentFee));
        }

        long totalFee = selectedCourses.Sum(c => c.Fee);
        long totalDiscount = LedgerMath.CalculateTotalDiscount(totalFee, req.DiscountPercent);
        long totalPayable = totalFee - totalDiscount;
        var allocations = LedgerMath.AllocateCourseWiseAmounts(selectedCourses, req.DiscountPercent);

        var studentId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var student = new Student
        {
            Id = studentId,
            Name = name,
            Mobile = mobile,
            ProgramId = program.Id,
            BranchId = branch?.Id,
            DiscountPercent = req.DiscountPercent,
            TotalFee = totalFee,
            TotalDiscount = totalDiscount,
            TotalPayable = totalPayable,
            CreatedAt = now,
            Courses = allocations.Select(a => new StudentCourse
            {
                Id = Guid.NewGuid(),
                StudentId = studentId,
                CourseId = a.CourseId,
                CourseNameSnapshot = a.CourseName,
                FeeAtEnrollment = a.FeeAtEnrollment,
                AllocatedDiscount = a.AllocatedDiscount,
                NetPayable = a.NetPayable
            }).ToList()
        };

        _db.Students.Add(student);
        await _db.SaveChangesAsync(ct);

        return new StudentDetailsDto(
            student.Id,
            student.Name,
            student.Mobile,
            program.Id,
            program.Name,
            branch?.Id,
            branch?.Name,
            student.DiscountPercent,
            student.TotalFee,
            student.TotalDiscount,
            student.TotalPayable,
            0,
            student.TotalPayable,
            student.CreatedAt,
            student.Courses.Select(sc => new StudentCourseBreakdownDto(
                sc.CourseId,
                sc.CourseNameSnapshot,
                sc.FeeAtEnrollment,
                sc.AllocatedDiscount,
                sc.NetPayable)).ToList(),
            new List<PaymentDto>());
    }

    public async Task<List<StudentSummaryDto>> GetStudentsAsync(string? search, CancellationToken ct = default)
    {
        var query = _db.Students
            .AsNoTracking()
            .Include(s => s.Program)
            .Include(s => s.Branch)
            .Include(s => s.Payments)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            string term = search.Trim();
            if (_db.Database.IsRelational())
            {
                query = query.Where(s =>
                    EF.Functions.ILike(s.Name, $"%{term}%") ||
                    EF.Functions.ILike(s.Mobile, $"%{term}%"));
            }
            else
            {
                query = query.Where(s =>
                    s.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    s.Mobile.Contains(term, StringComparison.OrdinalIgnoreCase));
            }
        }

        var students = await query
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync(ct);

        return students.Select(s =>
        {
            long totalPaid = s.Payments.Where(p => !p.IsReversed).Sum(p => p.Amount);
            long due = s.TotalPayable - totalPaid;
            return new StudentSummaryDto(
                s.Id,
                s.Name,
                s.Mobile,
                s.ProgramId,
                s.Program.Name,
                s.BranchId,
                s.Branch?.Name,
                s.DiscountPercent,
                s.TotalFee,
                s.TotalDiscount,
                s.TotalPayable,
                totalPaid,
                due,
                s.CreatedAt);
        }).ToList();
    }

    public async Task<StudentDetailsDto> GetStudentDetailsAsync(Guid studentId, CancellationToken ct = default)
    {
        var student = await _db.Students
            .AsNoTracking()
            .Include(s => s.Program)
            .Include(s => s.Branch)
            .Include(s => s.Courses)
            .Include(s => s.Payments)
                .ThenInclude(p => p.Branch)
            .FirstOrDefaultAsync(s => s.Id == studentId, ct);

        if (student is null)
        {
            throw new NotFoundException("Student not found.");
        }

        long totalPaid = student.Payments.Where(p => !p.IsReversed).Sum(p => p.Amount);
        long due = student.TotalPayable - totalPaid;

        var courses = student.Courses
            .OrderBy(c => c.CourseNameSnapshot)
            .Select(c => new StudentCourseBreakdownDto(
                c.CourseId,
                c.CourseNameSnapshot,
                c.FeeAtEnrollment,
                c.AllocatedDiscount,
                c.NetPayable))
            .ToList();

        var payments = student.Payments
            .OrderByDescending(p => p.ReceivedAt)
            .ThenByDescending(p => p.CreatedAt)
            .Select(p => new PaymentDto(
                p.Id,
                p.StudentId,
                p.BranchId,
                p.Branch.Name,
                p.Branch.Code,
                p.ReceiptNumber,
                p.Amount,
                p.ReceivedAt,
                p.CreatedAt,
                p.IsReversed,
                p.ReversedAt,
                p.ReversalReason))
            .ToList();

        return new StudentDetailsDto(
            student.Id,
            student.Name,
            student.Mobile,
            student.ProgramId,
            student.Program.Name,
            student.BranchId,
            student.Branch?.Name,
            student.DiscountPercent,
            student.TotalFee,
            student.TotalDiscount,
            student.TotalPayable,
            totalPaid,
            due,
            student.CreatedAt,
            courses,
            payments);
    }

    public async Task<PaymentDto> TakePaymentAsync(
        Guid studentId,
        TakePaymentRequest req,
        string? idempotencyKey = null,
        CancellationToken ct = default)
    {
        if (req.Amount <= 0)
        {
            throw new BadRequestException("Payment amount must be greater than 0 BDT.");
        }

        var now = DateTimeOffset.UtcNow;
        var effectiveReceivedAt = req.ReceivedAt?.ToUniversalTime() ?? now;
        if (effectiveReceivedAt > now)
        {
            throw new BadRequestException("Payment receivedAt timestamp cannot be in the future.");
        }

        string? normalizedIdemKey = string.IsNullOrWhiteSpace(idempotencyKey)
            ? null
            : $"pay:{studentId}:{idempotencyKey.Trim()}";
        string? redisResKey = normalizedIdemKey is null ? null : $"idem:res:{normalizedIdemKey}";
        string? redisLockKey = normalizedIdemKey is null ? null : $"idem:lock:{normalizedIdemKey}";

        if (normalizedIdemKey is not null)
        {
            var existing = await CheckExistingIdempotencyAsync<PaymentDto>(normalizedIdemKey, redisResKey!, ct);
            if (existing is not null) return existing;

            bool acquired = await _cache.TryAcquireInFlightAsync(redisLockKey!, TimeSpan.FromSeconds(30));
            if (!acquired)
            {
                // Brief wait in case the first request is just finishing
                await Task.Delay(150, ct);
                var retried = await CheckExistingIdempotencyAsync<PaymentDto>(normalizedIdemKey, redisResKey!, ct);
                if (retried is not null) return retried;
                throw new ConflictException("Duplicate payment request is already being processed.");
            }
        }

        try
        {
            return await ExecuteTakePaymentCoreAsync(
                studentId,
                req.BranchId,
                req.Amount,
                effectiveReceivedAt,
                now,
                normalizedIdemKey,
                redisResKey,
                ct);
        }
        finally
        {
            if (redisLockKey is not null)
            {
                await _cache.ReleaseInFlightAsync(redisLockKey);
            }
        }
    }

    private async Task<PaymentDto> ExecuteTakePaymentCoreAsync(
        Guid studentId,
        Guid branchId,
        long amount,
        DateTimeOffset receivedAt,
        DateTimeOffset now,
        string? normalizedIdemKey,
        string? redisResKey,
        CancellationToken ct)
    {
        bool isRelational = _db.Database.IsRelational();
        SemaphoreSlim? memStudentLock = null;
        IDbContextTransaction? tx = null;

        if (isRelational)
        {
            tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        }
        else
        {
            memStudentLock = InMemoryStudentLocks.GetOrAdd(studentId, _ => new SemaphoreSlim(1, 1));
            await memStudentLock.WaitAsync(ct);
        }

        try
        {
            // Re-check DB idempotency inside transaction
            if (normalizedIdemKey is not null)
            {
                var dbIdem = await _db.IdempotencyRecords.AsNoTracking()
                    .FirstOrDefaultAsync(r => r.Key == normalizedIdemKey, ct);
                if (dbIdem is not null)
                {
                    var replay = JsonSerializer.Deserialize<PaymentDto>(dbIdem.ResponseJson, JsonOptions)!;
                    if (redisResKey is not null)
                    {
                        await _cache.SetIdempotencyResultAsync(redisResKey, new CachedIdempotencyResult(dbIdem.StatusCode, dbIdem.ResponseJson), IdempotencyTtl);
                    }
                    return replay;
                }
            }

            // 1. Lock student row FIRST (consistent lock order prevents deadlocks)
            if (isRelational)
            {
                var lockedIds = await _db.Database
                    .SqlQuery<Guid>($"SELECT \"Id\" AS \"Value\" FROM students WHERE \"Id\" = {studentId} FOR UPDATE")
                    .ToListAsync(ct);
                if (lockedIds.Count == 0)
                {
                    throw new NotFoundException("Student not found.");
                }
            }

            var student = await _db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.Id == studentId, ct);
            if (student is null)
            {
                throw new NotFoundException("Student not found.");
            }

            var branch = await _db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == branchId, ct);
            if (branch is null)
            {
                throw new NotFoundException("Branch not found.");
            }

            // 2. Calculate current due inside the locked student transaction
            long totalPaid = await _db.Payments
                .Where(p => p.StudentId == studentId && !p.IsReversed)
                .SumAsync(p => (long?)p.Amount, ct) ?? 0L;
            long due = student.TotalPayable - totalPaid;

            if (amount > due)
            {
                throw new UnprocessableEntityException(
                    $"Payment amount ({amount} BDT) exceeds remaining due ({due} BDT).");
            }

            // 3. ONLY after all validations pass, atomically increment branch receipt counter (gapless)
            long nextSeq = await IncrementBranchReceiptSequenceAsync(branch.Id, isRelational, ct);
            string receiptNumber = LedgerMath.FormatReceiptNumber(branch.BranchPrefix, nextSeq);

            var payment = new Payment
            {
                Id = Guid.NewGuid(),
                StudentId = studentId,
                BranchId = branch.Id,
                ReceiptNumber = receiptNumber,
                Amount = amount,
                ReceivedAt = receivedAt,
                CreatedAt = now,
                IsReversed = false
            };

            _db.Payments.Add(payment);

            var dto = new PaymentDto(
                payment.Id,
                payment.StudentId,
                branch.Id,
                branch.Name,
                branch.Code,
                payment.ReceiptNumber,
                payment.Amount,
                payment.ReceivedAt,
                payment.CreatedAt,
                payment.IsReversed,
                payment.ReversedAt,
                payment.ReversalReason);

            if (normalizedIdemKey is not null)
            {
                string json = JsonSerializer.Serialize(dto, JsonOptions);
                _db.IdempotencyRecords.Add(new IdempotencyRecord
                {
                    Key = normalizedIdemKey,
                    Operation = "TAKE_PAYMENT",
                    StatusCode = 201,
                    ResponseJson = json,
                    CreatedAt = now
                });
            }

            await _db.SaveChangesAsync(ct);

            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }

            if (redisResKey is not null)
            {
                string json = JsonSerializer.Serialize(dto, JsonOptions);
                await _cache.SetIdempotencyResultAsync(redisResKey, new CachedIdempotencyResult(201, json), IdempotencyTtl);
            }

            return dto;
        }
        catch
        {
            if (tx is not null)
            {
                await tx.RollbackAsync(CancellationToken.None);
            }
            throw;
        }
        finally
        {
            if (tx is not null)
            {
                await tx.DisposeAsync();
            }
            memStudentLock?.Release();
        }
    }

    private async Task<long> IncrementBranchReceiptSequenceAsync(Guid branchId, bool isRelational, CancellationToken ct)
    {
        if (isRelational)
        {
            var conn = _db.Database.GetDbConnection();
            if (conn.State != ConnectionState.Open)
            {
                await conn.OpenAsync(ct);
            }

            await using var cmd = conn.CreateCommand();
            cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
            cmd.CommandText =
                "UPDATE branch_receipt_counters SET \"LastSequence\" = \"LastSequence\" + 1 WHERE \"BranchId\" = @branchId RETURNING \"LastSequence\"";
            var param = cmd.CreateParameter();
            param.ParameterName = "@branchId";
            param.Value = branchId;
            cmd.Parameters.Add(param);

            var scalar = await cmd.ExecuteScalarAsync(ct);
            if (scalar is null || scalar == DBNull.Value)
            {
                throw new InvalidOperationException($"Receipt counter missing for branch {branchId}.");
            }
            return Convert.ToInt64(scalar);
        }

        var memBranchLock = InMemoryBranchCounterLocks.GetOrAdd(branchId, _ => new SemaphoreSlim(1, 1));
        await memBranchLock.WaitAsync(ct);
        try
        {
            var counter = await _db.BranchReceiptCounters.FirstOrDefaultAsync(c => c.BranchId == branchId, ct);
            if (counter is null)
            {
                throw new InvalidOperationException($"Receipt counter missing for branch {branchId}.");
            }
            counter.LastSequence += 1;
            return counter.LastSequence;
        }
        finally
        {
            memBranchLock.Release();
        }
    }

    public async Task<PaymentDto> ReversePaymentAsync(
        Guid paymentId,
        ReversePaymentRequest req,
        string? idempotencyKey = null,
        CancellationToken ct = default)
    {
        string reason = req.Reason.Trim();
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new BadRequestException("Reversal reason is required.");
        }

        string? normalizedIdemKey = string.IsNullOrWhiteSpace(idempotencyKey)
            ? null
            : $"rev:{paymentId}:{idempotencyKey.Trim()}";
        string? redisResKey = normalizedIdemKey is null ? null : $"idem:res:{normalizedIdemKey}";
        string? redisLockKey = normalizedIdemKey is null ? null : $"idem:lock:{normalizedIdemKey}";

        if (normalizedIdemKey is not null)
        {
            var existing = await CheckExistingIdempotencyAsync<PaymentDto>(normalizedIdemKey, redisResKey!, ct);
            if (existing is not null) return existing;

            bool acquired = await _cache.TryAcquireInFlightAsync(redisLockKey!, TimeSpan.FromSeconds(30));
            if (!acquired)
            {
                await Task.Delay(150, ct);
                var retried = await CheckExistingIdempotencyAsync<PaymentDto>(normalizedIdemKey, redisResKey!, ct);
                if (retried is not null) return retried;
                throw new ConflictException("Duplicate reversal request is already being processed.");
            }
        }

        try
        {
            return await ExecuteReversePaymentCoreAsync(paymentId, reason, normalizedIdemKey, redisResKey, ct);
        }
        finally
        {
            if (redisLockKey is not null)
            {
                await _cache.ReleaseInFlightAsync(redisLockKey);
            }
        }
    }

    private async Task<PaymentDto> ExecuteReversePaymentCoreAsync(
        Guid paymentId,
        string reason,
        string? normalizedIdemKey,
        string? redisResKey,
        CancellationToken ct)
    {
        var paymentInfo = await _db.Payments.AsNoTracking()
            .Where(p => p.Id == paymentId)
            .Select(p => new { p.Id, p.StudentId })
            .FirstOrDefaultAsync(ct);

        if (paymentInfo is null)
        {
            throw new NotFoundException("Payment not found.");
        }

        bool isRelational = _db.Database.IsRelational();
        SemaphoreSlim? memStudentLock = null;
        IDbContextTransaction? tx = null;

        if (isRelational)
        {
            tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        }
        else
        {
            memStudentLock = InMemoryStudentLocks.GetOrAdd(paymentInfo.StudentId, _ => new SemaphoreSlim(1, 1));
            await memStudentLock.WaitAsync(ct);
        }

        try
        {
            if (normalizedIdemKey is not null)
            {
                var dbIdem = await _db.IdempotencyRecords.AsNoTracking()
                    .FirstOrDefaultAsync(r => r.Key == normalizedIdemKey, ct);
                if (dbIdem is not null)
                {
                    var replay = JsonSerializer.Deserialize<PaymentDto>(dbIdem.ResponseJson, JsonOptions)!;
                    if (redisResKey is not null)
                    {
                        await _cache.SetIdempotencyResultAsync(redisResKey, new CachedIdempotencyResult(dbIdem.StatusCode, dbIdem.ResponseJson), IdempotencyTtl);
                    }
                    return replay;
                }
            }

            if (isRelational)
            {
                // Lock student row to serialize concurrent payments and reversals for the same student
                await _db.Database
                    .SqlQuery<Guid>($"SELECT \"Id\" AS \"Value\" FROM students WHERE \"Id\" = {paymentInfo.StudentId} FOR UPDATE")
                    .ToListAsync(ct);
            }

            var payment = await _db.Payments
                .Include(p => p.Branch)
                .FirstOrDefaultAsync(p => p.Id == paymentId, ct);

            if (payment is null)
            {
                throw new NotFoundException("Payment not found.");
            }

            if (payment.IsReversed)
            {
                throw new ConflictException($"Receipt '{payment.ReceiptNumber}' has already been reversed.");
            }

            var now = DateTimeOffset.UtcNow;
            payment.IsReversed = true;
            payment.ReversedAt = now;
            payment.ReversalReason = reason;

            var dto = new PaymentDto(
                payment.Id,
                payment.StudentId,
                payment.BranchId,
                payment.Branch.Name,
                payment.Branch.Code,
                payment.ReceiptNumber,
                payment.Amount,
                payment.ReceivedAt,
                payment.CreatedAt,
                payment.IsReversed,
                payment.ReversedAt,
                payment.ReversalReason);

            if (normalizedIdemKey is not null)
            {
                string json = JsonSerializer.Serialize(dto, JsonOptions);
                _db.IdempotencyRecords.Add(new IdempotencyRecord
                {
                    Key = normalizedIdemKey,
                    Operation = "REVERSE_PAYMENT",
                    StatusCode = 200,
                    ResponseJson = json,
                    CreatedAt = now
                });
            }

            await _db.SaveChangesAsync(ct);

            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }

            if (redisResKey is not null)
            {
                string json = JsonSerializer.Serialize(dto, JsonOptions);
                await _cache.SetIdempotencyResultAsync(redisResKey, new CachedIdempotencyResult(200, json), IdempotencyTtl);
            }

            return dto;
        }
        catch
        {
            if (tx is not null)
            {
                await tx.RollbackAsync(CancellationToken.None);
            }
            throw;
        }
        finally
        {
            if (tx is not null)
            {
                await tx.DisposeAsync();
            }
            memStudentLock?.Release();
        }
    }

    public async Task<DailyCollectionReportDto> GetDailyCollectionReportAsync(
        Guid branchId,
        DateOnly date,
        CancellationToken ct = default)
    {
        var branch = await _db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == branchId, ct);
        if (branch is null)
        {
            throw new NotFoundException("Branch not found.");
        }

        var (startUtc, endUtc) = LedgerMath.GetBangladeshDateRangeUtc(date);

        var dayPayments = await _db.Payments
            .AsNoTracking()
            .Include(p => p.Student)
            .Where(p => p.BranchId == branchId && p.ReceivedAt >= startUtc && p.ReceivedAt < endUtc)
            .OrderBy(p => p.ReceivedAt)
            .ThenBy(p => p.ReceiptNumber)
            .ToListAsync(ct);

        var dayReversals = await _db.Payments
            .AsNoTracking()
            .Include(p => p.Student)
            .Where(p => p.BranchId == branchId && p.IsReversed && p.ReversedAt >= startUtc && p.ReversedAt < endUtc)
            .OrderBy(p => p.ReversedAt)
            .ThenBy(p => p.ReceiptNumber)
            .ToListAsync(ct);

        long totalCollected = dayPayments.Sum(p => p.Amount);
        long totalReversed = dayReversals.Sum(p => p.Amount);
        long netCollection = totalCollected - totalReversed;

        return new DailyCollectionReportDto(
            branch.Id,
            branch.Name,
            branch.Code,
            date.ToString("yyyy-MM-dd"),
            "Asia/Dhaka (UTC+06:00)",
            totalCollected,
            totalReversed,
            netCollection,
            dayPayments.Count,
            dayReversals.Count,
            dayPayments.Select(p => new CollectionPaymentItemDto(
                p.Id,
                p.ReceiptNumber,
                p.StudentId,
                p.Student.Name,
                p.Student.Mobile,
                p.Amount,
                p.ReceivedAt,
                p.IsReversed)).ToList(),
            dayReversals.Select(p => new CollectionReversalItemDto(
                p.Id,
                p.ReceiptNumber,
                p.StudentId,
                p.Student.Name,
                p.Amount,
                p.ReceivedAt,
                p.ReversedAt!.Value,
                p.ReversalReason ?? string.Empty)).ToList());
    }

    public async Task<BranchDueReportDto> GetBranchDueReportAsync(Guid branchId, CancellationToken ct = default)
    {
        var branch = await _db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == branchId, ct);
        if (branch is null)
        {
            throw new NotFoundException("Branch not found.");
        }

        var students = await _db.Students
            .AsNoTracking()
            .Include(s => s.Program)
            .Include(s => s.Payments)
            .Where(s => s.BranchId == branchId)
            .ToListAsync(ct);

        var programBreakdown = students
            .GroupBy(s => new { s.ProgramId, ProgramName = s.Program.Name })
            .Select(g =>
            {
                long payable = g.Sum(s => s.TotalPayable);
                long paid = g.Sum(s => s.Payments.Where(p => !p.IsReversed).Sum(p => p.Amount));
                return new ProgramDueBreakdownDto(
                    g.Key.ProgramId,
                    g.Key.ProgramName,
                    g.Count(),
                    payable,
                    paid,
                    payable - paid);
            })
            .OrderByDescending(p => p.TotalDue)
            .ThenBy(p => p.ProgramName)
            .ToList();

        long totalPayable = programBreakdown.Sum(p => p.TotalPayable);
        long totalPaid = programBreakdown.Sum(p => p.TotalPaid);

        return new BranchDueReportDto(
            branch.Id,
            branch.Name,
            branch.Code,
            students.Count,
            totalPayable,
            totalPaid,
            totalPayable - totalPaid,
            programBreakdown);
    }

    private async Task<T?> CheckExistingIdempotencyAsync<T>(string dbKey, string redisKey, CancellationToken ct)
    {
        var cached = await _cache.GetIdempotencyResultAsync(redisKey);
        if (cached is not null)
        {
            _logger.LogDebug("Idempotency cache hit for {Key}", dbKey);
            return JsonSerializer.Deserialize<T>(cached.ResponseJson, JsonOptions);
        }

        var dbRecord = await _db.IdempotencyRecords.AsNoTracking().FirstOrDefaultAsync(r => r.Key == dbKey, ct);
        if (dbRecord is not null)
        {
            await _cache.SetIdempotencyResultAsync(redisKey, new CachedIdempotencyResult(dbRecord.StatusCode, dbRecord.ResponseJson), IdempotencyTtl);
            return JsonSerializer.Deserialize<T>(dbRecord.ResponseJson, JsonOptions);
        }

        return default;
    }
}
