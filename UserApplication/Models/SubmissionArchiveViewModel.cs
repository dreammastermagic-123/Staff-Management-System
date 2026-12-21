namespace UserApplication.Models
{
    public class SubmissionArchiveViewModel
    {
        public List<TaskCompletionLog> Logs { get; set; } = new();
        public List<User> Employees { get; set; } = new();

        public string? Search { get; set; }
        public string? EmployeeId { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public bool IncludeArchived { get; set; }

        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
        public int TotalCount { get; set; }
        public int TotalPages => (int)Math.Ceiling(TotalCount / (double)Math.Max(1, PageSize));
    }
}