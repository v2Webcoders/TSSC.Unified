using System.ComponentModel.DataAnnotations;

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
        public string GuestSchemeName { get; set; } = string.Empty;

        [Required]
        [StringLength(200)]
        [Display(Name = "Job Role (QP Code)")]
        public string GuestJobRoleName { get; set; } = string.Empty;

        [Required]
        [StringLength(200)]
        [Display(Name = "TP Name")]
        public string GuestTPName { get; set; } = string.Empty;

        [Required]
        [StringLength(200)]
        [Display(Name = "TC Name")]
        public string GuestTCName { get; set; } = string.Empty;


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
    }
}