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
        }
    }
}