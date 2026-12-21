using System.ComponentModel.DataAnnotations;

namespace UserApplication.Models
{
    public class TaskCompletionLog
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();

        public string? SourceTaskId { get; set; }

        [Required]
        public string EmployeeId { get; set; } = string.Empty;

        [Required]
        public string EmployeeName { get; set; } = string.Empty;

        [Required]
        public string EmployeeEmail { get; set; } = string.Empty;

        public string? AdminId { get; set; }

        [Required]
        public string TaskTitle { get; set; } = string.Empty;

        [Required]
        public string Department { get; set; } = "Operations";

        [Required]
        public string Priority { get; set; } = "Medium";

        public DateTime CompletedAt { get; set; } = DateTime.UtcNow;

        public string? AttachmentFileName { get; set; }
        public string? AttachmentStoredName { get; set; }

        public bool IsArchived { get; set; }
        public DateTime? ArchivedAt { get; set; }
    }
}