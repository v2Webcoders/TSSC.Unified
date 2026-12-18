using System.ComponentModel.DataAnnotations.Schema;
using System.ComponentModel.DataAnnotations;

namespace TSSC.Unified.Models
{
    [Table("TPEmailLogs")]
    public class TPEmailLog
    {
        [Key] public int Id { get; set; }
        public int TPRegistrationId { get; set; }
        [StringLength(50)] public string EventCode { get; set; } = "";
        [StringLength(200)] public string Recipient { get; set; } = "";
        public bool Sent { get; set; }
        public string? Error { get; set; }
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
    }
}
