using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models
{
    [Table("ProjectCandidateRegistrations", Schema = "dbo")]
    public class ProjectCandidateRegistration
    {
        public int Id { get; set; }

        public int AdminProjectId { get; set; }   // AdminProjects.ProjectId
        public int TpId { get; set; }             // TPRegistrations.Id
        public int CandidateId { get; set; }

        [ForeignKey(nameof(CandidateId))]
        public Candidate? Candidate { get; set; }

        [StringLength(50)] public string? SourceCandidateId { get; set; }
        [StringLength(50)] public string? ProgramId { get; set; }

        // Registration | BatchUpload
        [Required, StringLength(20)] public string Source { get; set; } = "Registration";

        // Registered | Approved | Rejected | Assigned
        [Required, StringLength(20)] public string Status { get; set; } = "Registered";

        [StringLength(500)] public string? TpRemarks { get; set; }

        public DateTime RegisteredOn { get; set; } = DateTime.UtcNow;
        [StringLength(450)] public string? RegisteredByUserId { get; set; }

        public DateTime? ReviewedOn { get; set; }
        [StringLength(450)] public string? ReviewedByUserId { get; set; }
        [StringLength(500)] public string? ReviewRemarks { get; set; }

        public int? BatchRecordId { get; set; }
        [ForeignKey(nameof(BatchRecordId))]
        public Batch? Batch { get; set; }
        public DateTime? AssignedOn { get; set; }
        [StringLength(450)] public string? AssignedByUserId { get; set; }
        [StringLength(300)] public string? DocumentPath { get; set; }
        [StringLength(260)] public string? DocumentOriginalName { get; set; }
        [StringLength(100)] public string? DocumentContentType { get; set; }
        public DateTime? DocumentUploadedOn { get; set; }
        [StringLength(450)] public string? DocumentUploadedByUserId { get; set; }

    }
}
// In AppdbContext add:
//   public DbSet<ProjectCandidateRegistration> ProjectCandidateRegistrations { get; set; }
