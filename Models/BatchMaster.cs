using Microsoft.AspNetCore.Mvc.Rendering;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models
{
    public class BatchMaster
    {
        [Key]
        public int Id { get; set; }

        [StringLength(50)]
        public string? BatchCode { get; set; }

        [StringLength(200)]
        public string? BatchName { get; set; } = string.Empty;

        // Foreign Key - JobRoles
        [Required]
        public int JobRoleId { get; set; }

        [ForeignKey(nameof(JobRoleId))]
        public  JobRole? JobRole { get; set; }

        public int? TPId { get; set; }

        [ForeignKey(nameof(TPId))]
        public TPRegistration? TPRegistration { get; set; }
        // Batch dates
        public DateTime? StartDate { get; set; }

        public DateTime? EndDate { get; set; }

        // Trainer
        [StringLength(500)]
        public string? BatchMasterTrainer { get; set; }

        // Status
        [Required]
        [StringLength(50)]
        public string Status { get; set; } = "Active";

        // Audit fields
        public DateTime CreatedDate { get; set; }

        public DateTime? UpdatedDate { get; set; }

        public string? CreatedBy { get; set; }

        public string? UpdatedBy { get; set; }
        public int? AssessmentAgencyId { get; set; }

        [ForeignKey(nameof(AssessmentAgencyId))]
        public virtual AssessmentAgency? AssessmentAgency { get; set; }

        public string? AssignedBy { get; set; }

        public DateTime? AssignedDate { get; set; }
        [StringLength(50)]
        public string AgencyApprovalStatus { get; set; } = "Pending";

        public string? VerticalHeadApprovedBy { get; set; }

        public DateTime? VerticalHeadApprovedDate { get; set; }
        public bool EmailSent { get; set; } = false;
        public bool AgencySent { get; set; } = false;
        public DateTime? AgencySentDate { get; set; }
        public bool ResultUploaded { get; set; } = false;

        public DateTime? ResultUploadedDate { get; set; }

        [StringLength(255)]
        public string? ResultFileName { get; set; }

        [StringLength(500)]
        public string? ResultFilePath { get; set; }
        public virtual ICollection<BatchMasterTrainer> BatchMasterTrainers
        { get; set; } = new List<BatchMasterTrainer>();


        // =====================================
        // DOMAIN TRAINING
        // =====================================

        public DateTime? DomainStartDate { get; set; }

        public DateTime? DomainEndDate { get; set; }

        public int? DomainMasterTrainerId { get; set; }

        [ForeignKey(nameof(DomainMasterTrainerId))]
        public virtual TrainerRegistration? DomainMasterTrainer { get; set; }

        public int? DomainAssessmentAgencyId { get; set; }

        [ForeignKey(nameof(DomainAssessmentAgencyId))]
        public virtual AssessmentAgency? DomainAssessmentAgency { get; set; }

        public string? DomainAssignedBy { get; set; }

        public DateTime? DomainAssignedDate { get; set; }



        // =====================================
        // PLATFORM TRAINING
        // =====================================

        public DateTime? PlatformStartDate { get; set; }

        public DateTime? PlatformEndDate { get; set; }

        public int? PlatformMasterTrainerId { get; set; }

        [ForeignKey(nameof(PlatformMasterTrainerId))]
        public virtual TrainerRegistration? PlatformMasterTrainer { get; set; }

        public int? PlatformAssessmentAgencyId { get; set; }

        [ForeignKey(nameof(PlatformAssessmentAgencyId))]
        public virtual AssessmentAgency? PlatformAssessmentAgency { get; set; }

        public string? PlatformAssignedBy { get; set; }

        public DateTime? PlatformAssignedDate { get; set; }
        // Domain Result
        public bool DomainResultUploaded { get; set; }
        public DateTime? DomainResultUploadedDate { get; set; }
        public string? DomainResultFileName { get; set; }
        public string? DomainResultFilePath { get; set; }

        // Platform Result
        public bool PlatformResultUploaded { get; set; }
        public DateTime? PlatformResultUploadedDate { get; set; }
        public string? PlatformResultFileName { get; set; }
        public string? PlatformResultFilePath { get; set; }
        public DateTime? AgencyReassignDate { get; set; }

        public DateTime? MasterTrainerReassignDate { get; set; }

    }
}
