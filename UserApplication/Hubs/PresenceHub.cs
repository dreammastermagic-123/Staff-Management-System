using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using System.Collections.Concurrent;
using UserApplication.Models;

namespace UserApplication.Hubs
{
    [Authorize]
    public class PresenceHub : Hub
    {
        private static readonly ConcurrentDictionary<string, HashSet<string>> OnlineUsers = new();
        private readonly ApplicationDbContext _context;

        public PresenceHub(ApplicationDbContext context)
        {
            _context = context;
        }

        public override async Task OnConnectedAsync()
        {
            var userId = Context.UserIdentifier;

            if (!string.IsNullOrEmpty(userId))
            {
                OnlineUsers.AddOrUpdate(userId,
                    _ => new HashSet<string> { Context.ConnectionId },
                    (_, set) => { lock (set) set.Add(Context.ConnectionId); return set; });

                await MarkAttendance(userId, isOnline: true);
                await Clients.Group("Admins").SendAsync("UserStatusChanged", userId, true);
            }

            if (Context.User?.IsInRole("Admin") == true)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, "Admins");
            }

            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            var userId = Context.UserIdentifier;

            if (!string.IsNullOrEmpty(userId) && OnlineUsers.TryGetValue(userId, out var set))
            {
                bool isNowOffline = false;
                lock (set)
                {
                    set.Remove(Context.ConnectionId);
                    if (set.Count == 0) isNowOffline = true;
                }

                if (isNowOffline)
                {
                    OnlineUsers.TryRemove(userId, out _);
                    await MarkAttendance(userId, isOnline: false);
                    await Clients.Group("Admins").SendAsync("UserStatusChanged", userId, false);
                }
            }

            await base.OnDisconnectedAsync(exception);
        }

        private async Task MarkAttendance(string userId, bool isOnline)
        {
            var today = DateTime.UtcNow.Date;
            var record = _context.AttendanceRecords
                .FirstOrDefault(a => a.UserId == userId && a.Date == today);

            if (record == null && isOnline)
            {
                record = new AttendanceRecord
                {
                    UserId = userId,
                    Date = today,
                    FirstSeenAt = DateTime.UtcNow,
                    LastSeenAt = DateTime.UtcNow,
                    IsOnline = true
                };
                _context.AttendanceRecords.Add(record);
            }
            else if (record != null)
            {
                record.LastSeenAt = DateTime.UtcNow;
                record.IsOnline = isOnline;
            }

            await _context.SaveChangesAsync();
        }
    }
}