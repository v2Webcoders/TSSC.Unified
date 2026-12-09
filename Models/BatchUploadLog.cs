using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models;

[Table("BatchUploadLog", Schema = "dbo")]
public class BatchUploadLog
{
    public int Id { get; set; }

    public int? BatchRecordId { get; set; }

    [ForeignKey(nameof(BatchRecordId))]
    public Batch? Batch { get; set; }

    [Required, StringLength(20)]
    public string TemplateType { get; set; } = string.Empty;

    [Required, StringLength(260)]
    public string FileName { get; set; } = string.Empty;

    [StringLength(450)]
    public string? UploadedByUserId { get; set; }

    public DateTime UploadedOn { get; set; } = DateTime.UtcNow;

    public int TotalRows { get; set; }
    public int SuccessRows { get; set; }
    public int FailedRows { get; set; }

    [Required, StringLength(30)]
    public string Status { get; set; } = string.Empty;

    public string? ErrorReport { get; set; }
}