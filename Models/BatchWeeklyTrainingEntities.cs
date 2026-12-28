using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models
{
    [Table("BatchWeeklySubmissions", Schema = "dbo")]
    public class BatchWeeklySubmission
    {
        public int Id { get; set; }
        public int BatchRecordId { get; set; }
        [ForeignKey(nameof(BatchRecordId))] public Batch? Batch { get; set; }

        public int WeekNo { get; set; }
        [Column(TypeName = "date")] public DateTime WeekStart { get; set; }
        [Column(TypeName = "date")] public DateTime WeekEnd { get; set; }

        [StringLength(300)] public string? AttendanceFilePath { get; set; }
        [StringLength(260)] public string? AttendanceFileName { get; set; }
        public int? AttendanceTotalMarks { get; set; }
        public int? AttendancePresentMarks { get; set; }
        public DateTime? AttendanceUploadedOn { get; set; }

        public DateTime SubmittedOn { get; set; } = DateTime.UtcNow;
        [StringLength(450)] public string? SubmittedByUserId { get; set; }
        public DateTime? UpdatedOn { get; set; }
        [StringLength(450)] public string? UpdatedByUserId { get; set; }

        public ICollection<BatchWeeklyMedia> Media { get; set; } = new List<BatchWeeklyMedia>();
        public ICollection<BatchWeeklyCandidateAttendance> CandidateMarks { get; set; } = new List<BatchWeeklyCandidateAttendance>();
    }

    [Table("BatchWeeklyCandidateAttendance", Schema = "dbo")]
    public class BatchWeeklyCandidateAttendance
    {
        public int Id { get; set; }
        public int SubmissionId { get; set; }
        [ForeignKey(nameof(SubmissionId))] public BatchWeeklySubmission? Submission { get; set; }
        public int CandidateId { get; set; }
        public int MarkedDays { get; set; }
        public int PresentDays { get; set; }
    }

    [Table("BatchWeeklyMedia", Schema = "dbo")]
    public class BatchWeeklyMedia
    {
        public int Id { get; set; }
        public int SubmissionId { get; set; }
        [ForeignKey(nameof(SubmissionId))] public BatchWeeklySubmission? Submission { get; set; }

        [Required, StringLength(10)] public string MediaType { get; set; } = "Photo"; // Photo | Video
        [StringLength(300)] public string? FilePath { get; set; }
        [StringLength(260)] public string? OriginalName { get; set; }
        [StringLength(100)] public string? ContentType { get; set; }
        [StringLength(500)] public string? Url { get; set; }
        public DateTime UploadedOn { get; set; } = DateTime.UtcNow;
    }
}
// AppdbContext:
//   public DbSet<BatchWeeklySubmission> BatchWeeklySubmissions { get; set; }
//   public DbSet<BatchWeeklyMedia> BatchWeeklyMedia { get; set; }
//   public DbSet<BatchWeeklyCandidateAttendance> BatchWeeklyCandidateAttendance { get; set; }
//
// Also add to class Batch (Models):
//   public DateTime? TrainingCompletedOn { get; set; }
//   [StringLength(450)] public string? TrainingCompletedByUserId { get; set; }
//   [StringLength(500)] public string? TrainingCompletionRemarks { get; set; }
