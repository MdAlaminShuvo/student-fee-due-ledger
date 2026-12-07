using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace StudentFeeLedger.Api.Domain;

public class Branch
{
    public Guid Id { get; set; }

    [MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 3-digit zero-padded branch code (e.g., "001", "002") embedded in 10-digit receipt numbers.
    /// </summary>
    [MaxLength(3)]
    public string Code { get; set; } = string.Empty;

    public int BranchPrefix { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public BranchReceiptCounter? ReceiptCounter { get; set; }
}

public class BranchReceiptCounter
{
    [Key]
    public Guid BranchId { get; set; }

    public long LastSequence { get; set; }

    public Branch Branch { get; set; } = null!;
}

public class ProgramEntity
{
    public Guid Id { get; set; }

    [MaxLength(160)]
    public string Name { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public List<Course> Courses { get; set; } = new();
}

public class Course
{
    public Guid Id { get; set; }

    public Guid ProgramId { get; set; }
    public ProgramEntity Program { get; set; } = null!;

    [MaxLength(160)]
    public string Name { get; set; } = string.Empty;

    public long CurrentFee { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class Student
{
    public Guid Id { get; set; }

    [MaxLength(160)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(30)]
    public string Mobile { get; set; } = string.Empty;

    public Guid ProgramId { get; set; }
    public ProgramEntity Program { get; set; } = null!;

    public Guid? BranchId { get; set; }
    public Branch? Branch { get; set; }

    [Column(TypeName = "numeric(5,2)")]
    public decimal DiscountPercent { get; set; }

    public long TotalFee { get; set; }
    public long TotalDiscount { get; set; }
    public long TotalPayable { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public List<StudentCourse> Courses { get; set; } = new();
    public List<Payment> Payments { get; set; } = new();
}

public class StudentCourse
{
    public Guid Id { get; set; }

    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public Guid CourseId { get; set; }
    public Course Course { get; set; } = null!;

    [MaxLength(160)]
    public string CourseNameSnapshot { get; set; } = string.Empty;

    public long FeeAtEnrollment { get; set; }
    public long AllocatedDiscount { get; set; }
    public long NetPayable { get; set; }
}

public class Payment
{
    public Guid Id { get; set; }

    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public Guid BranchId { get; set; }
    public Branch Branch { get; set; } = null!;

    [MaxLength(10)]
    public string ReceiptNumber { get; set; } = string.Empty;

    public long Amount { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public bool IsReversed { get; set; }
    public DateTimeOffset? ReversedAt { get; set; }

    [MaxLength(500)]
    public string? ReversalReason { get; set; }
}

public class IdempotencyRecord
{
    [Key]
    [MaxLength(160)]
    public string Key { get; set; } = string.Empty;

    [MaxLength(64)]
    public string Operation { get; set; } = string.Empty;

    public int StatusCode { get; set; }

    public string ResponseJson { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}
