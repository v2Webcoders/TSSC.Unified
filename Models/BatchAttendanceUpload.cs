using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models
{
    [Table("BatchAttendanceUploads", Schema = "dbo")]
    public class BatchAttendanceUpload
    {
        public int Id { get; set; }

        public int BatchRecordId { get; set; }

        public string FileName { get; set; } = string.Empty;

        public string FilePath { get; set; } = string.Empty;

        public DateTime UploadedOn { get; set; }

        public string? UploadedBy { get; set; }

        [ForeignKey(nameof(BatchRecordId))]
        public virtual Batch? Batch { get; set; }

        [StringLength(450)] public string? UploadedByUserId { get; set; }
        public int TotalRows { get; set; }
        public int MarkedRows { get; set; }
        public bool IsCurrent { get; set; }
    }
}
