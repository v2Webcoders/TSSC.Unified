using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models
{
    [Table("BatchClosures", Schema = "dbo")]
    public class BatchClosure
    {
        public int Id { get; set; }
        public int BatchRecordId { get; set; }
        [StringLength(10)] public string? AssessmentRoute { get; set; }
        public int EnrolledCount { get; set; }
        public int AssessedCount { get; set; }
        public int PassedCount { get; set; }
        public int FailedCount { get; set; }
        public int AbsentCount { get; set; }
        public int CertifiedCount { get; set; }
        [Column(TypeName = "decimal(12,2)")] public decimal AssessmentFeeCollected { get; set; }
        [Column(TypeName = "decimal(12,2)")] public decimal OtherCollections { get; set; }
        [Column(TypeName = "decimal(12,2)")] public decimal AssessmentAgencyCost { get; set; }
        [Column(TypeName = "decimal(12,2)")] public decimal OtherCosts { get; set; }
        [Column(TypeName = "decimal(12,2)")] public decimal RefundAmount { get; set; }
        [StringLength(500)] public string? RefundReason { get; set; }
        public int? AllocationTarget { get; set; }
        public int? AllocationEnrolled { get; set; }
        public int? AllocationPassed { get; set; }
        [Column(TypeName = "decimal(12,2)")] public decimal NetRevenue { get; set; }
        [Required, StringLength(1000)] public string Remarks { get; set; } = "";
        [Required, StringLength(10)] public string Status { get; set; } = "Closed";
        public DateTime ClosedOn { get; set; } = DateTime.UtcNow;
        [StringLength(450)] public string? ClosedByUserId { get; set; }
    }
}
// AppdbContext:  public DbSet<BatchClosure> BatchClosures { get; set; }
