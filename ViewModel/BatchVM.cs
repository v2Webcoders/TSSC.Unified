using Microsoft.AspNetCore.Mvc.Rendering;
using System.ComponentModel.DataAnnotations;

namespace TSSC.Unified.ViewModel
{

    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc.Rendering;
    using System;
    using System.Collections.Generic;
    using System.ComponentModel.DataAnnotations;
    using TSSC.Unified.Models;

    public class BatchVM : IValidatableObject
    {
        // Batch type: Paid, CSR, Government
        [Required]
        [StringLength(20)]
        [Display(Name = "Batch Template")]
        public string TemplateType { get; set; } = "Paid";

        // Common fields
        [Required, StringLength(50)]
        [Display(Name = "Batch ID")]
        public string BatchId { get; set; } = string.Empty;

        [Required, DataType(DataType.Date)]
        [Display(Name = "Start Date")]
        public DateTime StartDate { get; set; } = DateTime.Today;

        [Required, DataType(DataType.Date)]
        [Display(Name = "End Date")]
        public DateTime EndDate { get; set; } = DateTime.Today;

        // Paid / CSR: linked database records
        [Display(Name = "Scheme")]
        public int? SchemeId { get; set; }

        [Display(Name = "Project Name")]
        public int? ProjectId { get; set; }

        [Display(Name = "Training Center")]
        public int? TrainingCenterId { get; set; }

        [Display(Name = "Job Role")]
        public int? JobRoleId { get; set; }

        [Display(Name = "Trainer")]
        public int? TrainerRegistrationId { get; set; }

        // Government: tracker names instead of requiring linked records
        [StringLength(200)]
        [Display(Name = "Scheme")]
        public string? ExternalSchemeName { get; set; }

        [StringLength(200)]
        [Display(Name = "Job Role (QP Code)")]
        public string? ExternalJobRoleName { get; set; }

        [StringLength(200)]
        [Display(Name = "TP Name")]
        public string? ExternalTPName { get; set; }

        [StringLength(200)]
        [Display(Name = "TC Name")]
        public string? ExternalTCName { get; set; }

        // Government tracker fields
        [StringLength(200)]
        [Display(Name = "Tracker Source")]
        public string? TrackerSource { get; set; }

        [StringLength(30)]
        [Display(Name = "Scheme Type")]
        public string? GovernmentSchemeType { get; set; }

        [StringLength(200)]
        [Display(Name = "Scheme / Program / Model")]
        public string? SchemeProgramModel { get; set; }

        [StringLength(200)]
        [Display(Name = "Sub Scheme")]
        public string? SubScheme { get; set; }

        [StringLength(100)]
        [Display(Name = "Batch Type")]
        public string? GovernmentBatchType { get; set; }

        [Range(0, int.MaxValue)]
        [Display(Name = "Batch Size")]
        public int? BatchSize { get; set; }

        [StringLength(100)]
        [Display(Name = "State")]
        public string? State { get; set; }

        [Range(0, int.MaxValue)]
        [Display(Name = "Enrolled Candidates")]
        public int? EnrolledCandidates { get; set; }

        [StringLength(200)]
        [Display(Name = "Assessment Agency Name")]
        public string? AssessmentAgencyName { get; set; }

        [StringLength(100)]
        [Display(Name = "Assessment Agency ID")]
        public string? AssessmentAgencyId { get; set; }

        [StringLength(200)]
        [Display(Name = "TP SPOC Name")]
        public string? TPSpocName { get; set; }

        [EmailAddress, StringLength(200)]
        [Display(Name = "TP SPOC Email")]
        public string? TPSpocEmail { get; set; }

        [StringLength(20)]
        [Display(Name = "TP SPOC Mobile")]
        public string? TPSpocMobile { get; set; }

