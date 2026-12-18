using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models
{
        public class TrainerRegistration
        {
            [Key]
            public int Id { get; set; }

            [MaxLength(50)]
            public string? RegistrationNo { get; set; }

            [MaxLength(20)]
            public string? RegistrationMode { get; set; }

            // Basic Details
            [Required]
            [MaxLength(200)]
            public string CandidateName { get; set; } = string.Empty;

            public DateTime? DateOfBirth { get; set; }

            [MaxLength(20)]
            public string? Gender { get; set; }

            public int? JobRoleId { get; set; }

            public int? TPId { get; set; }
        public string? TPType { get; set; }
        public string? OtherTPName { get; set; }

        [MaxLength(200)]
            public string? SPOCName { get; set; }

            [MaxLength(10)]
            public string? SIDHApplied { get; set; }

            [MaxLength(200)]
            public string? Scheme { get; set; }


            // Contact Details
            [MaxLength(1000)]
            public string? Address { get; set; }

            public int? StateId { get; set; }

            public int? DistrictId { get; set; }

            public string? City { get; set; }

            [MaxLength(10)]
            public string? Pincode { get; set; }

            [MaxLength(200)]
            public string Email { get; set; }
            public bool EmailVerified { get; set; }
            public bool IsActive { get; set; }

            [MaxLength(20)]
            public string? Mobile { get; set; }

            public bool MobileVerified { get; set; }


            // Reference Details
            [MaxLength(200)]
            public string? ReferenceName { get; set; }

            [MaxLength(200)]
            public string? ReferenceDesignation { get; set; }

            [MaxLength(300)]
            public string? ReferenceOrganization { get; set; }

            [MaxLength(200)]
            public string? ReferenceEmail { get; set; }

            [MaxLength(20)]
            public string? ReferenceMobile { get; set; }


            // Declaration
            public bool TermsAccepted { get; set; }

            public bool AuthenticityAccepted { get; set; }

            public DateTime? DeclarationDate { get; set; }


            // Workflow
            [MaxLength(50)]
            public string? Status { get; set; }

            [MaxLength(1000)]
            public string? RejectionReason { get; set; }

            [MaxLength(1000)]
            public string? Remarks { get; set; }


            // Audit
            public DateTime CreatedDate { get; set; }

            public DateTime? UpdatedDate { get; set; }

            public int? CreatedBy { get; set; }

            public int? UpdatedBy { get; set; }

            [StringLength(50)]
            public string? PaymentStatus { get; set; }

            public DateTime? PaymentDate { get; set; }

            public bool PaymentVerified { get; set; }
        public bool FinanceApproved { get; set; }
        public bool RaiseReq { get; set; } = false;
        public bool CertificateUploaded { get; set; } = false;

        public DateTime? CertificateUploadedDate { get; set; }

        [StringLength(255)]
        public string? CertificateFileName { get; set; }

        [StringLength(500)]
        public string? CertificateFilePath { get; set; }

        public DateTime? FinanceApprovedDate { get; set; }
        public string? FinanceReferenceNo { get; set; }

        //new recoed -- 01dec2026--
        // Registration Type Details

        [MaxLength(20)]
        public string? RegistrationType { get; set; }

        [MaxLength(30)]
        public string? RegistrantType { get; set; }

        [MaxLength(50)]
        public string? TRID { get; set; }

        [MaxLength(50)]
        public string? ARID { get; set; }

        [MaxLength(50)]
        public string? RegistrationPurpose { get; set; }
        [MaxLength(100)]
        public string? OldCertificateNo { get; set; }

        [MaxLength(500)]
        public string? OldCertificateFilePath { get; set; }
        public bool? SIDHPortalRegistered { get; set; }

        public string? PersonImage { get; set; }
        [Column(TypeName = "decimal(18,2)")]
        public decimal? RegistrationAmount { get; set; }
        public string? PayUTransactionId { get; set; }

        public string? PayUReferenceId { get; set; }
        public string EmployeeApprovalStatus { get; set; } = "Pending";

        public string? EmployeeRemarks { get; set; }

        public string? EmployeeReviewedBy { get; set; }

        public DateTime? EmployeeReviewedOn { get; set; }


        [StringLength(12, MinimumLength = 12,
    ErrorMessage = "Aadhaar number must be 12 digits.")]
        [RegularExpression(@"^[0-9]{12}$",
    ErrorMessage = "Please enter a valid 12-digit Aadhaar number.")]
        public string? AadhaarCardNo { get; set; }
        public bool EmailOtpVerify { get; set; } = false;
        [MaxLength(100)]
        public string? CertificateNo { get; set; }

        //---------------------------------------
        // Child Records
        public ICollection<TrainerRegistrationQualification>
                Qualifications
            { get; set; }
                = new List<TrainerRegistrationQualification>();

            public ICollection<TrainerRegistrationExperience>
                Experiences
            { get; set; }
                = new List<TrainerRegistrationExperience>();

            public ICollection<TrainerRegistrationDocument>
                Documents
            { get; set; }
                = new List<TrainerRegistrationDocument>();
        
    }
}
