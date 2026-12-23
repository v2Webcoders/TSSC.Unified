using System.ComponentModel.DataAnnotations;

namespace TSSC.Unified.Models
{
    public class ProjectDocument
    {
        [Key]
        public int DocumentId { get; set; }

        [Required]
        public int ProjectId { get; set; }

        [Required]
        [StringLength(200)]
        public string DocumentName { get; set; }

        [Required]
        [StringLength(500)]
        public string DocumentPath { get; set; }

        public int UploadedBy { get; set; }

        public DateTime UploadedDate { get; set; } = DateTime.Now;
    }
}