        [Display(Name = "Aligned")]
        public bool? IsAligned { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "Batch Received Date")]
        public DateTime? BatchReceivedDate { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "Assigned Date")]
        public DateTime? AssignedDate { get; set; }

        [Range(typeof(decimal), "0", "999999999")]
        [Display(Name = "Rate")]
        public decimal? Rate { get; set; }

        [Range(typeof(decimal), "0", "999999999")]
        [Display(Name = "Amount")]
        public decimal? Amount { get; set; }

        [StringLength(200)]
        [Display(Name = "Manager")]
        public string? Manager { get; set; }

        [StringLength(100)]
        [Display(Name = "Current Status")]
        public string? CurrentStatus { get; set; }

        [Display(Name = "Assessment Completed")]
        public bool? IsAssessmentCompleted { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "Actual Assessment Date")]
        public DateTime? ActualAssessmentDate { get; set; }

        // Candidate Excel upload: Paid / CSR
        [Display(Name = "Upload Candidates (Excel)")]
        public IFormFile CandidateFile { get; set; }

        // Dropdown lists
        public List<SelectListItem> Schemes { get; set; } = new();
        public List<SelectListItem> Projects { get; set; } = new();
        public List<SelectListItem> Centers { get; set; } = new();
        public List<SelectListItem> JobRoles { get; set; } = new();
        public List<SelectListItem> Trainers { get; set; } = new();

        public IEnumerable<ValidationResult> Validate(
            ValidationContext validationContext)
        {
            if (TemplateType is not ("Paid" or "CSR" or "Government"))
            {
                yield return new ValidationResult(
                    "Select a valid batch template.",
                    new[] { nameof(TemplateType) });

                yield break;
            }

            if (EndDate.Date < StartDate.Date)
            {
                yield return new ValidationResult(
                    "End Date cannot be earlier than Start Date.",
                    new[] { nameof(EndDate) });
            }

            if (TemplateType == "Government")
            {
                if (string.IsNullOrWhiteSpace(ExternalSchemeName))
                    yield return new ValidationResult(
                        "Scheme is required.",
                        new[] { nameof(ExternalSchemeName) });

                if (string.IsNullOrWhiteSpace(ExternalJobRoleName))
                    yield return new ValidationResult(
                        "Job Role is required.",
                        new[] { nameof(ExternalJobRoleName) });

                if (string.IsNullOrWhiteSpace(ExternalTPName))
                    yield return new ValidationResult(
                        "TP Name is required.",
                        new[] { nameof(ExternalTPName) });

                if (string.IsNullOrWhiteSpace(ExternalTCName))
                    yield return new ValidationResult(
                        "TC Name is required.",
                        new[] { nameof(ExternalTCName) });
            }
            else
            {
                if (SchemeId is null or <= 0)
                    yield return new ValidationResult(
                        "Scheme is required.",
                        new[] { nameof(SchemeId) });

                if (ProjectId is null or <= 0)
                    yield return new ValidationResult(
                        "Project Name is required.",
                        new[] { nameof(ProjectId) });

                if (TrainingCenterId is null or <= 0)
                    yield return new ValidationResult(
                        "Training Center is required.",
                        new[] { nameof(TrainingCenterId) });

                if (JobRoleId is null or <= 0)
                    yield return new ValidationResult(
                        "Job Role is required.",
                        new[] { nameof(JobRoleId) });

                if (TrainerRegistrationId is null or <= 0)
                    yield return new ValidationResult(
                        "Trainer is required.",
                        new[] { nameof(TrainerRegistrationId) });
            }
        }
    }


    public class BatchIndexVM
    {
        public int Id { get; set; }

        public string BatchId { get; set; }

        public string TemplateType { get; set; } = string.Empty;

        public DateTime StartDate { get; set; }

        public DateTime EndDate { get; set; }

        public string Status { get; set; } = string.Empty;

        public DateTime CreatedOn { get; set; }

        public int CandidateCount { get; set; }

        // Linked names for Paid / CSR
        public string? SchemeName { get; set; }

        public string? CenterName { get; set; }

        public string? JobRoleName { get; set; }

        public string? TrainerName { get; set; }

        public string? ProjectName { get; set; }

        // Guest names for Government
        public string? ExternalSchemeName { get; set; }

        public string? ExternalJobRoleName { get; set; }

        public string? ExternalTPName { get; set; }

        public string? ExternalTCName { get; set; }

        // Government tracker summary
        public string? TrackerSource { get; set; }

        public string? GovernmentSchemeType { get; set; }

        public string? SchemeProgramModel { get; set; }

        public string? GovernmentBatchType { get; set; }

        public int? BatchSize { get; set; }

        public string? State { get; set; }

        public int? EnrolledCandidates { get; set; }

        public string? CurrentStatus { get; set; }

        public bool? IsAssessmentCompleted { get; set; }

        public DateTime? ActualAssessmentDate { get; set; }

        // Screening information
        public DateTime? MonitoringDateTime { get; set; }

        public string? MonitoringStatus { get; set; }

        public int? MonitoringId { get; set; }

        // Approval information
        public string? ApprovalRemarks { get; set; }

        public DateTime? ApprovedOn { get; set; }
        public int AttendanceMarked { get; set; }
        public int AttendancePresent { get; set; }
        public int? CurrentAttendanceUploadId { get; set; }          // BatchIndexVM
    }

    public class BatchDetailsVM
    {
        // Batch Information
        public int Id { get; set; }
        public string BatchId { get; set; } = string.Empty;

        public int SchemeId { get; set; }
        public string? SchemeName { get; set; }

        public int ProjectId { get; set; }
        public string? ProjectName { get; set; }

        public int TrainingCenterId { get; set; }
        public string? CenterName { get; set; }

        public int JobRoleId { get; set; }
        public string? JobRoleName { get; set; }

        public int TrainerRegistrationId { get; set; }
        public string? TrainerName { get; set; }

        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }


        public string? Status { get; set; }
        //public string? TemplateType { get; set; }

        public DateTime CreatedOn { get; set; }

        public DateTime? ApprovedOn { get; set; }
        public string? ApprovalRemarks { get; set; }

        // Candidate Summary
        public int TotalCandidates { get; set; }

        public string TemplateType { get; set; } = string.Empty;
        public List<BatchUploadLog> UploadHistory { get; set; } = new();

        // Enrolled Candidates
        public List<BatchCandidateDetailsVM> Candidates { get; set; } = new();
        public List<BatchAttendanceUpload> AttendanceUploads { get; set; } = new();

        // Monitoring
        public int? MonitoringId { get; set; }
        public DateTime? MonitoringDateTime { get; set; }
        public string? MonitoringStatus { get; set; }
        public DateTime? TrainingCompletedOn { get; set; }
       
        // assessment schedule (Step 8)
        public string? AssessmentAgencyName { get; set; }
        public DateTime? AssessmentScheduledDate { get; set; }
        public TimeSpan? AssessmentStartTime { get; set; }
        public string? AssessmentMode { get; set; }

        // Paid payment (Step 11): null = none yet, "Paid" = awaiting Finance, "Verified"
        public string? PaymentState { get; set; }

        // CSR certificates (Step 10)
        public int CertificatesIssued { get; set; }
    }

    public class BatchCandidateDetailsVM
    {
        public int CandidateId { get; set; }

        // Candidate details
        public string? CandidateName { get; set; }
        public string? FatherName { get; set; }
        public string? AadharNo { get; set; }
        public DateTime? DOB { get; set; }
        public string? MobileNumber { get; set; }
        public string? Email { get; set; }
        public string? Gender { get; set; }
        public string? Qualification { get; set; }
        public string? State { get; set; }
        public string? District { get; set; }

        // Enrollment details
        public string? SourceCandidateId { get; set; }
        public string? ProgramId { get; set; }
        public DateTime? EnrollmentDate { get; set; }
        public string? Status { get; set; }

        // Training details
        public string? CourseOrJobRole { get; set; }
        public DateTime? TrainingStartDate { get; set; }
        public DateTime? TrainingEndDate { get; set; }

        // Assessment
        public string? AssessmentStatus { get; set; }
        public decimal? AssessmentScore { get; set; }

        // Certification
        public string? CertificationStatus { get; set; }
        public string? CertificateNumber { get; set; }

        // Placement
        public string? PlacementStatus { get; set; }
        public string? EmployerName { get; set; }
        public DateTime? PlacementDate { get; set; }

        // CSR
        public string? ConsentOrRecordReference { get; set; }
        public string? Remarks { get; set; }

        public int? RegistrationId { get; set; }
        public bool HasDocument { get; set; }
        public string? DocumentName { get; set; }
    }


}
