using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models;

[Table("BatchAuditLog", Schema = "dbo")]
public class BatchAuditLog
{
    public int Id { get; set; }
    public int BatchRecordId { get; set; }
    [ForeignKey(nameof(BatchRecordId))] public Batch? Batch { get; set; }
    [Required, StringLength(100)] public string FieldName { get; set; } = "";
    [StringLength(1000)] public string? OldValue { get; set; }
    [StringLength(1000)] public string? NewValue { get; set; }
    [StringLength(450)] public string? ChangedByUserId { get; set; }
    public DateTime ChangedOn { get; set; } = DateTime.UtcNow;
    [Required, StringLength(20)] public string Source { get; set; } = "Edit";
}