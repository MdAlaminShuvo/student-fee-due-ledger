using Microsoft.EntityFrameworkCore;
using StudentFeeLedger.Api.Domain;

namespace StudentFeeLedger.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<BranchReceiptCounter> BranchReceiptCounters => Set<BranchReceiptCounter>();
    public DbSet<ProgramEntity> Programs => Set<ProgramEntity>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<StudentCourse> StudentCourses => Set<StudentCourse>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Branch>(entity =>
        {
            entity.ToTable("branches", t =>
            {
                t.HasCheckConstraint("ck_branches_prefix_range", "\"BranchPrefix\" >= 1 AND \"BranchPrefix\" <= 999");
            });
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(120);
            entity.Property(e => e.Code).IsRequired().HasMaxLength(3);
            entity.HasIndex(e => e.Name).IsUnique();
            entity.HasIndex(e => e.Code).IsUnique();
            entity.HasIndex(e => e.BranchPrefix).IsUnique();

            entity.HasOne(e => e.ReceiptCounter)
                .WithOne(c => c.Branch)
                .HasForeignKey<BranchReceiptCounter>(c => c.BranchId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BranchReceiptCounter>(entity =>
        {
            entity.ToTable("branch_receipt_counters");
            entity.HasKey(e => e.BranchId);
            entity.Property(e => e.LastSequence).IsRequired();
        });

        modelBuilder.Entity<ProgramEntity>(entity =>
        {
            entity.ToTable("programs");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(160);
            entity.HasIndex(e => e.Name).IsUnique();
        });

        modelBuilder.Entity<Course>(entity =>
        {
            entity.ToTable("courses", t =>
            {
                t.HasCheckConstraint("ck_courses_fee_non_negative", "\"CurrentFee\" >= 0");
            });
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(160);
            entity.Property(e => e.CurrentFee).IsRequired();
            entity.HasIndex(e => new { e.ProgramId, e.Name }).IsUnique();

            entity.HasOne(e => e.Program)
                .WithMany(p => p.Courses)
                .HasForeignKey(e => e.ProgramId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Student>(entity =>
        {
            entity.ToTable("students", t =>
            {
                t.HasCheckConstraint("ck_students_discount_range", "\"DiscountPercent\" >= 0 AND \"DiscountPercent\" <= 100");
                t.HasCheckConstraint("ck_students_payable_non_negative", "\"TotalPayable\" >= 0");
            });
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(160);
            entity.Property(e => e.Mobile).IsRequired().HasMaxLength(30);
            entity.Property(e => e.DiscountPercent).HasPrecision(5, 2);

            entity.HasIndex(e => e.Name);
            entity.HasIndex(e => e.Mobile);
            entity.HasIndex(e => e.ProgramId);
            entity.HasIndex(e => e.BranchId);

            entity.HasOne(e => e.Program)
                .WithMany()
                .HasForeignKey(e => e.ProgramId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Branch)
                .WithMany()
                .HasForeignKey(e => e.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<StudentCourse>(entity =>
        {
            entity.ToTable("student_courses");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.CourseNameSnapshot).IsRequired().HasMaxLength(160);
            entity.HasIndex(e => new { e.StudentId, e.CourseId }).IsUnique();

            entity.HasOne(e => e.Student)
                .WithMany(s => s.Courses)
                .HasForeignKey(e => e.StudentId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Course)
                .WithMany()
                .HasForeignKey(e => e.CourseId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Payment>(entity =>
        {
            entity.ToTable("payments", t =>
            {
                t.HasCheckConstraint("ck_payments_amount_positive", "\"Amount\" > 0");
            });
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ReceiptNumber).IsRequired().HasMaxLength(10);
            entity.Property(e => e.ReversalReason).HasMaxLength(500);

            entity.HasIndex(e => e.ReceiptNumber).IsUnique();
            entity.HasIndex(e => e.StudentId);
            entity.HasIndex(e => new { e.BranchId, e.ReceivedAt });
            entity.HasIndex(e => new { e.BranchId, e.ReversedAt });

            entity.HasOne(e => e.Student)
                .WithMany(s => s.Payments)
                .HasForeignKey(e => e.StudentId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Branch)
                .WithMany()
                .HasForeignKey(e => e.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<IdempotencyRecord>(entity =>
        {
            entity.ToTable("idempotency_records");
            entity.HasKey(e => e.Key);
            entity.Property(e => e.Key).HasMaxLength(160);
            entity.Property(e => e.Operation).IsRequired().HasMaxLength(64);
            entity.Property(e => e.ResponseJson).IsRequired();
        });
    }
}
