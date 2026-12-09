using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models
{
    public class TrainerInvoice
    {
        public int Id { get; set; }

        [Required]
        public string InvoiceNumber { get; set; } = string.Empty;

        public int TrainerRegistrationId { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal BaseAmount { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal TotalAmount { get; set; }

        public DateTime GeneratedOn { get; set; }

        public string? GeneratedBy { get; set; }

        public string? PdfFileName { get; set; }

        [ForeignKey(nameof(TrainerRegistrationId))]
        public virtual TrainerRegistration? TrainerRegistration { get; set; }
    }
}
