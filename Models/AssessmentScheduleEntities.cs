using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models
{
    [Table("BatchAssessmentSchedules", Schema = "dbo")]
    public class BatchAssessmentSchedule
    {
        public int Id { get; set; }
        public int BatchRecordId { get; set; }
        public int AssessmentAgencyRefId { get; set; }
        [Column(TypeName = "date")] public DateTime AssessmentDate { get; set; }
        public TimeSpan? StartTime { get; set; }
        [Required, StringLength(20)] public string Mode { get; set; } = "Offline";
        [StringLength(500)] public string? Remarks { get; set; }
        public int EligibleCandidates { get; set; }
        [StringLength(450)] public string? ScheduledByUserId { get; set; }
        public DateTime ScheduledOn { get; set; } = DateTime.UtcNow;
    }
}
// AppdbContext:  public DbSet<BatchAssessmentSchedule> BatchAssessmentSchedules { get; set; }
//
// Add to class Batch (Models). AssessmentAgencyRefId (int?) already exists:
//   [Column(TypeName = "date")] public DateTime? AssessmentScheduledDate { get; set; }
//   public TimeSpan? AssessmentStartTime { get; set; }
//   [StringLength(20)]  public string? AssessmentMode { get; set; }
//   [StringLength(500)] public string? AssessmentScheduleRemarks { get; set; }
//   [StringLength(450)] public string? AssessmentScheduledByUserId { get; set; }
//   public DateTime? AssessmentScheduledOn { get; set; }
