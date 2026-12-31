using System.ComponentModel.DataAnnotations;

namespace TSSC.Unified.Models
{
    public class GrievanceMobileVerification
    {
        public int Id { get; set; }

        [Required]
        [StringLength(15)]
        public string MobileNumber { get; set; } = string.Empty;

        [Required]
        public string OtpHash { get; set; } = string.Empty;

        public DateTime ExpiresAt { get; set; }

        public bool IsVerified { get; set; }

        public bool IsUsed { get; set; }

        public int AttemptCount { get; set; }

        public DateTime CreatedDate { get; set; }

        public DateTime? VerifiedDate { get; set; }

        public DateTime? UsedDate { get; set; }
    }
}
