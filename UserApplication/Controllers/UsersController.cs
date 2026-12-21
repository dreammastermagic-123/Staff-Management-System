using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using UserApplication.Hubs;
using UserApplication.Models;

namespace UserApplication.Controllers
{
    [Authorize]
    public class UsersController : Controller
    {
        private const int DashboardRecentLogLimit = 15;

        private static readonly string[] AllowedTaskExtensions =
        {
            ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".png", ".jpg", ".jpeg", ".zip", ".txt"
        };
        private const long MaxTaskFileSize = 10 * 1024 * 1024; // 10 MB

        private readonly ApplicationDbContext _context;
        private readonly IPasswordHasher<User> _passwordHasher;
        private readonly IHubContext<PresenceHub> _hubContext;
        private readonly IWebHostEnvironment _env;

        public UsersController(
            ApplicationDbContext context,
            IPasswordHasher<User> passwordHasher,
            IHubContext<PresenceHub> hubContext,
            IWebHostEnvironment env)
        {
            _context = context;
            _passwordHasher = passwordHasher;
            _hubContext = hubContext;
            _env = env;
        }

        private string? CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier);
        private bool IsAdmin => User.IsInRole("Admin");

        // GET: /Users
        public async Task<IActionResult> Index(string? searchQuery)
        {
            var userId = CurrentUserId;
            if (string.IsNullOrWhiteSpace(userId))
            {
                return RedirectToAction("Login", "Account");
            }

            ViewBag.IsAdmin = IsAdmin;
            ViewBag.CurrentUserId = userId;
            ViewBag.SearchQuery = searchQuery;

            var today = DateTime.UtcNow.Date;
            ViewBag.TodayAttendance = await _context.AttendanceRecords
                .AsNoTracking()
                .Where(a => a.Date == today)
                .ToDictionaryAsync(a => a.UserId);

            int adminCount = await _context.Users.CountAsync(u => u.Role == "Admin");
            ViewBag.AdminCount = adminCount;

            if (IsAdmin)
            {
                ViewBag.PendingDeletionRequests = await _context.AccountDeletionRequests
                    .AsNoTracking()
                    .Include(r => r.Employee)
                    .Include(r => r.Votes)
                    .Where(r => r.Status == "Pending")
                    .OrderByDescending(r => r.CreatedAtUtc)
                    .ToListAsync();

                var query = _context.Users.AsQueryable();

                if (!string.IsNullOrWhiteSpace(searchQuery))
                {
                    string term = searchQuery.Trim().ToLower();
                    query = query.Where(u =>
                        u.Name.ToLower().Contains(term) ||
                        u.Email.ToLower().Contains(term) ||
                        u.Role.ToLower().Contains(term));
                }

                var filteredUsers = await query.OrderBy(u => u.Name).ToListAsync();
                return View(filteredUsers);
            }

            ViewBag.MyDeletionRequest = await _context.AccountDeletionRequests
                .AsNoTracking()
                .Include(r => r.Votes)
                .FirstOrDefaultAsync(r => r.EmployeeId == userId && r.Status == "Pending");

            var ownRecord = await _context.Users
                .Where(u => u.Id == userId)
                .ToListAsync();

            return View(ownRecord);
        }

        // GET: /Users/Create
        [HttpGet]
        [Authorize(Roles = "Admin")]
        public IActionResult Create()
        {
            return View(new User { Role = "Employee" });
        }

