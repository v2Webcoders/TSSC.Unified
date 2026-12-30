using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models
{
    [Table("BatchMonitoringFlags", Schema = "dbo")]
    public class BatchMonitoringFlag
    {
        public int Id { get; set; }
        public int BatchId { get; set; }
        [Required, StringLength(500)] public string Reason { get; set; } = "";
        [Required, StringLength(12)] public string Status { get; set; } = "Open";   // Open | Scheduled | Resolved | Dismissed
        public int? BatchMonitoringId { get; set; }
        public DateTime FlaggedOn { get; set; } = DateTime.UtcNow;
        [StringLength(450)] public string? FlaggedByUserId { get; set; }
        public DateTime? ClosedOn { get; set; }
        [StringLength(450)] public string? ClosedByUserId { get; set; }
        [StringLength(500)] public string? ClosingNote { get; set; }
    }

    [Table("BatchInspectionReports", Schema = "dbo")]
    public class BatchInspectionReport
    {
        public int Id { get; set; }
        public int BatchMonitoringId { get; set; }
        [ForeignKey(nameof(BatchMonitoringId))] public BatchMonitoring BatchMonitoring { get; set; } = null!;
        [Required] public string SubmittedByUserId { get; set; } = "";
        public DateTime SubmittedOn { get; set; } = DateTime.UtcNow;

        [Required, StringLength(50)] public string CentreId { get; set; } = "";
        [Required, StringLength(100)] public string State { get; set; } = "";
        [Required, StringLength(150)] public string SpocName { get; set; } = "";
        [Required, StringLength(20)] public string ContactNumber { get; set; } = "";

        public int TotalTrainees { get; set; }
        public int PresentCount { get; set; }
        public int AbsentCount { get; set; }
        public int DropOutCount { get; set; }

        public bool TrainerNameVerified { get; set; }       [StringLength(300)] public string? TrainerNameVerifiedRemarks { get; set; }
        public bool TrainerDetailsAvailable { get; set; }   [StringLength(300)] public string? TrainerDetailsAvailableRemarks { get; set; }
        public bool TrainerAssignedToBatch { get; set; }    [StringLength(300)] public string? TrainerAssignedToBatchRemarks { get; set; }

        public bool QaTrainerDone { get; set; }             [StringLength(300)] public string? QaTrainerDoneRemarks { get; set; }
        public bool QaTraineeDone { get; set; }             [StringLength(300)] public string? QaTraineeDoneRemarks { get; set; }
        [Required, StringLength(10)] public string SupportingDocsStatus { get; set; } = "Pending";
        [StringLength(300)] public string? SupportingDocsStatusRemarks { get; set; }
        [Required, StringLength(10)] public string VideoRecordsStatus { get; set; } = "Pending";
        [StringLength(300)] public string? VideoRecordsStatusRemarks { get; set; }

        [Required, StringLength(20)] public string FinalStatus { get; set; } = "Pending";   // Completed | Pending | RequiresFollowUp
        [Required, StringLength(2000)] public string Observations { get; set; } = "";

        [Required, StringLength(150)] public string InspectedBy { get; set; } = "";
        [Column(TypeName = "date")] public DateTime InspectionDate { get; set; }

        [StringLength(500)] public string? MonitoringPhotosPath { get; set; }
        [StringLength(500)] public string? SupportingDocumentPath { get; set; }
    }
}
// AppdbContext:
//   public DbSet<BatchMonitoringFlag> BatchMonitoringFlags { get; set; }
//   public DbSet<BatchInspectionReport> BatchInspectionReports { get; set; }
