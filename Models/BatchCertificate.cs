using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models
{
    [Table("BatchCertificates", Schema = "dbo")]
    public class BatchCertificate
    {
        public int Id { get; set; }
        public int BatchRecordId { get; set; }
        public int CandidateId { get; set; }
        [Required, StringLength(40)] public string CertificateNumber { get; set; } = "";
        [Required, StringLength(32)] public string VerificationToken { get; set; } = "";
        [Column(TypeName = "date")] public DateTime CertificateDate { get; set; }
        [Required, StringLength(200)] public string CandidateName { get; set; } = "";
        [Required, StringLength(200)] public string CourseName { get; set; } = "";
        [StringLength(300)] public string? PdfPath { get; set; }
        [Required, StringLength(10)] public string Status { get; set; } = "Issued";   // Issued | Revoked
        public DateTime GeneratedOn { get; set; } = DateTime.UtcNow;
        [StringLength(450)] public string? GeneratedByUserId { get; set; }
        public DateTime? LastRegeneratedOn { get; set; }
    }
}
// AppdbContext:  public DbSet<BatchCertificate> BatchCertificates { get; set; }
