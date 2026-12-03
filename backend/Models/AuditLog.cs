using System.ComponentModel.DataAnnotations;

namespace CareerAI.Models
{
    public class AuditLog
    {
        public int Id { get; set; }

        public string? UserId { get; set; }

        [StringLength(150)]
        public string? UserEmail { get; set; }

        [Required]
        [StringLength(100)]
        public string Action { get; set; } = string.Empty;

        [StringLength(50)]
        public string Category { get; set; } = "General"; // Security, Assessment, Profile, Counsellor

        [StringLength(50)]
        public string? IpAddress { get; set; }

        [StringLength(2000)]
        public string? Details { get; set; }

        public bool IsSuccess { get; set; } = true;

        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }
}
