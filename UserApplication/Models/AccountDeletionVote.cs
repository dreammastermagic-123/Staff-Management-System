using System.ComponentModel.DataAnnotations;
using UserApplication.Models;

public class AccountDeletionVote
{
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [Required]
    public string RequestId { get; set; } = string.Empty;
    public AccountDeletionRequest? Request { get; set; }

    [Required]
    public string AdminId { get; set; } = string.Empty;
    public User? Admin { get; set; }

    public bool Approved { get; set; }
    public DateTime VotedAtUtc { get; set; } = DateTime.UtcNow;
}
