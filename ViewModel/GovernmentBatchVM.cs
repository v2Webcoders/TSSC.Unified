using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using TSSC.Unified.Models;
using TSSC.Unified.Services;

namespace TSSC.Unified.ViewModel
{
    public class GovernmentBatchVM : IValidatableObject
    {
        // Common batch details
        [Required]
        [StringLength(20)]
        public string TemplateType { get; set; } = "Government";


        [Required]
        [StringLength(50)]
        [Display(Name = "Batch ID")]
        public string BatchId { get; set; } = string.Empty;

        [Required]
        [DataType(DataType.Date)]
        [Display(Name = "Start Date")]
        public DateTime StartDate { get; set; } = DateTime.Today;

        [Required]
        [DataType(DataType.Date)]
        [Display(Name = "End Date")]
        public DateTime EndDate { get; set; } = DateTime.Today;


        // Government batch reference details

        [Required]
        [StringLength(200)]
        [Display(Name = "Scheme")]
        public string ExternalSchemeName { get; set; } = string.Empty;

        [Required]
        [StringLength(200)]
        [Display(Name = "Job Role (QP Code)")]
        public string ExternalJobRoleName { get; set; } = string.Empty;

        [Required]
        [StringLength(200)]
        [Display(Name = "TP Name")]
        public string ExternalTPName { get; set; } = string.Empty;

        [Required]
        [StringLength(200)]
        [Display(Name = "TC Name")]
        public string ExternalTCName { get; set; } = string.Empty;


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


        // Assessment Agency

        [StringLength(200)]
        [Display(Name = "Assessment Agency Name")]
        public string? AssessmentAgencyName { get; set; }

        [StringLength(100)]
        [Display(Name = "Assessment Agency ID")]
        public string? AssessmentAgencyId { get; set; }


        // TP SPOC details

        [StringLength(200)]
        [Display(Name = "TP SPOC Name")]
        public string? TPSpocName { get; set; }

        [EmailAddress]
        [StringLength(200)]
        [Display(Name = "TP SPOC Email")]
        public string? TPSpocEmail { get; set; }

        [StringLength(20)]
        [Display(Name = "TP SPOC Mobile")]
        public string? TPSpocMobile { get; set; }


        // Alignment and assignment

