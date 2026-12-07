using System.ComponentModel.DataAnnotations;

namespace StudentFeeLedger.Api.Contracts;

public record CreateBranchRequest(
    [Required, MinLength(2), MaxLength(120)] string Name,
    [MaxLength(3)] string? Code = null);

public record BranchDto(
    Guid Id,
    string Name,
    string Code,
    int BranchPrefix,
    DateTimeOffset CreatedAt);

public record CreateProgramCourseItem(
    [Required, MinLength(1), MaxLength(160)] string Name,
    [Range(0, long.MaxValue)] long Fee);

public record CreateProgramRequest(
    [Required, MinLength(2), MaxLength(160)] string Name,
    [Required, MinLength(1)] List<CreateProgramCourseItem> Courses);

public record CourseDto(
    Guid Id,
    Guid ProgramId,
    string Name,
    long Fee,
    DateTimeOffset UpdatedAt);

public record ProgramDto(
    Guid Id,
    string Name,
    DateTimeOffset CreatedAt,
    List<CourseDto> Courses);

public record UpdateCourseFeeRequest(
    [Range(0, long.MaxValue)] long Fee);

public record AdmitStudentRequest(
    [Required, MinLength(2), MaxLength(160)] string Name,
    [Required, MinLength(5), MaxLength(30)] string Mobile,
    [Required] Guid ProgramId,
    [Required, MinLength(1)] List<Guid> CourseIds,
    decimal DiscountPercent,
    Guid? BranchId = null);

public record StudentCourseBreakdownDto(
    Guid CourseId,
    string CourseName,
    long Fee,
    long Discount,
    long Payable);

public record StudentSummaryDto(
    Guid Id,
    string Name,
    string Mobile,
    Guid ProgramId,
    string ProgramName,
    Guid? BranchId,
    string? BranchName,
    decimal DiscountPercent,
    long TotalFee,
    long TotalDiscount,
    long TotalPayable,
    long TotalPaid,
    long Due,
    DateTimeOffset CreatedAt);

public record PaymentDto(
    Guid Id,
    Guid StudentId,
    Guid BranchId,
    string BranchName,
    string BranchCode,
    string ReceiptNumber,
    long Amount,
    DateTimeOffset ReceivedAt,
    DateTimeOffset CreatedAt,
    bool IsReversed,
    DateTimeOffset? ReversedAt,
    string? ReversalReason);

public record StudentDetailsDto(
    Guid Id,
    string Name,
    string Mobile,
    Guid ProgramId,
    string ProgramName,
    Guid? BranchId,
    string? BranchName,
    decimal DiscountPercent,
    long TotalFee,
    long TotalDiscount,
    long TotalPayable,
    long TotalPaid,
    long Due,
    DateTimeOffset CreatedAt,
    List<StudentCourseBreakdownDto> Courses,
    List<PaymentDto> Payments);

public record TakePaymentRequest(
    [Required] Guid BranchId,
    [Range(1, long.MaxValue)] long Amount,
    DateTimeOffset? ReceivedAt = null);

public record ReversePaymentRequest(
    [Required, MinLength(2), MaxLength(500)] string Reason);

public record CollectionPaymentItemDto(
    Guid PaymentId,
    string ReceiptNumber,
    Guid StudentId,
    string StudentName,
    string StudentMobile,
    long Amount,
    DateTimeOffset ReceivedAt,
    bool IsReversed);

public record CollectionReversalItemDto(
    Guid PaymentId,
    string ReceiptNumber,
    Guid StudentId,
    string StudentName,
    long Amount,
    DateTimeOffset ReceivedAt,
    DateTimeOffset ReversedAt,
    string Reason);

public record DailyCollectionReportDto(
    Guid BranchId,
    string BranchName,
    string BranchCode,
    string Date,
    string Timezone,
    long TotalCollected,
    long TotalReversed,
    long NetCollection,
    int PaymentCount,
    int ReversalCount,
    List<CollectionPaymentItemDto> Payments,
    List<CollectionReversalItemDto> Reversals);

public record ProgramDueBreakdownDto(
    Guid ProgramId,
    string ProgramName,
    int StudentCount,
    long TotalPayable,
    long TotalPaid,
    long TotalDue);

public record BranchDueReportDto(
    Guid BranchId,
    string BranchName,
    string BranchCode,
    int TotalStudents,
    long TotalPayable,
    long TotalPaid,
    long TotalDue,
    List<ProgramDueBreakdownDto> Programs);

public record ApiErrorResponse(
    string Error,
    string Message,
    int StatusCode);
