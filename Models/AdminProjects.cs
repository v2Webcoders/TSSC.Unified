using System.ComponentModel.DataAnnotations.Schema;
using System.ComponentModel.DataAnnotations;
using NuGet.ProjectModel;

namespace TSSC.Unified.Models
{
    [Table("AdminProjects", Schema = "dbo")]
    public class AdminProject
    {
        [Key]
        public int ProjectId { get; set; }

        public int ProjectTypeId { get; set; }
        [ForeignKey(nameof(ProjectTypeId))]
        public ProjectType? ProjectType { get; set; }

        [Required, StringLength(200)]
        public string ProjectName { get; set; } = string.Empty;

        [StringLength(50)]
        public string? Department { get; set; }

        public string? ProjectDescription { get; set; }

        [Column(TypeName = "date")]
        public DateTime StartDate { get; set; }

        [Column(TypeName = "date")]
        public DateTime EndDate { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? ProjectCost { get; set; }

        public int? ProjectLocationId { get; set; }
        public int ProjectManagerId { get; set; }
        public int? BusinessHeadId { get; set; }

        [StringLength(500)]
        public string? Attachment { get; set; }

        [StringLength(450)]
        public string? CreatedBy { get; set; }

        [Column(TypeName = "datetime")]
        public DateTime CreatedDate { get; set; } = DateTime.Now;

        [StringLength(450)]
        public string? ModifiedBy { get; set; }

        [Column(TypeName = "datetime")]
        public DateTime? ModifiedDate { get; set; }

        public bool IsActive { get; set; } = true;

        public int? ProjectSubTypeId { get; set; }

        // Business Head review
        [StringLength(30)]
        public string? BusinessHeadStatus { get; set; }
        public string? BusinessHeadRemarks { get; set; }
        public int? BusinessHeadReviewedBy { get; set; }
        [Column(TypeName = "datetime")]
        public DateTime? BusinessHeadReviewedDate { get; set; }

        // CEO review
        [StringLength(30)]
        public string? CEOStatus { get; set; }
        public string? CEORemarks { get; set; }
        public int? CEOReviewedBy { get; set; }
        [Column(TypeName = "datetime")]
        public DateTime? CEOReviewedDate { get; set; }
        [Column(TypeName = "datetime")]
        public DateTime? SubmittedToCEODate { get; set; }

        // Progress statuses
        [Required, StringLength(30)]
        public string ProjectApprovalStatus { get; set; } = "Pending";
        [Required, StringLength(30)]
        public string InfrastructureSetupStatus { get; set; } = "Pending";
        [Required, StringLength(30)]
        public string TrainerAssignmentStatus { get; set; } = "Pending";
        [Required, StringLength(30)]
        public string BatchCreationStatus { get; set; } = "Pending";
        [Required, StringLength(30)]
        public string TrainingStartStatus { get; set; } = "Pending";
        [Required, StringLength(30)]
        public string AssessmentStatus { get; set; } = "Pending";
        [Required, StringLength(30)]
        public string CertificationStatus { get; set; } = "Pending";

        public int? TotalTarget { get; set; }
        [Column(TypeName = "decimal(12,2)")] public decimal? AssessmentFeePerCandidate { get; set; }
    }

    [Table("ProjectType", Schema = "dbo")]
    public class ProjectType
    {
        [Key]
        public int ProjectTypeId { get; set; }

        [Required, StringLength(150)]
        public string ProjectTypeName { get; set; } = string.Empty;

        [StringLength(500)]
        public string? Description { get; set; }

        public bool IsActive { get; set; } = true;

        [Column(TypeName = "datetime")]
        public DateTime CreatedDate { get; set; } = DateTime.Now;

        [StringLength(100)]
        public string? CreatedBy { get; set; }

        [Column(TypeName = "datetime")]
        public DateTime? ModifiedDate { get; set; }

        [StringLength(100)]
        public string? ModifiedBy { get; set; }

        public int? ParentProjectTypeId { get; set; }

        [ForeignKey(nameof(ParentProjectTypeId))]
        public ProjectType? ParentProjectType { get; set; }
    }
}
