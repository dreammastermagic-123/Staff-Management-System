using Microsoft.EntityFrameworkCore;

namespace UserApplication.Models
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        public DbSet<User> Users => Set<User>();
        public DbSet<CompanyTask> CompanyTasks => Set<CompanyTask>();
        public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();
        public DbSet<TaskCompletionLog> TaskCompletionLogs { get; set; }
        public DbSet<AccountDeletionRequest> AccountDeletionRequests { get; set; }
        public DbSet<AccountDeletionVote> AccountDeletionVotes { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<User>(entity =>
            {
                entity.Property(u => u.Role)
                    .IsRequired()
                    .HasMaxLength(32)
                    .HasDefaultValue("Employee");
            });

            modelBuilder.Entity<AttendanceRecord>(entity =>
            {
                entity.HasIndex(a => new { a.UserId, a.Date }).IsUnique();

                entity.HasOne(a => a.User)
                    .WithMany()
                    .HasForeignKey(a => a.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<AccountDeletionRequest>(entity =>
            {
                entity.HasOne(r => r.Employee)
                    .WithMany()
                    .HasForeignKey(r => r.EmployeeId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<AccountDeletionVote>(entity =>
            {
                entity.HasIndex(v => new { v.RequestId, v.AdminId }).IsUnique();

                entity.HasOne(v => v.Request)
                    .WithMany(r => r.Votes)
                    .HasForeignKey(v => v.RequestId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(v => v.Admin)
                    .WithMany()
                    .HasForeignKey(v => v.AdminId)
                    .OnDelete(DeleteBehavior.Restrict);
            });
        }
    }
}