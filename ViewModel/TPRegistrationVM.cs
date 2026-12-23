using System.ComponentModel.DataAnnotations;

namespace TSSC.Unified.ViewModel
{
    public class TPRegistrationVM
    {
        // Basic Details
        [Required, StringLength(200)]
        [Display(Name = "Organization Name")]
        public string OrganizationName { get; set; } = string.Empty;

        [Required]
        [Display(Name = "Type of Organization")]
        public string OrganizationType { get; set; } = string.Empty;

        [Required(ErrorMessage = "Select a membership plan.")]
        [Display(Name = "Membership Plan")]
        public int? MembershipFeePlanId { get; set; }

        [Required, StringLength(100)]
        [Display(Name = "Registration Number")]
        public string RegistrationNumber { get; set; } = string.Empty;

        [Required]
        [DataType(DataType.Date)]
        [Display(Name = "Date of Incorporation")]
        public DateTime? DateOfIncorporation { get; set; }

        [Required]
        [RegularExpression(@"^[A-Z]{5}[0-9]{4}[A-Z]{1}$",
            ErrorMessage = "Enter a valid PAN number.")]
        public string PANNumber { get; set; } = string.Empty;

        public bool IsGSTAvailable { get; set; }


        [RegularExpression(@"^$|^[0-9A-Z]{15}$",
            ErrorMessage = "GST Number must be 15 characters.")]
        public string? GSTNumber { get; set; }

        // Organization Profile
        [Required]
        public string SectorExperience { get; set; } = string.Empty;

        [Required, Range(0, 100)]
        public int? YearsOfExperience { get; set; }

        [Required(ErrorMessage = "Please enter previous projects.")]
        public string? PreviousProjects { get; set; }

        [Required(ErrorMessage = "Please enter the number of training centers.")]
        [Range(0, int.MaxValue, ErrorMessage = "Training centers count cannot be negative.")]
        public int? TrainingCentersCount { get; set; }

        [Required, Range(0, int.MaxValue)]
        public int? TrainersAvailableCount { get; set; }

        // Contact Details
        [Required]
        public string RegisteredOfficeAddress { get; set; } = string.Empty;

        [Required]
        public string State { get; set; } = string.Empty;

        [Required]
        public string District { get; set; } = string.Empty;

        [Required]
        public string City { get; set; } = string.Empty;

        [Required]
        [RegularExpression(@"^[0-9]{6}$", ErrorMessage = "Pin Code must be 6 digits.")]
        public string PinCode { get; set; } = string.Empty;

        [Required, EmailAddress]
        [Display(Name = "Official Email ID")]
        public string Email { get; set; } = string.Empty;

        [Required]
        [RegularExpression(@"^[0-9]{10}$", ErrorMessage = "Mobile Number must be exactly 10 digits.")]
        public string MobileNumber { get; set; } = string.Empty;

        public string? AlternateContactPerson { get; set; }

        // Financial Details
        //[Required]
        //public string AnnualTurnoverLast3Years { get; set; } = string.Empty;
        [Required]
        [Display(Name = "Financial Year 1")]
        public string AnnualTurnoverFY1 { get; set; } = string.Empty;

        [Required]
        [Range(0, double.MaxValue)]
        public decimal AnnualTurnoverYear1 { get; set; }

        [Required]
        [Display(Name = "Financial Year 2")]
        public string AnnualTurnoverFY2 { get; set; } = string.Empty;

        [Required]
        [Range(0, double.MaxValue)]
        public decimal AnnualTurnoverYear2 { get; set; }

        [Required]
        [Display(Name = "Financial Year 3")]
        public string AnnualTurnoverFY3 { get; set; } = string.Empty;

        [Required]
        [Range(0, double.MaxValue)]
        public decimal AnnualTurnoverYear3 { get; set; }

        [Required]
        public string BankAccountNumber { get; set; } = string.Empty;

        [Required]
        public string IFSCCode { get; set; } = string.Empty;

        [Required]
        public string BankName { get; set; } = string.Empty;

        [Required]
        public IFormFile? FinancialDocuments { get; set; }

        // Documents
        [Required]
        public IFormFile? RegistrationCertificate { get; set; }

        [Required]
        public IFormFile? PANCardCopy { get; set; }

        public IFormFile? GSTCertificate { get; set; }

        [Required]
        public IFormFile? AddressProof { get; set; }

        [Required]
        public IFormFile? CancelledCheque { get; set; }

        [Required]
        public IFormFile? UndertakingDocument { get; set; }

        // Authorized Person
        [Required]
        public string AuthorizedSignatoryName { get; set; } = string.Empty;

        [Required]
        public string Designation { get; set; } = string.Empty;

        [Required, EmailAddress]
        public string AuthorizedPersonEmail { get; set; } = string.Empty;

        [Required]
        [RegularExpression(@"^[0-9]{10}$")]
        public string AuthorizedPersonMobile { get; set; } = string.Empty;
        public string? MembershipType { get; set; }
        [Required]
        public IFormFile? AuthorizedPersonIdProof { get; set; }