        // POST: /Users/Create
        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(User model, string password)
        {
            if (string.IsNullOrWhiteSpace(model.Name) ||
                string.IsNullOrWhiteSpace(model.Email) ||
                string.IsNullOrWhiteSpace(password))
            {
                ModelState.AddModelError(string.Empty, "Name, email, and password are required.");
                return View(model);
            }

            if (password.Length < 6)
            {
                ModelState.AddModelError(string.Empty, "Password must be at least 6 characters.");
                return View(model);
            }

            var normalizedEmail = model.Email.Trim().ToLowerInvariant();
            bool emailExists = await _context.Users
                .AnyAsync(u => u.Email.ToLower() == normalizedEmail);

            if (emailExists)
            {
                ModelState.AddModelError(nameof(model.Email), "An account with this email already exists.");
                return View(model);
            }

            var user = new User
            {
                Id = Guid.NewGuid().ToString(),
                Name = model.Name.Trim(),
                Email = model.Email.Trim(),
                Role = model.Role == "Admin" ? "Admin" : "Employee"
            };
            user.Password = _passwordHasher.HashPassword(user, password);

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Created {user.Role.ToLower()} account for {user.Name}.";
            return RedirectToAction(nameof(Index));
        }

        // GET: /Users/Edit/{id}
        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Edit(string? id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return NotFound();
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (user == null)
            {
                return NotFound();
            }

            return View(user);
        }

