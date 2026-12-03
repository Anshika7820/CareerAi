using CareerAI.Data;
using CareerAI.Models;
using Microsoft.EntityFrameworkCore;

namespace CareerAI.Services
{
    public class AuditService
    {
        private readonly ApplicationDbContext _db;
        private readonly ILogger<AuditService> _logger;

        public AuditService(ApplicationDbContext db, ILogger<AuditService> logger)
        {
            _db = db;
            _logger = logger;
        }

        public async Task LogAsync(
            string? userId,
            string? userEmail,
            string action,
            string category,
            string? ipAddress,
            string? details,
            bool isSuccess = true)
        {
            try
            {
                var entry = new AuditLog
                {
                    UserId = userId,
                    UserEmail = userEmail,
                    Action = action,
                    Category = category,
                    IpAddress = ipAddress,
                    Details = details,
                    IsSuccess = isSuccess,
                    Timestamp = DateTime.UtcNow
                };

                _db.AuditLogs.Add(entry);
                await _db.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to record audit log: {Action}", action);
            }
        }

        public async Task<List<AuditLog>> GetRecentLogsAsync(int count = 50)
        {
            return await _db.AuditLogs
                .OrderByDescending(a => a.Timestamp)
                .Take(count)
                .ToListAsync();
        }
    }
}