        // Declaration
        [Range(typeof(bool), "true", "true",
            ErrorMessage = "You must accept the declaration before submitting.")]
        public bool DeclarationAccepted { get; set; }

        [Required(ErrorMessage = "Financial document for Financial Year 1 is required.")]
        public IFormFile? FinancialDocumentFY1 { get; set; }

        [Required(ErrorMessage = "Financial document for Financial Year 2 is required.")]
        public IFormFile? FinancialDocumentFY2 { get; set; }

        [Required(ErrorMessage = "Financial document for Financial Year 3 is required.")]
        public IFormFile? FinancialDocumentFY3 { get; set; }

        [EmailAddress(ErrorMessage = "Enter a valid email address.")]
        [StringLength(150)]
        [Display(Name = "Owner Email ID")]
        public string? OwnerEmail { get; set; }

        [RegularExpression(@"^[6-9]\d{9}$", ErrorMessage = "Enter a valid 10-digit mobile number.")]
        [Display(Name = "Owner Contact Number")]
        public string? OwnerContactNumber { get; set; }

        [Required(ErrorMessage = "Please select a registration type.")]
        public string? RegistrationRoute { get; set; }      // "Referral" or "Independent"
        public string? ReferredRegionalUserId { get; set; } // required only for Referral (checked in the controller)

    }

    public class TPRegistrationEditVM
    {
        public int Id { get; set; }

        // =====================================================
        // BASIC DETAILS
        // =====================================================

        [Required, StringLength(200)]
        [Display(Name = "Organization Name")]
        public string OrganizationName { get; set; } = string.Empty;

        public string? MembershipType { get; set; }

        [Required(ErrorMessage = "Please select a registration type.")]
        public string? RegistrationRoute { get; set; }      // "Referral" or "Independent"

        public string? ReferredRegionalUserId { get; set; } // required only for Referral (checked in the controller)

        [Required]
        [Display(Name = "Type of Organization")]
        public string OrganizationType { get; set; } = string.Empty;

        [Required, StringLength(100)]
        [Display(Name = "Registration Number")]
        public string RegistrationNumber { get; set; } = string.Empty;

        [Required]
        [DataType(DataType.Date)]
        [Display(Name = "Date of Incorporation")]
        public DateTime? DateOfIncorporation { get; set; }

        // Display only. Never copied back to the entity in the POST.
        public string? MembershipPlanName { get; set; }
        public decimal? MembershipFee { get; set; }

        [Required]
        [RegularExpression(
            @"^[A-Z]{5}[0-9]{4}[A-Z]{1}$",
            ErrorMessage = "Enter a valid PAN number.")]
        public string PANNumber { get; set; } = string.Empty;


        [Display(Name = "GST Available")]
        public bool IsGSTAvailable { get; set; }

        [RegularExpression(
            @"^$|^[0-9A-Z]{15}$",
            ErrorMessage = "GST Number must be 15 characters.")]
        public string? GSTNumber { get; set; }



        // =====================================================
        // ORGANIZATION PROFILE
        // =====================================================

        [Required]
        public string SectorExperience { get; set; } = string.Empty;

        [Required, Range(0, 100)]
        public int? YearsOfExperience { get; set; }

        [Required(ErrorMessage = "Please enter previous projects.")]
        public string? PreviousProjects { get; set; }

        [Required(ErrorMessage = "Please enter the number of training centers.")]
        [Range(0, int.MaxValue,
        ErrorMessage = "Training centers count cannot be negative.")]
        public int? TrainingCentersCount { get; set; }

        [Required, Range(0, int.MaxValue)]
        public int? TrainersAvailableCount { get; set; }


        // =====================================================
        // CONTACT DETAILS
        // =====================================================

        [Required]
        public string RegisteredOfficeAddress { get; set; } = string.Empty;

        [Required]
        public string State { get; set; } = string.Empty;

        [Required]
        public string District { get; set; } = string.Empty;

        [Required]
        public string City { get; set; } = string.Empty;

        [Required]
        [RegularExpression(
            @"^[0-9]{6}$",
            ErrorMessage = "Pin Code must be 6 digits.")]
        public string PinCode { get; set; } = string.Empty;

        [Required, EmailAddress]
        [Display(Name = "Official Email ID")]
        public string Email { get; set; } = string.Empty;

        [Required]
        [RegularExpression(
            @"^[0-9]{10}$",
            ErrorMessage = "Mobile Number must be exactly 10 digits.")]
        public string MobileNumber { get; set; } = string.Empty;

        public string? AlternateContactPerson { get; set; }

        [EmailAddress(ErrorMessage = "Enter a valid email address.")]
        [StringLength(150)]
        [Display(Name = "Owner Email ID")]
        public string? OwnerEmail { get; set; }

        [RegularExpression(@"^[6-9]\d{9}$", ErrorMessage = "Enter a valid 10-digit mobile number.")]
        [Display(Name = "Owner Contact Number")]
        public string? OwnerContactNumber { get; set; }
        // =====================================================
        // FINANCIAL DETAILS
        // =====================================================

