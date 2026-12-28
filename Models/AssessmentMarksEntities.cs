using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models
{
    [Table("BatchAssessmentResults", Schema = "dbo")]
    public class BatchAssessmentResult
    {
        public int Id { get; set; }
        public int BatchRecordId { get; set; }
        public int CandidateId { get; set; }
        [ForeignKey(nameof(CandidateId))] public Candidate? Candidate { get; set; }
        public int AttemptNo { get; set; }
        [Column(TypeName = "date")] public DateTime AssessmentDate { get; set; }
        [Column(TypeName = "decimal(8,2)")] public decimal? TheoryMarks { get; set; }
        [Column(TypeName = "decimal(8,2)")] public decimal? PracticalMarks { get; set; }
        [Column(TypeName = "decimal(8,2)")] public decimal? TotalMarks { get; set; }
        [Required, StringLength(10)] public string Result { get; set; } = "";   // Pass | Fail | Absent
        [StringLength(500)] public string? Remarks { get; set; }
        [StringLength(450)] public string? UploadedByUserId { get; set; }
        public DateTime UploadedOn { get; set; } = DateTime.UtcNow;
    }

    [Table("BatchAssessmentUploads", Schema = "dbo")]
    public class BatchAssessmentUpload
    {
        public int Id { get; set; }
        public int BatchRecordId { get; set; }
        public int AttemptNo { get; set; }
        [Required, StringLength(260)] public string FileName { get; set; } = "";
        [Required, StringLength(300)] public string FilePath { get; set; } = "";
        public int RowCount { get; set; }
        [StringLength(450)] public string? UploadedByUserId { get; set; }
        public DateTime UploadedOn { get; set; } = DateTime.UtcNow;
    }
}
// AppdbContext:
//   public DbSet<BatchAssessmentResult> BatchAssessmentResults { get; set; }
//   public DbSet<BatchAssessmentUpload> BatchAssessmentUploads { get; set; }
