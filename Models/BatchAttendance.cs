using System.ComponentModel.DataAnnotations.Schema;
using System.ComponentModel.DataAnnotations;

namespace TSSC.Unified.Models
{
    [Table("BatchAttendance", Schema = "dbo")]
    public class BatchAttendance
    {
        public int Id { get; set; }
        public int BatchRecordId { get; set; }
        public int BatchCandidateId { get; set; }
        public int UploadId { get; set; }
        [DataType(DataType.Date)] public DateTime AttendanceDate { get; set; }
        [Required, StringLength(10)] public string Status { get; set; } = "";
        public TimeSpan? InTime { get; set; }
        public TimeSpan? OutTime { get; set; }
        [StringLength(500)] public string? Remarks { get; set; }
    }
}
