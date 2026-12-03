using CareerAI.Data;
using CareerAI.Hubs;
using CareerAI.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace CareerAI.Services
{
    public class RecommendationService
    {
        private readonly ApplicationDbContext _db;

        public RecommendationService(ApplicationDbContext db)
        {
            _db = db;
        }

        public async Task<List<LearningResource>> GetRecommendedResourcesAsync(int studentProfileId, int? careerRoleId, int maxResults = 6)
        {
            // Get student's skill gaps
            IQueryable<SkillGap> gapQuery = _db.SkillGaps
                .Where(g => g.StudentProfileId == studentProfileId && g.GapSize > 0);

            if (careerRoleId.HasValue)
                gapQuery = gapQuery.Where(g => g.CareerRoleId == careerRoleId.Value);

            var gaps = await gapQuery
                .OrderByDescending(g => g.GapSize)
                .Take(5)
                .Select(g => g.SkillId)
                .ToListAsync();

            if (!gaps.Any())
            {
                // Return general resources if no gaps
                return await _db.LearningResources
                    .Where(r => r.IsActive)
                    .Take(maxResults)
                    .ToListAsync();
            }

            // Get resources mapped to those skills, ordered by gap priority
            var resources = await _db.ResourceSkillMappings
                .Include(m => m.LearningResource)
                .Where(m => gaps.Contains(m.SkillId) && m.LearningResource.IsActive)
                .Select(m => m.LearningResource)
                .Distinct()
                .Take(maxResults)
                .ToListAsync();

            return resources;
        }
    }

    public class NotificationService
    {
        private readonly ApplicationDbContext _db;
        private readonly IHubContext<NotificationHub> _hub;

        public NotificationService(ApplicationDbContext db, IHubContext<NotificationHub> hub)
        {
            _db = db;
            _hub = hub;
        }

        public async Task<Notification> CreateAsync(
            string userId,
            string title,
            string message,
            string type = "Info",
            string? actionUrl = null,
            string category = "System",
            string priority = "Normal",
            string? senderUserId = null,
            string? relatedEntityType = null,
            int? relatedEntityId = null)
        {
            // Persist first before attempting SignalR delivery so notifications are never lost when offline
            var item = new Notification
            {
                UserId = userId,
                SenderUserId = senderUserId,
                Title = title,
                Message = message,
                Type = type,
                Category = category,
                Priority = priority,
                RelatedEntityType = relatedEntityType,
                RelatedEntityId = relatedEntityId,
                ActionUrl = actionUrl,
                CreatedAt = DateTime.UtcNow
            };
            _db.Notifications.Add(item);
            await _db.SaveChangesAsync();

            try
            {
                var unreadCount = await _db.Notifications.CountAsync(n => n.UserId == userId && !n.IsRead && !n.IsArchived);
                var dto = new
                {
                    item.Id,
                    item.Title,
                    item.Message,
                    item.Type,
                    item.Category,
                    item.Priority,
                    item.IsRead,
                    item.ActionUrl,
                    item.RelatedEntityType,
                    item.RelatedEntityId,
                    createdAt = item.CreatedAt.ToString("MMM dd, HH:mm")
                };
                await _hub.Clients.Group($"user:{userId}").SendAsync("ReceiveNotification", dto, unreadCount);
            }
            catch
            {
                // Non-fatal: persisted notification stays available in DB notification centre
            }

            return item;
        }

        public async Task CreateForUsersAsync(
            IEnumerable<string> userIds,
            string title,
            string message,
            string type = "Info",
            string? actionUrl = null,
            string category = "System",
            string priority = "Normal",
            string? senderUserId = null)
        {
            foreach (var uid in userIds.Where(u => !string.IsNullOrWhiteSpace(u)).Distinct())
            {
                await CreateAsync(uid, title, message, type, actionUrl, category, priority, senderUserId);
            }
        }

        public async Task<List<Notification>> GetUnreadAsync(string userId)
        {
            return await _db.Notifications
                .Where(n => n.UserId == userId && !n.IsRead && !n.IsArchived)
                .OrderByDescending(n => n.CreatedAt)
                .Take(20)
                .ToListAsync();
        }

        public async Task MarkAllReadAsync(string userId)
        {
            var now = DateTime.UtcNow;
            var notifications = await _db.Notifications
                .Where(n => n.UserId == userId && !n.IsRead && !n.IsArchived)
                .ToListAsync();
            notifications.ForEach(n => { n.IsRead = true; n.ReadAt = now; });
            await _db.SaveChangesAsync();

            try
            {
                await _hub.Clients.Group($"user:{userId}").SendAsync("UnreadCountUpdated", 0);
            }
            catch { }
        }

        public async Task BroadcastCatalogUpdateAsync(string topic)
        {
            try
            {
                await _hub.Clients.Group("role:Student").SendAsync("CatalogUpdated", topic);
                await _hub.Clients.Group("role:Mentor").SendAsync("CatalogUpdated", topic);
                await _hub.Clients.Group("role:Admin").SendAsync("CatalogUpdated", topic);
            }
            catch { }
        }
    }
}