        //[Required]
        //public string AnnualTurnoverLast3Years { get; set; } = string.Empty;
        [Required]
        [Display(Name = "Financial Year 1")]
        public string? AnnualTurnoverFY1 { get; set; } = string.Empty;

        [Required]
        [Range(0, double.MaxValue)]
        public decimal? AnnualTurnoverYear1 { get; set; }

        [Required]
        [Display(Name = "Financial Year 2")]
        public string? AnnualTurnoverFY2 { get; set; } = string.Empty;

        [Required]
        [Range(0, double.MaxValue)]
        public decimal? AnnualTurnoverYear2 { get; set; }

        [Required]
        [Display(Name = "Financial Year 3")]
        public string? AnnualTurnoverFY3 { get; set; } = string.Empty;

        [Required]
        [Range(0, double.MaxValue)]
        public decimal? AnnualTurnoverYear3 { get; set; }

        [Required]
        public string BankAccountNumber { get; set; } = string.Empty;

        [Required]
        public string IFSCCode { get; set; } = string.Empty;

        [Required]
        public string BankName { get; set; } = string.Empty;


        // =====================================================
        // DOCUMENTS
        // IMPORTANT: NO [Required] HERE
        // Existing documents can be retained.
        // =====================================================

        public IFormFile? FinancialDocumentFY1 { get; set; }
        public IFormFile? FinancialDocumentFY2 { get; set; }
        public IFormFile? FinancialDocumentFY3 { get; set; }

        public IFormFile? RegistrationCertificate { get; set; }

        public IFormFile? PANCardCopy { get; set; }

        public IFormFile? GSTCertificate { get; set; }

        public IFormFile? AddressProof { get; set; }

        public IFormFile? CancelledCheque { get; set; }

        public IFormFile? UndertakingDocument { get; set; }


        // =====================================================
        // AUTHORIZED PERSON
        // =====================================================

        [Required]
        public string AuthorizedSignatoryName { get; set; } = string.Empty;

        [Required]
        public string Designation { get; set; } = string.Empty;

        [Required, EmailAddress]
        public string AuthorizedPersonEmail { get; set; } = string.Empty;

        [Required]
        [RegularExpression(
            @"^[0-9]{10}$",
            ErrorMessage = "Mobile Number must be exactly 10 digits.")]
        public string AuthorizedPersonMobile { get; set; } = string.Empty;

        // Existing ID proof can be retained
        public IFormFile? AuthorizedPersonIdProof { get; set; }


        // =====================================================
        // DECLARATION
        // =====================================================

        [Range(
            typeof(bool),
            "true",
            "true",
            ErrorMessage = "You must accept the declaration before submitting.")]
        public bool DeclarationAccepted { get; set; }
    }

    public class TPRegistrationListVM
    {
        public int Id { get; set; }

        // Organization
        public string? OrganizationName { get; set; }
        public string? OrganizationType { get; set; }
        public string? RegistrationNumber { get; set; }

        public string? RegistrationRoute { get; set; }      
        public string? ReferredRegionalUserId { get; set; }

        // Applicant / Signatory
        public string? AuthorizedSignatoryName { get; set; }
        public string? Designation { get; set; }

        // Contact
        public string? Email { get; set; }
        public string? MobileNumber { get; set; }

        public string? Status { get; set; }

        // Submission
        public DateTime CreatedOn { get; set; }

        // Regional Approval
        public string? Regional_Head_Status { get; set; }
        public DateTime? Regional_Head_Date { get; set; }

        // Affiliations
        public string? Affiliations_Status { get; set; }
        public DateTime? Affiliations_Date { get; set; }

        // Finance
        public string? Finance_Status { get; set; }
        public DateTime? Finance_Date { get; set; }

        // Vertical Head
        public string? Vertical_Head_Status { get; set; }
        public DateTime? Vertical_Head_Date { get; set; }

        // Senior Reviewer 1
        public string? SeniorReviewer1_Status { get; set; }
        public DateTime? SeniorReviewer1_Date { get; set; }

        // Senior Reviewer 2
        public string? SeniorReviewer2_Status { get; set; }
        public DateTime? SeniorReviewer2_Date { get; set; }

        // CEO
        public string? CEO_Status { get; set; }
        public DateTime? CEO_Date { get; set; }

        // Payment Process
        public string? PaymentProcess_Status { get; set; }
        public DateTime? PaymentProcess_Date { get; set; }

        // Finance Certificate
        public string? FinanceCertificate_Status { get; set; }
        public DateTime? FinanceCertificate_Date { get; set; }

        // Certificate Issuance
        public string? CertificateIssuance_Status { get; set; }
        public DateTime? CertificateIssuance_Date { get; set; }

        // Workflow
        public string? CurrentStage { get; set; }

        public string? AffiliationsVerify_Status { get; set; }
        public DateTime? AffiliationsVerify_Date { get; set; }
        public string? AssignedRegionalUserId { get; set; }
        public string? AssignedRegionalName { get; set; }
    }
}
