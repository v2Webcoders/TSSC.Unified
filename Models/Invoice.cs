using System.ComponentModel.DataAnnotations.Schema;
using System.ComponentModel.DataAnnotations;

namespace TSSC.Unified.Models
{
    [Table("Invoices")]
    public class Invoice
    {
        [Key]
        public int Id { get; set; }

        [Required, StringLength(40)]
        public string InvoiceNumber { get; set; } = string.Empty;

        public int TPRegistrationId { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal BaseAmount { get; set; }

        [Column(TypeName = "decimal(5,2)")]
        public decimal GstRate { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal GstAmount { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal TotalAmount { get; set; }

        public string? PaymentTransactionId { get; set; }

        public DateTime GeneratedOn { get; set; } = DateTime.UtcNow;

        [StringLength(255)]
        public string? GeneratedBy { get; set; }

        public string? PdfFileName { get; set; }
    }
}
