using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models
{
    [Table("BatchPayments", Schema = "dbo")]
    public class BatchPayment
    {
        public int Id { get; set; }
        public int BatchRecordId { get; set; }
        [Column(TypeName = "decimal(12,2)")] public decimal Amount { get; set; }
        [Column(TypeName = "decimal(12,2)")] public decimal FeePerCandidate { get; set; }
        public int CandidateCount { get; set; }
        [Required, StringLength(3)] public string Currency { get; set; } = "INR";
        [Required, StringLength(30)] public string Gateway { get; set; } = "";
        [Required, StringLength(100)] public string GatewayOrderId { get; set; } = "";
        [StringLength(100)] public string? GatewayPaymentId { get; set; }
        [Required, StringLength(12)] public string Status { get; set; } = "Initiated";   // Initiated | Paid | Failed | Verified | Rejected
        [StringLength(500)] public string? FailureReason { get; set; }
        public DateTime InitiatedOn { get; set; } = DateTime.UtcNow;
        [StringLength(450)] public string? InitiatedByUserId { get; set; }
        public DateTime? PaidOn { get; set; }
        public DateTime? VerifiedOn { get; set; }
        [StringLength(450)] public string? VerifiedByUserId { get; set; }
        [StringLength(500)] public string? VerifyRemarks { get; set; }
    }
}
// AppdbContext:  public DbSet<BatchPayment> BatchPayments { get; set; }
// AdminProject entity: add   [Column(TypeName = "decimal(12,2)")] public decimal? AssessmentFeePerCandidate { get; set; }
