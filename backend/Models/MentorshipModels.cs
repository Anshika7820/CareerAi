using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CareerAI.Models
{
    public class MentorshipRequest
    {
        public int Id { get; set; }

        public int StudentProfileId { get; set; }

        public int MentorProfileId { get; set; }

        [StringLength(1000)]
        public string? Message { get; set; }

        [StringLength(500)]
        public string? AreasOfHelp { get; set; } // comma-separated

        [StringLength(150)]
        public string? TargetCareerTitle { get; set; }

        [StringLength(40)]
        public string? PreferredDate { get; set; }

        [StringLength(50)]
        public string? PreferredTime { get; set; }

        [StringLength(50)]
        public string Status { get; set; } = "Pending"; // Pending, Accepted, Rejected, Cancelled

        public DateTime RequestedAt { get; set; } = DateTime.UtcNow;

        public DateTime? RespondedAt { get; set; }

        [StringLength(500)]
        public string? MentorResponse { get; set; }

        // Navigation
        [ForeignKey("StudentProfileId")]
        public StudentProfile StudentProfile { get; set; } = null!;

        [ForeignKey("MentorProfileId")]
        public MentorProfile MentorProfile { get; set; } = null!;

        public ICollection<MentorSession> Sessions { get; set; } = new List<MentorSession>();
    }

    public class MentorSession
    {
        public int Id { get; set; }

        public int MentorshipRequestId { get; set; }

        public int MentorProfileId { get; set; }

        [StringLength(200)]
        public string? Topic { get; set; }

        public DateTime ScheduledAt { get; set; }

        public int DurationMinutes { get; set; } = 60;

        [StringLength(50)]
        public string Status { get; set; } = "Scheduled"; // Scheduled, Completed, Cancelled

        [StringLength(500)]
        public string? MeetingLink { get; set; }

        [StringLength(1000)]
        public string? Notes { get; set; }

        // Navigation
        [ForeignKey("MentorshipRequestId")]
        public MentorshipRequest MentorshipRequest { get; set; } = null!;

        [ForeignKey("MentorProfileId")]
        public MentorProfile MentorProfile { get; set; } = null!;
    }

    public class Notification
    {
        public int Id { get; set; }

        [Required]
        public string UserId { get; set; } = string.Empty;

        [Required]
        [StringLength(200)]
        public string Title { get; set; } = string.Empty;

        [StringLength(500)]
        public string? Message { get; set; }

        [StringLength(50)]
        public string Type { get; set; } = "Info"; // Info, Success, Warning, Error

        [StringLength(50)]
        public string Category { get; set; } = "System"; // Mentorship, Messages, WorkPlan, Assessment, Learning, Projects, Feedback, Sessions, Career, System

        [StringLength(20)]
        public string Priority { get; set; } = "Normal"; // Normal, High, Urgent

        public string? SenderUserId { get; set; }

        [StringLength(60)]
        public string? RelatedEntityType { get; set; }

        public int? RelatedEntityId { get; set; }

        public bool IsRead { get; set; } = false;

        public bool IsArchived { get; set; } = false;

        public DateTime? ReadAt { get; set; }

        [StringLength(200)]
        public string? ActionUrl { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // Navigation
        [ForeignKey("UserId")]
        public ApplicationUser User { get; set; } = null!;
    }

    public class MentorshipConversation
    {
        public int Id { get; set; }
        public int MentorshipRequestId { get; set; }
        public int StudentProfileId { get; set; }
        public int MentorProfileId { get; set; }
        [StringLength(30)]
        public string Status { get; set; } = "Active"; // Active, Archived
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        [ForeignKey("MentorshipRequestId")]
        public MentorshipRequest MentorshipRequest { get; set; } = null!;
        [ForeignKey("StudentProfileId")]
        public StudentProfile StudentProfile { get; set; } = null!;
        [ForeignKey("MentorProfileId")]
        public MentorProfile MentorProfile { get; set; } = null!;
        public ICollection<ChatMessage> Messages { get; set; } = new List<ChatMessage>();
    }

    public class ChatMessage
    {
        public int Id { get; set; }
        public int ConversationId { get; set; }
        [Required]
        public string SenderUserId { get; set; } = string.Empty;
        [StringLength(30)]
        public string SenderRole { get; set; } = "Student";
        [Required]
        [StringLength(2000)]
        public string MessageText { get; set; } = string.Empty;
        [StringLength(30)]
        public string MessageType { get; set; } = "Text"; // Text, Resource, Task, Session
        [StringLength(500)]
        public string? AttachmentUrl { get; set; }
        [StringLength(200)]
        public string? AttachmentName { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? ReadAt { get; set; }

        [ForeignKey("ConversationId")]
        public MentorshipConversation Conversation { get; set; } = null!;
    }

    public class SessionProposal
    {
        public int Id { get; set; }
        public int ConversationId { get; set; }
        public int? MentorSessionId { get; set; }
        [Required]
        public string ProposedByUserId { get; set; } = string.Empty;
        [StringLength(30)]
        public string ProposedDate { get; set; } = string.Empty;
        [StringLength(40)]
        public string ProposedTime { get; set; } = string.Empty;
        [StringLength(200)]
        public string Topic { get; set; } = "Career Counselling Session";
        public int DurationMinutes { get; set; } = 45;
        [StringLength(40)]
        public string Status { get; set; } = "Proposed"; // Proposed, Confirmed, RescheduleRequested, Cancelled, Completed
        [StringLength(500)]
        public string? Notes { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        [ForeignKey("ConversationId")]
        public MentorshipConversation Conversation { get; set; } = null!;
    }

    public class MentorFeedback
    {
        public int Id { get; set; }
        public int ConversationId { get; set; }
        public int? MentorSessionId { get; set; }
        public int StudentProfileId { get; set; }
        public int MentorProfileId { get; set; }
        [Required]
        [StringLength(1500)]
        public string Comments { get; set; } = string.Empty;
        [StringLength(1500)]
        public string? ImprovementSuggestions { get; set; }
        public int Rating { get; set; } = 5;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        [ForeignKey("ConversationId")]
        public MentorshipConversation Conversation { get; set; } = null!;
    }

    public class Announcement
    {
        public int Id { get; set; }
        [Required]
        [StringLength(200)]
        public string Title { get; set; } = string.Empty;
        [StringLength(50)]
        public string Audience { get; set; } = "All Users"; // All Users, Students Only, Mentors Only
        [Required]
        [StringLength(1500)]
        public string Body { get; set; } = string.Empty;
        public string? CreatedByUserId { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class PaymentTransaction
    {
        public int Id { get; set; }

        [Required]
        [StringLength(100)]
        public string OrderId { get; set; } = string.Empty;

        [StringLength(100)]
        public string? PaymentId { get; set; }

        [StringLength(200)]
        public string? Signature { get; set; }

        [Required]
        public string StudentUserId { get; set; } = string.Empty;

        [StringLength(120)]
        public string StudentName { get; set; } = string.Empty;

        public int MentorProfileId { get; set; }

        [StringLength(120)]
        public string MentorName { get; set; } = string.Empty;

        public int? MentorshipRequestId { get; set; }

        [StringLength(120)]
        public string SessionType { get; set; } = "Career Guidance (45 min)";

        [StringLength(30)]
        public string? PreferredDate { get; set; }

        [StringLength(50)]
        public string? PreferredTime { get; set; }

        public int AmountInr { get; set; } = 499;

        [StringLength(10)]
        public string Currency { get; set; } = "INR";

        [StringLength(50)]
        public string Gateway { get; set; } = "Razorpay Test Mode";

        [StringLength(50)]
        public string PaymentMethod { get; set; } = "UPI";

        [StringLength(30)]
        public string Status { get; set; } = "Created"; // Created, Paid, Failed

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
