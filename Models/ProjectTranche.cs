using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models
{
    public class ProjectTranche
    {
        [Key]
        public int TrancheId { get; set; }

        [Required]
        public int ProjectId { get; set; }

        [Required]
        [StringLength(100)]
        public string TrancheNumber { get; set; }

        [Required]
        [Column(TypeName = "decimal(18,2)")]
        public decimal ReceivedAmount { get; set; }

        [Required]
        [Column(TypeName = "date")]
        public DateTime ReceivedDate { get; set; }

        [Required]
        [StringLength(200)]
        public string FundingOrganization { get; set; }

        [Required]
        [StringLength(100)]
        public string UTRNumber { get; set; }

        [StringLength(50)]
        public string? PaymentMode { get; set; }

        [StringLength(500)]
        public string? SupportingDocument { get; set; }

        public string? Remarks { get; set; }

        public int CreatedBy { get; set; }

        public DateTime CreatedDate { get; set; } = DateTime.Now;
    }
}
