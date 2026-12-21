using System.ComponentModel.DataAnnotations;

namespace UserApplication.Models
{
    public class AccountDeletionRequest
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();

        [Required]
        public string EmployeeId { get; set; } = string.Empty;
        public User? Employee { get; set; }

        [Required, MaxLength(500)]
        public string Reason { get; set; } = string.Empty;

        // Pending | Approved | Rejected
        public string Status { get; set; } = "Pending";

        public int RequiredApprovals { get; set; }
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime? ResolvedAtUtc { get; set; }

        public ICollection<AccountDeletionVote> Votes { get; set; } = new List<AccountDeletionVote>();
    }
}

   