        // POST: /Users/Edit/{id}
        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, User model, string? newPassword)
        {
            if (id != model.Id)
            {
                return BadRequest();
            }

            if (string.IsNullOrWhiteSpace(model.Name) || string.IsNullOrWhiteSpace(model.Email))
            {
                ModelState.AddModelError(string.Empty, "Name and email are required.");
                return View(model);
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (user == null)
            {
                return NotFound();
            }

            var normalizedEmail = model.Email.Trim().ToLowerInvariant();
            bool emailTaken = await _context.Users
                .AnyAsync(u => u.Id != id && u.Email.ToLower() == normalizedEmail);

            if (emailTaken)
            {
                ModelState.AddModelError(nameof(model.Email), "Another account already uses this email.");
                return View(model);
            }

            user.Name = model.Name.Trim();
            user.Email = model.Email.Trim();
            user.Role = model.Role == "Admin" ? "Admin" : "Employee";

            if (!string.IsNullOrWhiteSpace(newPassword))
            {
                if (newPassword.Length < 6)
                {
                    ModelState.AddModelError(string.Empty, "New password must be at least 6 characters.");
                    return View(model);
                }

                user.Password = _passwordHasher.HashPassword(user, newPassword);
            }

            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Updated account for {user.Name}.";
            return RedirectToAction(nameof(Index));
        }

        // GET: /Users/Delete/{id}
        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(string? id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return NotFound();
            }

            if (id == CurrentUserId)
            {
                TempData["ErrorMessage"] = "You cannot delete the currently active admin account.";
                return RedirectToAction(nameof(Index));
            }

            var user = await _context.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == id);

            if (user == null)
            {
                return NotFound();
            }

            if (user.Role == "Admin")
            {
                TempData["ErrorMessage"] = "Admins cannot delete another admin account.";
                return RedirectToAction(nameof(Index));
            }

            return View(user);
        }

        // POST: /Users/Delete/{id}
        [HttpPost, ActionName("Delete")]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return NotFound();
            }

            if (id == CurrentUserId)
            {
                TempData["ErrorMessage"] = "You cannot delete the currently active admin account.";
                return RedirectToAction(nameof(Index));
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (user == null)
            {
                return NotFound();
            }

            if (user.Role == "Admin")
            {
                TempData["ErrorMessage"] = "Admins cannot delete another admin account.";
                return RedirectToAction(nameof(Index));
            }

            await DeleteUserAccountGraphAsync(user);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Deleted {user.Name} (submission logs preserved).";
            return RedirectToAction(nameof(Index));
        }

        // POST: /Users/RequestAccountDeletion
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestAccountDeletion(string reason)
        {
            var userId = CurrentUserId;
            if (string.IsNullOrWhiteSpace(userId))
            {
                return RedirectToAction("Login", "Account");
            }

            if (IsAdmin)
            {
                TempData["ErrorMessage"] = "Admin accounts cannot submit self-deletion requests.";
                return RedirectToAction(nameof(Index));
            }

            if (string.IsNullOrWhiteSpace(reason))
            {
                TempData["ErrorMessage"] = "Please provide a reason for deleting your account.";
                return RedirectToAction(nameof(Index));
            }

            int adminCount = await _context.Users.CountAsync(u => u.Role == "Admin");
            if (adminCount == 0)
            {
                TempData["ErrorMessage"] = "This action can't be done.";
                return RedirectToAction(nameof(Index));
            }

            bool alreadyPending = await _context.AccountDeletionRequests
                .AnyAsync(r => r.EmployeeId == userId && r.Status == "Pending");
            if (alreadyPending)
            {
                TempData["ErrorMessage"] = "You already have a pending deletion request.";
                return RedirectToAction(nameof(Index));
            }

            int requiredApprovals = adminCount == 1 ? 1 : (adminCount / 2) + 1;

            _context.AccountDeletionRequests.Add(new AccountDeletionRequest
            {
                EmployeeId = userId,
                Reason = reason.Trim(),
                RequiredApprovals = requiredApprovals,
                Status = "Pending"
            });

            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = $"Deletion request submitted ({requiredApprovals} admin approval(s) required).";
            return RedirectToAction(nameof(Index));
        }

        // POST: /Users/VoteDeletionRequest
        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VoteDeletionRequest(string requestId, bool approve)
        {
            var adminId = CurrentUserId;
            if (string.IsNullOrWhiteSpace(adminId))
            {
                return RedirectToAction("Login", "Account");
            }

            var request = await _context.AccountDeletionRequests
                .Include(r => r.Votes)
                .FirstOrDefaultAsync(r => r.Id == requestId && r.Status == "Pending");

            if (request == null)
            {
                TempData["ErrorMessage"] = "Pending deletion request was not found.";
                return RedirectToAction(nameof(Index));
            }

            var existingVote = request.Votes.FirstOrDefault(v => v.AdminId == adminId);
            if (existingVote == null)
            {
                request.Votes.Add(new AccountDeletionVote
                {
                    RequestId = request.Id,
                    AdminId = adminId,
                    Approved = approve,
                    VotedAtUtc = DateTime.UtcNow
                });
            }
            else
            {
                existingVote.Approved = approve;
                existingVote.VotedAtUtc = DateTime.UtcNow;
            }

            int adminCount = await _context.Users.CountAsync(u => u.Role == "Admin");
            if (adminCount == 0)
            {
                TempData["ErrorMessage"] = "This action can't be done.";
                return RedirectToAction(nameof(Index));
            }

            int approvals = request.Votes.Count(v => v.Approved);
            int rejections = request.Votes.Count(v => !v.Approved);
            int majorityToReject = (adminCount / 2) + 1;

            if (approvals >= request.RequiredApprovals)
            {
                request.Status = "Approved";
                request.ResolvedAtUtc = DateTime.UtcNow;

                var targetUser = await _context.Users.FirstOrDefaultAsync(u => u.Id == request.EmployeeId);
                if (targetUser != null && targetUser.Role != "Admin")
                {
                    await DeleteUserAccountGraphAsync(targetUser);
                }

                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"Deletion approved and completed for {targetUser?.Name ?? "employee"} (submission logs preserved).";
                return RedirectToAction(nameof(Index));
            }

            if (adminCount > 1 && rejections >= majorityToReject)
            {
                request.Status = "Rejected";
                request.ResolvedAtUtc = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = "Deletion request rejected by admin quorum.";
                return RedirectToAction(nameof(Index));
            }

            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = approve
                ? $"Approval recorded ({approvals}/{request.RequiredApprovals})."
                : "Rejection vote recorded.";
            return RedirectToAction(nameof(Index));
        }

        // GET: /Users/Details/{id}
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return NotFound();
            }

            if (!IsAdmin && id != CurrentUserId)
            {
                TempData["ErrorMessage"] = "You can only open your own workspace.";
                return RedirectToAction(nameof(Index));
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (user == null)
            {
                return NotFound();
            }

            var allUserTasks = await _context.CompanyTasks
                .Where(t => t.UserId == id)
                .OrderBy(t => t.DueDate)
                .ToListAsync();

            var activeTasks = IsAdmin
                ? allUserTasks.OrderBy(t => t.Status == "Completed").ThenBy(t => t.DueDate).ToList()
                : allUserTasks.Where(t => t.Status != "Completed").OrderBy(t => t.DueDate).ToList();

            ViewBag.TotalTaskCount = allUserTasks.Count;
            ViewBag.CompletedTaskCount = allUserTasks.Count(t => t.Status == "Completed");
            ViewBag.InProgressTaskCount = allUserTasks.Count(t => t.Status == "In Progress");
            ViewBag.PendingTaskCount = allUserTasks.Count(t => t.Status == "Pending");

            var today = DateTime.UtcNow.Date;
            ViewBag.IsAdmin = IsAdmin;
            ViewBag.IsOwnProfile = id == CurrentUserId;
            ViewBag.TodayAttendance = await _context.AttendanceRecords
                .AsNoTracking()
                .Where(a => a.Date == today)
                .Include(a => a.User)
                .OrderByDescending(a => a.IsOnline)
                .ThenBy(a => a.FirstSeenAt)
                .ToListAsync();

            if (IsAdmin)
            {
                ViewBag.AssignableUsers = await _context.Users
                    .AsNoTracking()
                    .OrderBy(u => u.Name)
                    .ToListAsync();

                // Backfill immutable logs for any completed tasks submitted before logging existed
                var missingLogTasks = await _context.CompanyTasks
                    .AsNoTracking()
                    .Include(t => t.User)
                    .Where(t => t.Status == "Completed" &&
                                !_context.TaskCompletionLogs.Any(l => l.SourceTaskId == t.Id))
                    .ToListAsync();

                if (missingLogTasks.Count > 0)
                {
                    var fallbackAdminId = CurrentUserId ?? (await _context.Users.FirstOrDefaultAsync(u => u.Role == "Admin"))?.Id;

                    foreach (var t in missingLogTasks)
                    {
                        _context.TaskCompletionLogs.Add(new TaskCompletionLog
                        {
                            SourceTaskId = t.Id,
                            EmployeeId = t.UserId,
                            EmployeeName = t.User?.Name ?? "Employee",
                            EmployeeEmail = t.User?.Email ?? string.Empty,
                            AdminId = !string.IsNullOrWhiteSpace(t.AssignedByAdminId) ? t.AssignedByAdminId : fallbackAdminId,
                            TaskTitle = t.Title,
                            Department = t.Department,
                            Priority = t.Priority,
                            CompletedAt = t.CompletedAt ?? DateTime.UtcNow,
                            AttachmentFileName = t.AttachmentFileName,
                            AttachmentStoredName = t.AttachmentStoredName,
                            IsArchived = false
                        });
                    }

                    await _context.SaveChangesAsync();
                }

                var baseLogsQuery = _context.TaskCompletionLogs
                    .AsNoTracking()
                    .Where(l => !l.IsArchived);

                ViewBag.TotalActiveLogCount = await baseLogsQuery.CountAsync();
                ViewBag.DashboardLogLimit = DashboardRecentLogLimit;

                var recentLogs = await baseLogsQuery
                    .OrderByDescending(l => l.CompletedAt)
                    .Take(DashboardRecentLogLimit)
                    .ToListAsync();

                ViewBag.CompletedLogs = recentLogs;
            }

            var viewModel = new UserWorkspaceViewModel
            {
                User = user,
                Tasks = activeTasks
            };

            return View(viewModel);
        }

        // POST: /Users/AssignTask
        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AssignTask(
            string userId,
            string title,
            string? department,
            string? priority,
            DateTime? dueDate,
            string? returnToUserId = null)
        {
            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(title))
            {
                TempData["ErrorMessage"] = "Select an employee and enter a task title.";
                return RedirectToAction(nameof(Details), new { id = returnToUserId ?? CurrentUserId ?? userId });
            }

            var assignee = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId);
            if (assignee == null)
            {
                TempData["ErrorMessage"] = "Selected employee was not found.";
                return RedirectToAction(nameof(Details), new { id = returnToUserId ?? CurrentUserId });
            }

            var task = new CompanyTask
            {
                UserId = assignee.Id,
                AssignedByAdminId = CurrentUserId,
                Title = title.Trim(),
                Department = string.IsNullOrWhiteSpace(department) ? "Operations" : department.Trim(),
                Priority = string.IsNullOrWhiteSpace(priority) ? "Medium" : priority.Trim(),
                Status = "Pending",
                DueDate = (dueDate ?? DateTime.Today.AddDays(7)).Date
            };

            _context.CompanyTasks.Add(task);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Assigned '{task.Title}' to {assignee.Name}.";

            var targetId = !string.IsNullOrWhiteSpace(returnToUserId) ? returnToUserId : assignee.Id;
            return RedirectToAction(nameof(Details), new { id = targetId });
        }

        // POST: /Users/UpdateTaskStatus
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateTaskStatus(string taskId, string userId, string status)
        {
            var task = await _context.CompanyTasks.FirstOrDefaultAsync(t => t.Id == taskId);
            if (task == null)
            {
                return NotFound();
            }

            if (!IsAdmin && task.UserId != CurrentUserId)
            {
                return Forbid();
            }

            task.Status = status == "In Progress" ? "In Progress" : "Pending";
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Task moved to {task.Status}.";
            return RedirectToAction(nameof(Details), new { id = userId });
        }

        // POST: /Users/SubmitTask
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubmitTask(string taskId, string userId, IFormFile? file)
        {
            var task = await _context.CompanyTasks
                .Include(t => t.User)
                .FirstOrDefaultAsync(t => t.Id == taskId);

            if (task == null)
            {
                return NotFound();
            }

            if (!IsAdmin && task.UserId != CurrentUserId)
            {
                return Forbid();
            }

            if (file != null && file.Length > 0)
            {
                var saved = await SaveTaskAttachmentAsync(file);
                if (saved == null)
                {
                    TempData["ErrorMessage"] = "Unsupported file type or file exceeds 10 MB.";
                    return RedirectToAction(nameof(Details), new { id = userId });
                }

                task.AttachmentFileName = saved.Value.OriginalName;
                task.AttachmentStoredName = saved.Value.StoredName;
            }

            task.Status = "Completed";
            task.CompletedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            var employee = task.User ?? await _context.Users.FirstOrDefaultAsync(u => u.Id == task.UserId);
            var adminId = !string.IsNullOrWhiteSpace(task.AssignedByAdminId)
                ? task.AssignedByAdminId
                : (await _context.Users.FirstOrDefaultAsync(u => u.Role == "Admin"))?.Id;

            var log = new TaskCompletionLog
            {
                SourceTaskId = task.Id,
                EmployeeId = task.UserId,
                EmployeeName = employee?.Name ?? "Employee",
                EmployeeEmail = employee?.Email ?? string.Empty,
                AdminId = adminId,
                TaskTitle = task.Title,
                Department = task.Department,
                Priority = task.Priority,
                CompletedAt = task.CompletedAt.Value,
                AttachmentFileName = task.AttachmentFileName,
                AttachmentStoredName = task.AttachmentStoredName
            };

            _context.TaskCompletionLogs.Add(log);
            await _context.SaveChangesAsync();

            await NotifyAssigningAdminAsync(log);

            TempData["SuccessMessage"] = $"Submitted '{task.Title}' to your admin.";
            return RedirectToAction(nameof(Details), new { id = userId });
        }

        // GET: /Users/DownloadTaskFile?taskId=...
        [HttpGet]
        public async Task<IActionResult> DownloadTaskFile(string taskId)
        {
            var task = await _context.CompanyTasks.FirstOrDefaultAsync(t => t.Id == taskId);
            if (task == null || string.IsNullOrEmpty(task.AttachmentStoredName))
            {
                return NotFound();
            }

            if (!IsAdmin && task.UserId != CurrentUserId)
            {
                return Forbid();
            }

            var filePath = Path.Combine(_env.WebRootPath, "uploads", "tasks", task.AttachmentStoredName);
            if (!System.IO.File.Exists(filePath))
            {
                return NotFound();
            }

            var bytes = await System.IO.File.ReadAllBytesAsync(filePath);
            return File(bytes, "application/octet-stream", task.AttachmentFileName ?? task.AttachmentStoredName);
        }

        // GET: /Users/SubmissionArchive
        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> SubmissionArchive(
            string? search,
            string? employeeId,
            DateTime? fromDate,
            DateTime? toDate,
            bool includeArchived = false,
            int page = 1,
            int pageSize = 25)
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 10, 100);

            var query = _context.TaskCompletionLogs
                .AsNoTracking()
                .AsQueryable();

            if (!includeArchived)
            {
                query = query.Where(l => !l.IsArchived);
            }

            if (!string.IsNullOrWhiteSpace(employeeId))
            {
                query = query.Where(l => l.EmployeeId == employeeId);
            }

            if (fromDate.HasValue)
            {
                var startUtc = DateTime.SpecifyKind(fromDate.Value.Date, DateTimeKind.Local).ToUniversalTime();
                query = query.Where(l => l.CompletedAt >= startUtc);
            }

            if (toDate.HasValue)
            {
                var endExclusiveUtc = DateTime.SpecifyKind(toDate.Value.Date.AddDays(1), DateTimeKind.Local).ToUniversalTime();
                query = query.Where(l => l.CompletedAt < endExclusiveUtc);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                string term = $"%{search.Trim()}%";
                query = query.Where(l =>
                    EF.Functions.Like(l.TaskTitle, term) ||
                    EF.Functions.Like(l.Department, term) ||
                    EF.Functions.Like(l.EmployeeName, term) ||
                    EF.Functions.Like(l.EmployeeEmail, term));
            }

            var totalCount = await query.CountAsync();
            var logs = await query
                .OrderByDescending(l => l.CompletedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            var employees = await _context.Users
                .AsNoTracking()
                .OrderBy(u => u.Name)
                .ToListAsync();

            return View(new SubmissionArchiveViewModel
            {
                Logs = logs,
                Employees = employees,
                Search = search,
                EmployeeId = employeeId,
                FromDate = fromDate,
                ToDate = toDate,
                IncludeArchived = includeArchived,
                Page = page,
                PageSize = pageSize,
                TotalCount = totalCount
            });
        }

        // POST: /Users/ArchiveSubmission
        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ArchiveSubmission(string logId, string? returnUrl = null)
        {
            var log = await _context.TaskCompletionLogs.FirstOrDefaultAsync(l => l.Id == logId);
            if (log != null && !log.IsArchived)
            {
                log.IsArchived = true;
                log.ArchivedAt = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"Archived '{log.TaskTitle}' (audit record preserved).";
            }

            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }

            return RedirectToAction(nameof(Details), new { id = CurrentUserId });
        }

        // POST: /Users/RestoreSubmission
        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RestoreSubmission(string logId, string? returnUrl = null)
        {
            var log = await _context.TaskCompletionLogs.FirstOrDefaultAsync(l => l.Id == logId);
            if (log != null && log.IsArchived)
            {
                log.IsArchived = false;
                log.ArchivedAt = null;
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"Restored '{log.TaskTitle}' to active submissions.";
            }

            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }

            return RedirectToAction(nameof(SubmissionArchive));
        }

        // GET: /Users/DownloadSubmissionFile?logId=...
        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DownloadSubmissionFile(string logId)
        {
            var log = await _context.TaskCompletionLogs.FirstOrDefaultAsync(l => l.Id == logId);
            if (log == null || string.IsNullOrEmpty(log.AttachmentStoredName))
            {
                return NotFound();
            }

            var filePath = Path.Combine(_env.WebRootPath, "uploads", "tasks", log.AttachmentStoredName);
            if (!System.IO.File.Exists(filePath))
            {
                return NotFound();
            }

            var bytes = await System.IO.File.ReadAllBytesAsync(filePath);
            return File(bytes, "application/octet-stream", log.AttachmentFileName ?? log.AttachmentStoredName);
        }

        // POST: /Users/DeleteTask (Admin only — guarded by TaskCompletionLogs)
        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteTask(string taskId, string userId)
        {
            var task = await _context.CompanyTasks.FirstOrDefaultAsync(t => t.Id == taskId);
            if (task != null)
            {
                if (!string.IsNullOrEmpty(task.AttachmentStoredName))
                {
                    bool referencedByLog = await _context.TaskCompletionLogs
                        .AnyAsync(l => l.AttachmentStoredName == task.AttachmentStoredName);

                    if (!referencedByLog)
                    {
                        var filePath = Path.Combine(_env.WebRootPath, "uploads", "tasks", task.AttachmentStoredName);
                        if (System.IO.File.Exists(filePath))
                        {
                            System.IO.File.Delete(filePath);
                        }
                    }
                }

                _context.CompanyTasks.Remove(task);
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = "Task removed (completed submission log preserved).";
            }

            return RedirectToAction(nameof(Details), new { id = userId });
        }

        private async Task DeleteUserAccountGraphAsync(User targetUser)
        {
            var attendanceRows = await _context.AttendanceRecords
                .Where(a => a.UserId == targetUser.Id)
                .ToListAsync();
            if (attendanceRows.Count > 0)
            {
                _context.AttendanceRecords.RemoveRange(attendanceRows);
            }

            var taskRows = await _context.CompanyTasks
                .Where(t => t.UserId == targetUser.Id)
                .ToListAsync();
            if (taskRows.Count > 0)
            {
                _context.CompanyTasks.RemoveRange(taskRows);
            }

            var employeeRequests = await _context.AccountDeletionRequests
                .Include(r => r.Votes)
                .Where(r => r.EmployeeId == targetUser.Id)
                .ToListAsync();

            if (employeeRequests.Count > 0)
            {
                foreach (var req in employeeRequests)
                {
                    if (req.Votes.Count > 0)
                    {
                        _context.AccountDeletionVotes.RemoveRange(req.Votes);
                    }
                }
                _context.AccountDeletionRequests.RemoveRange(employeeRequests);
            }

            var adminVotes = await _context.AccountDeletionVotes
                .Where(v => v.AdminId == targetUser.Id)
                .ToListAsync();
            if (adminVotes.Count > 0)
            {
                _context.AccountDeletionVotes.RemoveRange(adminVotes);
            }

            _context.Users.Remove(targetUser);
        }

        private async Task<(string OriginalName, string StoredName)?> SaveTaskAttachmentAsync(IFormFile file)
        {
            if (file.Length <= 0 || file.Length > MaxTaskFileSize)
            {
                return null;
            }

            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!AllowedTaskExtensions.Contains(ext))
            {
                return null;
            }

            var uploadsDir = Path.Combine(_env.WebRootPath, "uploads", "tasks");
            Directory.CreateDirectory(uploadsDir);

            var originalName = Path.GetFileName(file.FileName);
            var storedName = $"{Guid.NewGuid():N}{ext}";
            var fullPath = Path.Combine(uploadsDir, storedName);

            await using var stream = new FileStream(fullPath, FileMode.Create);
            await file.CopyToAsync(stream);

            return (originalName, storedName);
        }

        private async Task NotifyAssigningAdminAsync(TaskCompletionLog log)
        {
            if (string.IsNullOrWhiteSpace(log.AdminId))
            {
                return;
            }

            var local = log.CompletedAt.ToLocalTime();
            await _hubContext.Clients.User(log.AdminId).SendAsync("TaskSubmitted", new
            {
                logId = log.Id,
                taskId = log.SourceTaskId,
                employeeName = log.EmployeeName,
                employeeEmail = log.EmployeeEmail,
                taskTitle = log.TaskTitle,
                department = log.Department,
                priority = log.Priority,
                completedDate = local.ToString("yyyy-MM-dd"),
                completedTime = local.ToString("HH:mm"),
                attachmentName = log.AttachmentFileName
            });
        }
    }
}