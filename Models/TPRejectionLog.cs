using System.ComponentModel.DataAnnotations.Schema;
using System.ComponentModel.DataAnnotations;

namespace TSSC.Unified.Models
{
    public class TPRejectionLog
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int TPRegistrationId { get; set; }

        [Required]
        [StringLength(50)]
        public string StageCode { get; set; } = null!;

        public string? Remarks { get; set; }

        [StringLength(255)]
        public string? RejectedBy { get; set; }

        public DateTime RejectedOn { get; set; }

        public DateTime? ResubmittedOn { get; set; }

        // Navigation property
        [ForeignKey(nameof(TPRegistrationId))]
        public virtual TPRegistration? TPRegistration { get; set; }
    }
}
