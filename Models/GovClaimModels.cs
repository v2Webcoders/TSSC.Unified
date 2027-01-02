using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models
{
    // DbSets to add to AppdbContext:
    //   public DbSet<GovProjectClaim> GovProjectClaims { get; set; }
    //   public DbSet<GovFundRelease> GovFundReleases { get; set; }
    //   public DbSet<GovClaimLog> GovClaimLogs { get; set; }
    //   public DbSet<GovProjectClosure> GovProjectClosures { get; set; }
    [Table("GovProjectClaims")]
    public class GovProjectClaim
    {
        public int Id { get; set; }
        public int ProjectId { get; set; }
        public int MilestoneId { get; set; }
        [Column(TypeName = "decimal(18,2)")] public decimal ClaimAmount { get; set; }
        [StringLength(1000)] public string? EvidenceNotes { get; set; }
        public int BatchCount { get; set; }
        public int EnrolledCount { get; set; }
        public int AssessedBatchCount { get; set; }
        [Required, StringLength(20)] public string Status { get; set; } = "Draft";
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        [StringLength(256)] public string? CreatedBy { get; set; }
        public DateTime? SubmittedOn { get; set; }
        public DateTime? ValidatedOn { get; set; }
        [StringLength(256)] public string? ValidatedBy { get; set; }
        [StringLength(500)] public string? ReturnNote { get; set; }
        [Column(TypeName = "date")] public DateTime? ClientSubmittedOn { get; set; }
        [StringLength(100)] public string? ClientReference { get; set; }
        public DateTime? ReconciledOn { get; set; }
        [StringLength(256)] public string? ReconciledBy { get; set; }
        [StringLength(500)] public string? ReconcileNote { get; set; }
    }

    [Table("GovFundReleases")]
    public class GovFundRelease
    {
        public int Id { get; set; }
        public int ClaimId { get; set; }
        [Column(TypeName = "decimal(18,2)")] public decimal Amount { get; set; }
        [Column(TypeName = "date")] public DateTime ReceivedOn { get; set; }
        [Required, StringLength(100)] public string Reference { get; set; } = "";
        [StringLength(300)] public string? Remarks { get; set; }
        [StringLength(256)] public string? RecordedBy { get; set; }
        public DateTime RecordedOn { get; set; } = DateTime.UtcNow;
    }

    [Table("GovClaimLogs")]
    public class GovClaimLog
    {
        public int Id { get; set; }
        public int ClaimId { get; set; }
        [Required, StringLength(40)] public string Action { get; set; } = "";
        [StringLength(500)] public string? Note { get; set; }
        [StringLength(256)] public string? ActionBy { get; set; }
        public DateTime ActionOn { get; set; } = DateTime.UtcNow;
    }

    [Table("GovProjectClosures")]
    public class GovProjectClosure
    {
        public int Id { get; set; }
        public int ProjectId { get; set; }
        [Required, StringLength(1000)] public string Remarks { get; set; } = "";
        [StringLength(300)] public string? UtilisationCertificatePath { get; set; }
        [StringLength(300)] public string? AuditReportPath { get; set; }
        [StringLength(300)] public string? CompletionReportPath { get; set; }
        public DateTime ClosedOn { get; set; } = DateTime.UtcNow;
        [StringLength(256)] public string? ClosedBy { get; set; }
    }
}
