namespace UserApplication.Models
{
    public class AttendanceRecord
    {
        public int Id { get; set; }
        public string UserId { get; set; } = string.Empty;
        public User? User { get; set; }
        public DateTime Date { get; set; }
        public DateTime FirstSeenAt { get; set; }
        public DateTime LastSeenAt { get; set; }
        public bool IsOnline { get; set; }
    }
}