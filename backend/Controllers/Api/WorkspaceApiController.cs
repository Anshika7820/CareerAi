using CareerAI.Data;
using CareerAI.Hubs;
using CareerAI.Models;
using CareerAI.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace CareerAI.Controllers.Api
{
    [ApiController]
    public class WorkspaceApiController : ControllerBase
    {
        private readonly ApplicationDbContext _db;
        private readonly NotificationService _notifications;
        private readonly WorkPlanService _workPlanService;
        private readonly IHubContext<ChatHub> _chatHub;
        private readonly IDataProtectionProvider _dataProtection;
        private readonly AuditService _audit;

        public WorkspaceApiController(
            ApplicationDbContext db,
            NotificationService notifications,
            WorkPlanService workPlanService,
            IHubContext<ChatHub> chatHub,
            IDataProtectionProvider dataProtection,
            AuditService audit)
        {
            _db = db;
            _notifications = notifications;
            _workPlanService = workPlanService;
            _chatHub = chatHub;
            _dataProtection = dataProtection;
            _audit = audit;
        }

        private async Task<(MentorshipConversation? conv, ApiTokenPayload? payload, bool isStudent, bool isMentor)> AuthorizeConversationAsync(int conversationId)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null) return (null, null, false, false);

            var conv = await _db.MentorshipConversations
                .Include(c => c.StudentProfile).ThenInclude(s => s.User)
                .Include(c => c.StudentProfile).ThenInclude(s => s.TargetCareerRole)
                .Include(c => c.MentorProfile).ThenInclude(m => m.User)
                .Include(c => c.MentorshipRequest)
                .FirstOrDefaultAsync(c => c.Id == conversationId);

            if (conv == null) return (null, payload, false, false);

            bool isStudent = conv.StudentProfile.UserId == payload.UserId;
            bool isMentor = conv.MentorProfile.UserId == payload.UserId;
            if (!isStudent && !isMentor) return (null, payload, false, false);

            return (conv, payload, isStudent, isMentor);
        }

        [HttpGet("api/workspace/conversations")]
        public async Task<IActionResult> GetMyConversations()
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null) return Unauthorized(new { success = false, message = "Authentication required." });

            // Backfill conversations for any accepted requests that don't yet have one
            var acceptedMissing = await _db.MentorshipRequests
                .Include(r => r.StudentProfile)
                .Include(r => r.MentorProfile)
                .Where(r => r.Status == "Accepted"
                    && (r.StudentProfile.UserId == payload.UserId || r.MentorProfile.UserId == payload.UserId)
                    && !_db.MentorshipConversations.Any(c => c.MentorshipRequestId == r.Id))
                .ToListAsync();

            if (acceptedMissing.Any())
            {
                foreach (var r in acceptedMissing)
                {
                    _db.MentorshipConversations.Add(new MentorshipConversation
                    {
                        MentorshipRequestId = r.Id,
                        StudentProfileId = r.StudentProfileId,
                        MentorProfileId = r.MentorProfileId,
                        Status = "Active",
                        CreatedAt = r.RespondedAt ?? DateTime.UtcNow
                    });
                }
                await _db.SaveChangesAsync();
            }

            var convs = await _db.MentorshipConversations
                .Include(c => c.StudentProfile).ThenInclude(s => s.User)
                .Include(c => c.StudentProfile).ThenInclude(s => s.TargetCareerRole)
                .Include(c => c.MentorProfile).ThenInclude(m => m.User)
                .Include(c => c.MentorshipRequest)
                .Where(c => c.StudentProfile.UserId == payload.UserId || c.MentorProfile.UserId == payload.UserId)
                .OrderByDescending(c => c.CreatedAt)
                .ToListAsync();

            var convIds = convs.Select(c => c.Id).ToList();
            var unreadCounts = await _db.ChatMessages
                .Where(m => convIds.Contains(m.ConversationId) && m.SenderUserId != payload.UserId && m.ReadAt == null)
                .GroupBy(m => m.ConversationId)
                .Select(g => new { ConversationId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.ConversationId, x => x.Count);

            var list = convs.Select(c =>
            {
                bool viewerIsStudent = c.StudentProfile.UserId == payload.UserId;
                return new
                {
                    id = c.Id,
                    requestId = c.MentorshipRequestId,
                    status = c.Status,
                    partnerName = viewerIsStudent ? c.MentorProfile.User.FullName : c.StudentProfile.User.FullName,
                    partnerEmail = viewerIsStudent ? c.MentorProfile.User.Email : c.StudentProfile.User.Email,
                    partnerSubtitle = viewerIsStudent
                        ? $"{c.MentorProfile.JobTitle ?? "Mentor"} @ {c.MentorProfile.Company ?? "Industry"}"
                        : $"{c.StudentProfile.TargetCareerRole?.Title ?? "Career Track"} • {c.StudentProfile.University ?? "University"}",
                    topic = c.MentorshipRequest.AreasOfHelp ?? c.MentorshipRequest.TargetCareerTitle ?? "Career Mentorship",
                    unreadMessages = unreadCounts.GetValueOrDefault(c.Id, 0),
                    createdAt = c.CreatedAt.ToString("MMM dd, yyyy")
                };
            });

            return Ok(new { success = true, conversations = list });
        }

        [HttpGet("api/workspace/conversations/{id}")]
        public async Task<IActionResult> GetConversationDetail(int id)
        {
            var (conv, payload, isStudent, isMentor) = await AuthorizeConversationAsync(id);
            if (payload == null) return Unauthorized(new { success = false, message = "Authentication required." });
            if (conv == null) return StatusCode(403, new { success = false, message = "Access denied or conversation not found." });

            var messages = await _db.ChatMessages
                .Where(m => m.ConversationId == conv.Id)
                .OrderBy(m => m.CreatedAt)
                .ToListAsync();

            var proposals = await _db.SessionProposals
                .Where(p => p.ConversationId == conv.Id)
                .OrderByDescending(p => p.CreatedAt)
                .ToListAsync();

            var sessions = await _db.MentorSessions
                .Where(s => s.MentorshipRequestId == conv.MentorshipRequestId)
                .OrderByDescending(s => s.ScheduledAt)
                .ToListAsync();

            var feedbacks = await _db.MentorFeedbacks
                .Where(f => f.ConversationId == conv.Id)
                .OrderByDescending(f => f.CreatedAt)
                .ToListAsync();

            var gaps = await _db.SkillGaps
                .Include(g => g.Skill)
                .Where(g => g.StudentProfileId == conv.StudentProfileId && g.GapSize > 0)
                .OrderByDescending(g => g.GapSize)
                .Take(5)
                .Select(g => new { skill = g.Skill.Name, g.CurrentLevel, g.RequiredLevel, g.GapSize, g.GapCategory })
                .ToListAsync();

            var attempts = await _db.AssessmentAttempts
                .Include(a => a.Assessment)
                .Where(a => a.StudentProfileId == conv.StudentProfileId && a.IsCompleted)
                .OrderByDescending(a => a.CompletedAt)
                .Take(5)
                .Select(a => new { title = a.Assessment.Title, percentageScore = a.Score ?? 0, date = (a.CompletedAt ?? a.StartedAt).ToString("MMM dd, yyyy") })
                .ToListAsync();

            var plan = await _workPlanService.GetOrCreatePlanForStudentAsync(conv.StudentProfileId, conv.StudentProfile.TargetCareerRoleId ?? 1, 2);
            var activeDay = plan.Days.FirstOrDefault(d => d.DayNumber == plan.CurrentDay) ?? plan.Days.FirstOrDefault();

            return Ok(new
            {
                success = true,
                viewerRole = isMentor ? "Mentor" : "Student",
                conversation = new
                {
                    id = conv.Id,
                    requestId = conv.MentorshipRequestId,
                    studentProfileId = conv.StudentProfileId,
                    mentorProfileId = conv.MentorProfileId,
                    studentName = conv.StudentProfile.User.FullName,
                    studentEmail = conv.StudentProfile.User.Email,
                    mentorName = conv.MentorProfile.User.FullName,
                    mentorSubtitle = $"{conv.MentorProfile.JobTitle ?? "Mentor"} @ {conv.MentorProfile.Company ?? "Industry"}",
                    careerGoal = conv.StudentProfile.TargetCareerRole?.Title ?? conv.MentorshipRequest.TargetCareerTitle ?? "Full Stack Developer",
                    university = conv.StudentProfile.University ?? "Partner University",
                    areasOfHelp = conv.MentorshipRequest.AreasOfHelp,
                    requestMessage = conv.MentorshipRequest.Message
                },
                messages = messages.Select(m => new
                {
                    m.Id,
                    m.ConversationId,
                    m.SenderUserId,
                    m.SenderRole,
                    isMine = m.SenderUserId == payload.UserId,
                    m.MessageText,
                    m.MessageType,
                    m.AttachmentUrl,
                    m.AttachmentName,
                    isRead = m.ReadAt != null,
                    createdAt = m.CreatedAt.ToString("MMM dd, hh:mm tt")
                }),
                proposals = proposals.Select(p => new
                {
                    p.Id,
                    p.ConversationId,
                    p.MentorSessionId,
                    p.ProposedByUserId,
                    proposedByMe = p.ProposedByUserId == payload.UserId,
                    p.ProposedDate,
                    p.ProposedTime,
                    p.Topic,
                    p.DurationMinutes,
                    p.Status,
                    p.Notes,
                    createdAt = p.CreatedAt.ToString("MMM dd, hh:mm tt")
                }),
                sessions = sessions.Select(s => new
                {
                    s.Id,
                    s.Topic,
                    date = s.ScheduledAt.ToString("MMM dd, yyyy"),
                    time = s.ScheduledAt.ToString("hh:mm tt"),
                    s.DurationMinutes,
                    s.Status,
                    s.MeetingLink,
                    s.Notes
                }),
                feedbacks = feedbacks.Select(f => new
                {
                    f.Id,
                    f.Comments,
                    f.ImprovementSuggestions,
                    f.Rating,
                    createdAt = f.CreatedAt.ToString("MMM dd, yyyy hh:mm tt")
                }),
                skillGaps = gaps,
                assessments = attempts,
                workPlanSummary = new
                {
                    plan.Id,
                    plan.Title,
                    plan.CurrentDay,
                    plan.TotalDays,
                    plan.OverallProgress,
                    activeDayTitle = activeDay?.Title ?? "Day 1",
                    activeDayTasks = activeDay?.Tasks.OrderBy(t => t.OrderIndex).Select(t => new
                    {
                        t.Id,
                        t.Title,
                        t.TaskType,
                        t.Priority,
                        t.EstimatedMinutes,
                        t.Status,
                        t.MentorFeedback
                    }) ?? Enumerable.Empty<object>()
                }
            });
        }

        [HttpPost("api/workspace/conversations/{id}/messages")]
        public async Task<IActionResult> SendMessage(int id, [FromBody] SendChatMessageDto dto)
        {
            var (conv, payload, isStudent, isMentor) = await AuthorizeConversationAsync(id);
            if (payload == null) return Unauthorized(new { success = false, message = "Authentication required." });
            if (conv == null) return StatusCode(403, new { success = false, message = "Not authorized for this conversation." });
            if (string.IsNullOrWhiteSpace(dto?.MessageText))
                return BadRequest(new { success = false, message = "Message text cannot be empty." });

            // Validate optional attachment URL safety
            string? cleanUrl = null;
            if (!string.IsNullOrWhiteSpace(dto.AttachmentUrl))
            {
                var u = dto.AttachmentUrl.Trim();
                if (u.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || u.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
                    cleanUrl = u;
                else
                    return BadRequest(new { success = false, message = "Attachment URL must be a valid HTTP/HTTPS link." });
            }

            var msg = new ChatMessage
            {
                ConversationId = conv.Id,
                SenderUserId = payload.UserId,
                SenderRole = isMentor ? "Mentor" : "Student",
                MessageText = dto.MessageText.Trim(),
                MessageType = string.IsNullOrWhiteSpace(dto.MessageType) ? "Text" : dto.MessageType.Trim(),
                AttachmentUrl = cleanUrl,
                AttachmentName = dto.AttachmentName?.Trim(),
                CreatedAt = DateTime.UtcNow
            };
            _db.ChatMessages.Add(msg);
            await _db.SaveChangesAsync();

            var msgDto = new
            {
                msg.Id,
                msg.ConversationId,
                msg.SenderUserId,
                msg.SenderRole,
                senderName = isMentor ? conv.MentorProfile.User.FullName : conv.StudentProfile.User.FullName,
                msg.MessageText,
                msg.MessageType,
                msg.AttachmentUrl,
                msg.AttachmentName,
                isRead = false,
                createdAt = msg.CreatedAt.ToString("MMM dd, hh:mm tt")
            };

            try
            {
                await _chatHub.Clients.Group($"conv:{conv.Id}").SendAsync("ReceiveMessage", msgDto);
            }
            catch { }

            string recipientUserId = isMentor ? conv.StudentProfile.UserId : conv.MentorProfile.UserId;
            string senderDisplay = isMentor ? conv.MentorProfile.User.FullName : conv.StudentProfile.User.FullName;

            await _notifications.CreateAsync(
                recipientUserId,
                $"New Message from {senderDisplay}",
                msg.MessageText.Length > 110 ? msg.MessageText[..110] + "..." : msg.MessageText,
                "Info",
                $"mentorship-workspace.html?convId={conv.Id}",
                category: "Messages",
                priority: "High",
                senderUserId: payload.UserId,
                relatedEntityType: "MentorshipConversation",
                relatedEntityId: conv.Id);

            return Ok(new { success = true, message = msgDto });
        }

        [HttpPost("api/workspace/conversations/{id}/messages/read")]
        public async Task<IActionResult> MarkMessagesRead(int id)
        {
            var (conv, payload, _, _) = await AuthorizeConversationAsync(id);
            if (payload == null) return Unauthorized();
            if (conv == null) return StatusCode(403);

            var unread = await _db.ChatMessages
                .Where(m => m.ConversationId == conv.Id && m.SenderUserId != payload.UserId && m.ReadAt == null)
                .ToListAsync();

            if (unread.Any())
            {
                var now = DateTime.UtcNow;
                unread.ForEach(m => m.ReadAt = now);
                await _db.SaveChangesAsync();
                try
                {
                    await _chatHub.Clients.Group($"conv:{conv.Id}").SendAsync("MessagesRead", new { conversationId = conv.Id, readerUserId = payload.UserId });
                }
                catch { }
            }

            return Ok(new { success = true, markedCount = unread.Count });
        }

        [HttpPost("api/workspace/conversations/{id}/sessions/propose")]
        public async Task<IActionResult> ProposeSession(int id, [FromBody] ProposeSessionDto dto)
        {
            var (conv, payload, isStudent, isMentor) = await AuthorizeConversationAsync(id);
            if (payload == null) return Unauthorized(new { success = false, message = "Authentication required." });
            if (conv == null) return StatusCode(403, new { success = false, message = "Access denied." });
            if (string.IsNullOrWhiteSpace(dto?.ProposedDate) || string.IsNullOrWhiteSpace(dto?.ProposedTime))
                return BadRequest(new { success = false, message = "Date and time slot are required." });

            // Check overlap against mentor's existing confirmed sessions on the same date+time window
            if (DateTime.TryParse($"{dto.ProposedDate} {dto.ProposedTime.Split('–')[0].Trim()}", out DateTime proposedDt))
            {
                bool overlap = await _db.MentorSessions.AnyAsync(s =>
                    s.MentorProfileId == conv.MentorProfileId
                    && s.Status == "Scheduled"
                    && s.ScheduledAt >= proposedDt.AddMinutes(-30)
                    && s.ScheduledAt <= proposedDt.AddMinutes(30));
                if (overlap)
                    return BadRequest(new { success = false, message = "Mentor already has another confirmed session overlapping that time slot." });
            }

            var proposal = new SessionProposal
            {
                ConversationId = conv.Id,
                ProposedByUserId = payload.UserId,
                ProposedDate = dto.ProposedDate.Trim(),
                ProposedTime = dto.ProposedTime.Trim(),
                Topic = string.IsNullOrWhiteSpace(dto.Topic) ? "1-on-1 Career Counselling & Review" : dto.Topic.Trim(),
                DurationMinutes = dto.DurationMinutes > 0 ? dto.DurationMinutes : 45,
                Status = "Proposed",
                Notes = dto.Notes?.Trim(),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            _db.SessionProposals.Add(proposal);
            await _db.SaveChangesAsync();

            string recipientUserId = isMentor ? conv.StudentProfile.UserId : conv.MentorProfile.UserId;
            string actorName = isMentor ? conv.MentorProfile.User.FullName : conv.StudentProfile.User.FullName;

            await _notifications.CreateAsync(
                recipientUserId,
                $"Session Slot Proposed by {actorName}",
                $"{proposal.Topic} on {proposal.ProposedDate} at {proposal.ProposedTime}. Open workspace to confirm or reschedule.",
                "Info",
                $"mentorship-workspace.html?convId={conv.Id}#sessions",
                category: "Sessions",
                priority: "High",
                senderUserId: payload.UserId,
                relatedEntityType: "SessionProposal",
                relatedEntityId: proposal.Id);

            return Ok(new
            {
                success = true,
                message = "Session slot proposed and partner notified!",
                proposal = new { proposal.Id, proposal.ConversationId, proposal.ProposedDate, proposal.ProposedTime, proposal.Topic, proposal.DurationMinutes, proposal.Status }
            });
        }

        [HttpPost("api/workspace/proposals/{proposalId}/respond")]
        public async Task<IActionResult> RespondToProposal(int proposalId, [FromBody] RespondProposalDto dto)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null) return Unauthorized(new { success = false, message = "Authentication required." });

            var proposal = await _db.SessionProposals
                .Include(p => p.Conversation).ThenInclude(c => c.StudentProfile).ThenInclude(s => s.User)
                .Include(p => p.Conversation).ThenInclude(c => c.MentorProfile).ThenInclude(m => m.User)
                .FirstOrDefaultAsync(p => p.Id == proposalId);
            if (proposal == null) return NotFound(new { success = false, message = "Session proposal not found." });

            var conv = proposal.Conversation;
            if (conv.StudentProfile.UserId != payload.UserId && conv.MentorProfile.UserId != payload.UserId)
                return StatusCode(403, new { success = false, message = "Access denied." });

            string decision = dto?.Decision?.Trim() ?? "Confirm";
            bool isConfirm = string.Equals(decision, "Confirm", StringComparison.OrdinalIgnoreCase);
            bool isCancel = string.Equals(decision, "Cancel", StringComparison.OrdinalIgnoreCase);

            if (isConfirm)
            {
                DateTime startDt = DateTime.TryParse($"{proposal.ProposedDate} {proposal.ProposedTime.Split('–')[0].Trim()}", out var parsed)
                    ? parsed
                    : DateTime.UtcNow.AddDays(1);

                bool overlap = await _db.MentorSessions.AnyAsync(s =>
                    s.MentorProfileId == conv.MentorProfileId
                    && s.Status == "Scheduled"
                    && s.ScheduledAt >= startDt.AddMinutes(-30)
                    && s.ScheduledAt <= startDt.AddMinutes(30));
                if (overlap)
                    return BadRequest(new { success = false, message = "Cannot confirm: overlapping confirmed session exists for this mentor." });

                var session = new MentorSession
                {
                    MentorshipRequestId = conv.MentorshipRequestId,
                    MentorProfileId = conv.MentorProfileId,
                    Topic = proposal.Topic,
                    ScheduledAt = startDt,
                    DurationMinutes = proposal.DurationMinutes,
                    Status = "Scheduled",
                    MeetingLink = $"https://meet.careerpath.edu/conv-{conv.Id}-sess-{proposal.Id}",
                    Notes = proposal.Notes
                };
                _db.MentorSessions.Add(session);
                await _db.SaveChangesAsync();

                proposal.MentorSessionId = session.Id;
                proposal.Status = "Confirmed";
                proposal.UpdatedAt = DateTime.UtcNow;
                await _db.SaveChangesAsync();

                string actor = payload.UserId == conv.MentorProfile.UserId ? conv.MentorProfile.User.FullName : conv.StudentProfile.User.FullName;
                foreach (var uid in new[] { conv.StudentProfile.UserId, conv.MentorProfile.UserId })
                {
                    await _notifications.CreateAsync(
                        uid,
                        "Session Confirmed on Calendar",
                        $"{proposal.Topic} confirmed for {proposal.ProposedDate} ({proposal.ProposedTime}) by {actor}.",
                        "Success",
                        $"mentorship-workspace.html?convId={conv.Id}#sessions",
                        category: "Sessions",
                        priority: "High",
                        senderUserId: payload.UserId,
                        relatedEntityType: "MentorSession",
                        relatedEntityId: session.Id);
                }

                return Ok(new
                {
                    success = true,
                    message = "Session confirmed in both calendars!",
                    proposal = new { proposal.Id, proposal.ConversationId, proposal.MentorSessionId, proposal.ProposedDate, proposal.ProposedTime, proposal.Topic, proposal.Status },
                    session = new { session.Id, session.Topic, session.ScheduledAt, session.DurationMinutes, session.Status, session.MeetingLink }
                });
            }

            proposal.Status = isCancel ? "Cancelled" : "RescheduleRequested";
            if (!string.IsNullOrWhiteSpace(dto?.Notes)) proposal.Notes = dto.Notes.Trim();
            proposal.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            string otherId = payload.UserId == conv.MentorProfile.UserId ? conv.StudentProfile.UserId : conv.MentorProfile.UserId;
            string actorName = payload.UserId == conv.MentorProfile.UserId ? conv.MentorProfile.User.FullName : conv.StudentProfile.User.FullName;
            await _notifications.CreateAsync(
                otherId,
                isCancel ? "Session Proposal Cancelled" : "Session Reschedule Requested",
                $"{actorName} updated '{proposal.Topic}': {proposal.Status}. {proposal.Notes}",
                "Warning",
                $"mentorship-workspace.html?convId={conv.Id}#sessions",
                category: "Sessions",
                senderUserId: payload.UserId);

            return Ok(new
            {
                success = true,
                message = $"Proposal marked {proposal.Status}.",
                proposal = new { proposal.Id, proposal.ConversationId, proposal.Status, proposal.Notes }
            });
        }

        [HttpPost("api/workspace/sessions/{sessionId}/complete")]
        public async Task<IActionResult> CompleteSession(int sessionId, [FromBody] CompleteSessionDto? dto)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null) return Unauthorized();

            var session = await _db.MentorSessions
                .Include(s => s.MentorshipRequest).ThenInclude(r => r.StudentProfile)
                .Include(s => s.MentorProfile).ThenInclude(m => m.User)
                .FirstOrDefaultAsync(s => s.Id == sessionId);
            if (session == null) return NotFound();

            if (session.MentorProfile.UserId != payload.UserId && session.MentorshipRequest.StudentProfile.UserId != payload.UserId)
                return StatusCode(403);

            session.Status = "Completed";
            if (!string.IsNullOrWhiteSpace(dto?.Notes)) session.Notes = dto.Notes.Trim();
            await _db.SaveChangesAsync();

            var conv = await _db.MentorshipConversations.FirstOrDefaultAsync(c => c.MentorshipRequestId == session.MentorshipRequestId);
            string otherId = payload.UserId == session.MentorProfile.UserId ? session.MentorshipRequest.StudentProfile.UserId : session.MentorProfile.UserId;
            await _notifications.CreateAsync(
                otherId,
                "Session Marked Completed",
                $"Session '{session.Topic}' has been marked completed.",
                "Success",
                conv != null ? $"mentorship-workspace.html?convId={conv.Id}#feedback" : "mentor-dashboard.html",
                category: "Sessions",
                senderUserId: payload.UserId);

            return Ok(new { success = true, message = "Session marked Completed." });
        }

        [HttpPost("api/workspace/conversations/{id}/feedback")]
        public async Task<IActionResult> AddFeedback(int id, [FromBody] AddMentorFeedbackDto dto)
        {
            var (conv, payload, _, isMentor) = await AuthorizeConversationAsync(id);
            if (payload == null) return Unauthorized(new { success = false, message = "Authentication required." });
            if (conv == null || !isMentor) return StatusCode(403, new { success = false, message = "Only the assigned Mentor can submit feedback." });
            if (string.IsNullOrWhiteSpace(dto?.Comments))
                return BadRequest(new { success = false, message = "Feedback comments are required." });

            var fb = new MentorFeedback
            {
                ConversationId = conv.Id,
                MentorSessionId = dto.MentorSessionId,
                StudentProfileId = conv.StudentProfileId,
                MentorProfileId = conv.MentorProfileId,
                Comments = dto.Comments.Trim(),
                ImprovementSuggestions = dto.ImprovementSuggestions?.Trim(),
                Rating = Math.Clamp(dto.Rating, 1, 5),
                CreatedAt = DateTime.UtcNow
            };
            _db.MentorFeedbacks.Add(fb);
            await _db.SaveChangesAsync();

            // Optionally append an action task to the student's active Work Plan day!
            if (!string.IsNullOrWhiteSpace(dto.NextActionTaskTitle))
            {
                var plan = await _workPlanService.GetOrCreatePlanForStudentAsync(conv.StudentProfileId, conv.StudentProfile.TargetCareerRoleId ?? 1, 2);
                var day = plan.Days.FirstOrDefault(d => d.DayNumber == plan.CurrentDay) ?? plan.Days.First();
                _db.WorkPlanTasks.Add(new WorkPlanTask
                {
                    WorkPlanDayId = day.Id,
                    OrderIndex = day.Tasks.Count + 1,
                    Title = dto.NextActionTaskTitle.Trim(),
                    Description = $"Follow-up action from Mentor feedback: {fb.Comments}",
                    EstimatedMinutes = 40,
                    Priority = "High",
                    TaskType = "Project",
                    ResourceTitle = "Mentor Feedback Task",
                    RequiresSubmission = true,
                    Status = day.Status == "Locked" ? "Locked" : "Available",
                    DueDate = DateTime.UtcNow.AddDays(2).ToString("MMM dd, yyyy")
                });
                day.EstimatedMinutes += 40;
                await _db.SaveChangesAsync();
                await _workPlanService.RecalculateProgressAsync(plan.Id);
            }

            await _notifications.CreateAsync(
                conv.StudentProfile.UserId,
                $"New Mentor Feedback from {conv.MentorProfile.User.FullName}",
                string.IsNullOrWhiteSpace(dto.NextActionTaskTitle)
                    ? fb.Comments
                    : $"{fb.Comments} Added action task: '{dto.NextActionTaskTitle}'.",
                "Success",
                $"mentorship-workspace.html?convId={conv.Id}#feedback",
                category: "Feedback",
                priority: "High",
                senderUserId: payload.UserId,
                relatedEntityType: "MentorFeedback",
                relatedEntityId: fb.Id);

            await _audit.LogAsync(payload.UserId, conv.MentorProfile.User.Email, "MentorFeedbackAdded", "Mentorship",
                HttpContext.Connection.RemoteIpAddress?.ToString(), $"Submitted feedback for {conv.StudentProfile.User.Email}");

            return Ok(new
            {
                success = true,
                message = "Feedback saved & student notified!",
                feedback = new { fb.Id, fb.ConversationId, fb.Comments, fb.ImprovementSuggestions, fb.Rating, createdAt = fb.CreatedAt.ToString("MMM dd, yyyy hh:mm tt") }
            });
        }

        [HttpGet("api/announcements")]
        public async Task<IActionResult> GetAnnouncements()
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            string role = payload?.Role ?? "Student";

            var query = _db.Announcements.Where(a => a.IsActive);
            if (role == "Student")
                query = query.Where(a => a.Audience == "All Users" || a.Audience == "Students Only");
            else if (role == "Mentor")
                query = query.Where(a => a.Audience == "All Users" || a.Audience == "Mentors Only");

            var list = await query.OrderByDescending(a => a.CreatedAt).Take(20).Select(a => new
            {
                a.Id,
                a.Title,
                a.Audience,
                a.Body,
                date = a.CreatedAt.ToString("MMM dd, yyyy")
            }).ToListAsync();

            return Ok(new { success = true, announcements = list });
        }
    }

    public class SendChatMessageDto
    {
        public string MessageText { get; set; } = string.Empty;
        public string? MessageType { get; set; }
        public string? AttachmentUrl { get; set; }
        public string? AttachmentName { get; set; }
    }

    public class ProposeSessionDto
    {
        public string ProposedDate { get; set; } = string.Empty;
        public string ProposedTime { get; set; } = string.Empty;
        public string? Topic { get; set; }
        public int DurationMinutes { get; set; } = 45;
        public string? Notes { get; set; }
    }

    public class RespondProposalDto
    {
        public string Decision { get; set; } = "Confirm"; // Confirm | Reschedule | Cancel
        public string? Notes { get; set; }
    }

    public class CompleteSessionDto
    {
        public string? Notes { get; set; }
    }

    public class AddMentorFeedbackDto
    {
        public int? MentorSessionId { get; set; }
        public string Comments { get; set; } = string.Empty;
        public string? ImprovementSuggestions { get; set; }
        public int Rating { get; set; } = 5;
        public string? NextActionTaskTitle { get; set; }
    }
}
