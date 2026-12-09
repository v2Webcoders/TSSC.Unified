using System.ComponentModel.DataAnnotations.Schema;
using System.ComponentModel.DataAnnotations;

namespace TSSC.Unified.Models
{
    public class MembershipFeePlan
    {
        [Key]
        public int Id { get; set; }

        // Associate / Industry / Academia
        [Required, StringLength(50)]
        public string Category { get; set; } = string.Empty;

        // Associate / Industry / Platinum Industry / College / University
        [Required, StringLength(100)]
        public string PlanName { get; set; } = string.Empty;

        public int DurationYears { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Fee { get; set; }

        public bool IsActive { get; set; } = true;

        public int DisplayOrder { get; set; }
    }
}
