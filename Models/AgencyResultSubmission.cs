using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models
{
    // Add to AppdbContext:  public DbSet<AgencyResultSubmission> AgencyResultSubmissions { get; set; }
    [Table("AgencyResultSubmissions", Schema = "dbo")]
    public class AgencyResultSubmission
    {
        public int Id { get; set; }
        public int BatchRecordId { get; set; }
        public int AttemptNo { get; set; }
        public int AgencyRefId { get; set; }
        [Required, StringLength(10)] public string Status { get; set; } = "Submitted";   // Submitted | Returned | Approved
        public string ResultFileName { get; set; } = "";
        public string ResultFilePath { get; set; } = "";
        public string AttendanceFileName { get; set; } = "";
        public string AttendanceFilePath { get; set; } = "";
        public string MarksFileName { get; set; } = "";
        public string MarksFilePath { get; set; } = "";
        public int RowCount { get; set; }
        public int PassCount { get; set; }
        public int FailCount { get; set; }
        public int AbsentCount { get; set; }
        public string? SubmittedByUserId { get; set; }
        public DateTime SubmittedOn { get; set; }
        public string? ReviewedByUserId { get; set; }
        public DateTime? ReviewedOn { get; set; }
        public string? ReturnRemarks { get; set; }
    }
}