        [Display(Name = "Aligned")]
        public bool? IsAligned { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "Batch Received Date")]
        public DateTime? BatchReceivedDate { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "Assigned Date")]
        public DateTime? AssignedDate { get; set; }


        // Commercial details

        [Range(typeof(decimal), "0", "999999999")]
        [Display(Name = "Rate")]
        public decimal? Rate { get; set; }

        [Range(typeof(decimal), "0", "999999999")]
        [Display(Name = "Amount")]
        public decimal? Amount { get; set; }

        [StringLength(200)]
        [Display(Name = "Manager")]
        public string? Manager { get; set; }


        // Status and assessment

        [StringLength(100)]
        [Display(Name = "Current Status")]
        public string? CurrentStatus { get; set; }

        [Display(Name = "Assessment Completed")]
        public bool? IsAssessmentCompleted { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "Actual Assessment Date")]
        public DateTime? ActualAssessmentDate { get; set; }


        // Government Excel upload

        [Required(ErrorMessage = "Please upload the Government Batch Excel file.")]
        [Display(Name = "Government Batch Excel File")]
        public IFormFile? GovernmentFile { get; set; }


        // Custom validation

        public IEnumerable<ValidationResult> Validate(
            ValidationContext validationContext)
        {
            if (EndDate.Date < StartDate.Date)
            {
                yield return new ValidationResult(
                    "End Date cannot be earlier than Start Date.",
                    new[] { nameof(EndDate) });
            }

            if (ActualAssessmentDate.HasValue &&
                ActualAssessmentDate.Value.Date > DateTime.Today)
            {
                yield return new ValidationResult(
                    "Actual Assessment Date cannot be in the future.",
                    new[] { nameof(ActualAssessmentDate) });
            }
        }

        public class GovUploadHistoryItem
        {
            public int Id { get; set; }
            public string FileName { get; set; } = "";
            public DateTime UploadedOn { get; set; }
            public int TotalRows { get; set; }
            public int SuccessRows { get; set; }
            public int FailedRows { get; set; }
            public string Status { get; set; } = "";
        }

        public class GovUploadVM
        {
            [Required(ErrorMessage = "Please select the Government batch Excel file.")]
            public IFormFile? GovernmentFile { get; set; }
            public List<GovUploadHistoryItem> Recent { get; set; } = new();
        }

        public class GovResultVM
        {
            public int LogId { get; set; }
            public string FileName { get; set; } = "";
            public DateTime UploadedOn { get; set; }
            public string Status { get; set; } = "";
            public int TotalRows { get; set; }
            public int Imported { get; set; }
            public int NotImported { get; set; }
            public List<string> FileErrors { get; set; } = new();
            public List<GovRowIssue> Issues { get; set; } = new();
        }

        public class GovBatchListItemVM
        {
            public int Id { get; set; }
            public string BatchId { get; set; } = "";
            public string? SchemeType { get; set; }
            public string? SchemeProgramModel { get; set; }
            public string? SubScheme { get; set; }
            public string? JobRole { get; set; }
            public string? BatchType { get; set; }
            public int? BatchSize { get; set; }
            public int? EnrolledCandidates { get; set; }
            public DateTime StartDate { get; set; }
            public DateTime EndDate { get; set; }
            public string? TpName { get; set; }
            public string? TcName { get; set; }
            public string? State { get; set; }
            public string? AgencyName { get; set; }
            public int? AgencyRefId { get; set; }
            public decimal? Rate { get; set; }
            public decimal? Amount { get; set; }
            public string? Manager { get; set; }
            public string? CurrentStatus { get; set; }
            public bool? IsAssessmentCompleted { get; set; }
            public DateTime? ActualAssessmentDate { get; set; }
            public DateTime CreatedOn { get; set; }
            public bool Locked => AgencyRefId.HasValue || IsAssessmentCompleted == true || ActualAssessmentDate.HasValue;
        }

        public class GovBatchDetailsVM
        {
            public Batch Batch { get; set; } = new();
            public string? JobRoleDisplay { get; set; }
            public bool Locked { get; set; }
            public List<BatchAuditLog> Audit { get; set; } = new();
            public Dictionary<string, string> Users { get; set; } = new();
        }

        public class GovBatchEditVM : IValidatableObject
        {
            public int Id { get; set; }

            // shown, not editable (reloaded from the database on every request)
            public string BatchId { get; set; } = "";
            public static readonly string[] StatusOptions = { "Approved", "Pending", "Rejected", "Completed" };

            [Required(ErrorMessage = "Select a status.")]
            public string Status { get; set; } = "";

            [StringLength(1000)]
            public string? StatusRemarks { get; set; }
            public bool Locked { get; set; }
            public string? AgencyName { get; set; }
            public bool? IsAssessmentCompleted { get; set; }
            public DateTime? ActualAssessmentDate { get; set; }

            [StringLength(200)] public string? TrackerSource { get; set; }
            [StringLength(30)] public string? GovernmentSchemeType { get; set; }
            [StringLength(200)] public string? SchemeProgramModel { get; set; }
            [StringLength(200)] public string? SubScheme { get; set; }
            [Required(ErrorMessage = "Select a job role.")] public int? JobRoleId { get; set; }
            [StringLength(100)] public string? GovernmentBatchType { get; set; }
            [Range(0, int.MaxValue)] public int? BatchSize { get; set; }
            [Range(0, int.MaxValue)] public int? EnrolledCandidates { get; set; }
            [Required, DataType(DataType.Date)] public DateTime? StartDate { get; set; }
            [Required, DataType(DataType.Date)] public DateTime? EndDate { get; set; }
            [StringLength(200)] public string? ExternalTPName { get; set; }
            [StringLength(200)] public string? ExternalTCName { get; set; }
            [StringLength(100)] public string? State { get; set; }
            [StringLength(200)] public string? TPSpocName { get; set; }
            [EmailAddress, StringLength(200)] public string? TPSpocEmail { get; set; }
            [StringLength(20)] public string? TPSpocMobile { get; set; }
            public bool? IsAligned { get; set; }
            [DataType(DataType.Date)] public DateTime? BatchReceivedDate { get; set; }
            [DataType(DataType.Date)] public DateTime? AssignedDate { get; set; }
            [Range(typeof(decimal), "0", "999999999")] public decimal? Rate { get; set; }
            [Range(typeof(decimal), "0", "999999999")] public decimal? Amount { get; set; }
            [StringLength(200)] public string? Manager { get; set; }
            [StringLength(100)] public string? CurrentStatus { get; set; }

            public List<SelectListItem> JobRoles { get; set; } = new();

            public IEnumerable<ValidationResult> Validate(ValidationContext ctx)
            {
                if (StartDate.HasValue && EndDate.HasValue && EndDate.Value.Date < StartDate.Value.Date)
                    yield return new ValidationResult("End date cannot be earlier than the start date.", new[] { nameof(EndDate) });
            }
        }
    }
}