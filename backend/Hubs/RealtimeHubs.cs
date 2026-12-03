using CareerAI.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace CareerAI.Hubs
{
    public static class HubAuthHelper
    {
        private const string Purpose = "CareerAI.ApiAuth.v1";

        public sealed class TokenPayload
        {
            public string UserId { get; set; } = string.Empty;
            public string Role { get; set; } = string.Empty;
            public DateTime ExpiresUtc { get; set; }
        }

        public static TokenPayload? ValidateRawToken(IDataProtectionProvider provider, string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            try
            {
                var json = provider.CreateProtector(Purpose).Unprotect(raw);
                var payload = JsonSerializer.Deserialize<TokenPayload>(json);
                if (payload == null || payload.ExpiresUtc < DateTime.UtcNow || string.IsNullOrWhiteSpace(payload.UserId))
                    return null;
                return payload;
            }
            catch
            {
                return null;
            }
        }

        public static TokenPayload? ValidateHubContext(IDataProtectionProvider provider, HubCallerContext context)
        {
            var http = context.GetHttpContext();
            if (http == null) return null;

            string? raw = http.Request.Query["access_token"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(raw))
            {
                var auth = http.Request.Headers.Authorization.FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(auth) && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                    raw = auth["Bearer ".Length..].Trim();
            }
            return ValidateRawToken(provider, raw);
        }
    }

    public class NotificationHub : Hub
    {
        private readonly IDataProtectionProvider _dataProtection;

        public NotificationHub(IDataProtectionProvider dataProtection)
        {
            _dataProtection = dataProtection;
        }

        public override async Task OnConnectedAsync()
        {
            var payload = HubAuthHelper.ValidateHubContext(_dataProtection, Context);
            if (payload == null)
            {
                Context.Abort();
                return;
            }

            Context.Items["UserId"] = payload.UserId;
            Context.Items["Role"] = payload.Role;

            // Subscribe strictly to authenticated user's own group — never client-specified IDs
            await Groups.AddToGroupAsync(Context.ConnectionId, $"user:{payload.UserId}");
            await Groups.AddToGroupAsync(Context.ConnectionId, $"role:{payload.Role}");
            await base.OnConnectedAsync();
        }
    }

    public class ChatHub : Hub
    {
        private readonly IDataProtectionProvider _dataProtection;
        private readonly ApplicationDbContext _db;

        public ChatHub(IDataProtectionProvider dataProtection, ApplicationDbContext db)
        {
            _dataProtection = dataProtection;
            _db = db;
        }

        public override async Task OnConnectedAsync()
        {
            var payload = HubAuthHelper.ValidateHubContext(_dataProtection, Context);
            if (payload == null)
            {
                Context.Abort();
                return;
            }

            Context.Items["UserId"] = payload.UserId;
            Context.Items["Role"] = payload.Role;
            await Groups.AddToGroupAsync(Context.ConnectionId, $"user:{payload.UserId}");
            await base.OnConnectedAsync();
        }

        public async Task JoinConversation(int conversationId)
        {
            if (Context.Items["UserId"] is not string userId || string.IsNullOrWhiteSpace(userId))
                return;

            var conv = await _db.MentorshipConversations
                .Include(c => c.StudentProfile)
                .Include(c => c.MentorProfile)
                .FirstOrDefaultAsync(c => c.Id == conversationId);

            if (conv == null) return;
            if (conv.StudentProfile.UserId != userId && conv.MentorProfile.UserId != userId)
                return; // Prevent subscribing to unrelated private conversations

            await Groups.AddToGroupAsync(Context.ConnectionId, $"conv:{conversationId}");
        }

        public async Task LeaveConversation(int conversationId)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"conv:{conversationId}");
        }

        public async Task SendTyping(int conversationId, string senderName)
        {
            if (Context.Items["UserId"] is not string userId) return;
            var conv = await _db.MentorshipConversations
                .Include(c => c.StudentProfile)
                .Include(c => c.MentorProfile)
                .FirstOrDefaultAsync(c => c.Id == conversationId);
            if (conv == null || (conv.StudentProfile.UserId != userId && conv.MentorProfile.UserId != userId))
                return;

            await Clients.OthersInGroup($"conv:{conversationId}").SendAsync("UserTyping", new { conversationId, userId, senderName });
        }
    }
}
