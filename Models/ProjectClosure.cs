using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models
{
    [Table("ProjectClosures", Schema = "dbo")]
    public class ProjectClosure
    {
        public int Id { get; set; }
        public int ProjectId { get; set; }
        [Required, StringLength(12)] public string Status { get; set; } = "Reconciled";   // Reconciled | Closed

        [Column(TypeName = "decimal(14,2)")] public decimal BudgetAmount { get; set; }
        [Column(TypeName = "decimal(14,2)")] public decimal UtilTraining { get; set; }
        [Column(TypeName = "decimal(14,2)")] public decimal UtilAssessment { get; set; }
        [Column(TypeName = "decimal(14,2)")] public decimal UtilCertification { get; set; }
        [Column(TypeName = "decimal(14,2)")] public decimal UtilOther { get; set; }
        [StringLength(1000)] public string? FinanceRemarks { get; set; }
        public DateTime? ReconciledOn { get; set; }
        [StringLength(450)] public string? ReconciledByUserId { get; set; }

        [StringLength(2000)] public string? ImpactNotes { get; set; }
        [StringLength(1000)] public string? ClosingRemarks { get; set; }
        public int? TargetTotal { get; set; }
        public int? BatchCount { get; set; }
        public int? EnrolledCount { get; set; }
        public int? AssessedCount { get; set; }
        public int? PassedCount { get; set; }
        public int? FailedCount { get; set; }
        public int? AbsentCount { get; set; }
        public int? CertifiedCount { get; set; }
        public DateTime? ClosedOn { get; set; }
        [StringLength(450)] public string? ClosedByUserId { get; set; }
    }
}
// AppdbContext:  public DbSet<ProjectClosure> ProjectClosures { get; set; }
