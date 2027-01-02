using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models
{
    [Table("Batches", Schema = "dbo")]
    public class Batch
    {
        public int Id { get; set; }

        [Required, StringLength(50)]
        public string BatchId { get; set; } = string.Empty;

        // Paid, CSR, Government
        [Required, StringLength(20)]
        public string TemplateType { get; set; } = "Paid";

        // Registered database relationships.
        // Nullable to support Government tracker-only batches.

        public int? SchemeId { get; set; }

        public int? ProjectId { get; set; }

        public int? TrainingCenterId { get; set; }

        public int? JobRoleId { get; set; }

        public int? TrainerRegistrationId { get; set; }

        public int? TPId { get; set; }

        // Guest values used by Government batches.

        [StringLength(200)]
        public string? ExternalSchemeName { get; set; }

        [StringLength(200)]
        public string? ExternalJobRoleName { get; set; }

        [StringLength(200)]
        public string? ExternalTPName { get; set; }

        [StringLength(200)]
        public string? ExternalTCName { get; set; }

        // Common batch dates.

        [Required, DataType(DataType.Date)]
        public DateTime StartDate { get; set; }

        [Required, DataType(DataType.Date)]
        public DateTime EndDate { get; set; }

        // Workflow and approval.

        [Required, StringLength(30)]
        public string Status { get; set; } = "Draft";

        public string? ApprovedByUserId { get; set; }

        public DateTime? ApprovedOn { get; set; }

        [StringLength(1000)]
        public string? ApprovalRemarks { get; set; }

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;

        public DateTime? UpdatedOn { get; set; }

        // Government tracker fields.

        [StringLength(100)]
        public string? TrackerSource { get; set; }

        // PMKVY / NON-PMKVY
        [StringLength(100)]
        public string? GovernmentSchemeType { get; set; }

        [StringLength(200)]
        public string? SchemeProgramModel { get; set; }

        [StringLength(200)]
        public string? SubScheme { get; set; }

        [StringLength(100)]
        public string? GovernmentBatchType { get; set; }

        public int? BatchSize { get; set; }

        [StringLength(200)]
        public string? State { get; set; }

        public int? EnrolledCandidates { get; set; }

        [StringLength(200)]
        public string? AssessmentAgencyName { get; set; }

        [StringLength(100)]
        public string? AssessmentAgencyId { get; set; }

        [StringLength(200)]
        public string? TPSpocName { get; set; }

        [EmailAddress, StringLength(200)]
        public string? TPSpocEmail { get; set; }

        [StringLength(20)]
        public string? TPSpocMobile { get; set; }

        public bool? IsAligned { get; set; }

        [DataType(DataType.Date)]
        public DateTime? BatchReceivedDate { get; set; }

        [DataType(DataType.Date)]
        public DateTime? AssignedDate { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? Rate { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? Amount { get; set; }

        [StringLength(200)]
        public string? Manager { get; set; }

        [StringLength(200)]
        public string? CurrentStatus { get; set; }

        public bool? IsAssessmentCompleted { get; set; }

        [DataType(DataType.Date)]
        public DateTime? ActualAssessmentDate { get; set; }

        [StringLength(450)]
        public string? CreatedByUserId { get; set; }

        public int? AssessmentAgencyRefId { get; set; }

        [ForeignKey(nameof(AssessmentAgencyRefId))]
        public AssessmentAgency? AssessmentAgencyRef { get; set; }

        [StringLength(450)]
        public string? UpdatedByUserId { get; set; }

        public virtual ICollection<BatchAttendanceUpload> AttendanceUploads
        { get; set; } = new List<BatchAttendanceUpload>();

        // Candidate enrollments: used for Paid/CSR.
        // Government tracker imports should not create these records.


        [StringLength(30)] public string? AssessmentStatus { get; set; }
        public DateTime? ReadyForAssessmentOn { get; set; }
        [StringLength(450)] public string? ReadyForAssessmentByUserId { get; set; }

        public ICollection<BatchCandidate> Candidates { get; set; }
            = new List<BatchCandidate>();

        public DateTime? TrainingCompletedOn { get; set; }
        [StringLength(450)] public string? TrainingCompletedByUserId { get; set; }
        [StringLength(500)] public string? TrainingCompletionRemarks { get; set; }

        [Column(TypeName = "date")] public DateTime? AssessmentScheduledDate { get; set; }
        public TimeSpan? AssessmentStartTime { get; set; }
        [StringLength(20)] public string? AssessmentMode { get; set; }
        [StringLength(500)] public string? AssessmentScheduleRemarks { get; set; }
        [StringLength(450)] public string? AssessmentScheduledByUserId { get; set; }
        public DateTime? AssessmentScheduledOn { get; set; }

        [StringLength(10)] public string? AssessmentRoute { get; set; }              // SIDH | Portal
        public DateTime? AssessmentRequestedOn { get; set; }
        [StringLength(450)] public string? AssessmentRequestedByUserId { get; set; }
        [StringLength(500)] public string? AssessmentRequestRemarks { get; set; }
        public DateTime? SidhConfirmedOn { get; set; }
        [StringLength(450)] public string? SidhConfirmedByUserId { get; set; }
        [StringLength(100)] public string? SidhReference { get; set; }

        public DateTime? GovAssessmentApprovedOn { get; set; }

    }

    [Table("Candidates")]
    public class Candidate
    {
        public int Id { get; set; }

        public string? ApplicationUserId { get; set; }

        [Required, StringLength(200)]
        public string CandidateName { get; set; } = string.Empty;
        public DateTime? DOB { get; set; }

        [Required, StringLength(20)]
        public string MobileNumber { get; set; } = string.Empty;

        [EmailAddress, StringLength(200)]
        public string? Email { get; set; }

        [StringLength(20)]
        public string? Gender { get; set; }

        [StringLength(200)]
        public string? Qualification { get; set; }

        [StringLength(100)]
        public string? State { get; set; }

        [StringLength(100)]
        public string? District { get; set; }

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;

        [StringLength(50)]
        public string? SourceCandidateId { get; set; }

        


        public ICollection<BatchCandidate> Enrollments { get; set; }
            = new List<BatchCandidate>();
    }

    [Table("BatchCandidates")]
    public class BatchCandidate
    {
        public int Id { get; set; }

        // Batch relationship
        [Required]
        public int BatchRecordId { get; set; }

        [ForeignKey(nameof(BatchRecordId))]
        public Batch? Batch { get; set; }

        // Candidate relationship
        [Required]
        public int CandidateId { get; set; }

        [ForeignKey(nameof(CandidateId))]
        public Candidate? Candidate { get; set; }

        // Source-system identifiers
        [StringLength(50)]
        public string? SourceCandidateId { get; set; }

        [StringLength(50)]
        public string? ProgramId { get; set; }

        // Enrollment
        public DateTime EnrollmentDate { get; set; } = DateTime.UtcNow;

        [StringLength(30)]
        public string Status { get; set; } = "Enrolled";

        // Training
        [StringLength(200)]
        public string? CourseOrJobRole { get; set; }

        [DataType(DataType.Date)]
        public DateTime? TrainingStartDate { get; set; }

        [DataType(DataType.Date)]
        public DateTime? TrainingEndDate { get; set; }

        // Assessment
        [StringLength(50)]
        public string? AssessmentStatus { get; set; }

        [Column(TypeName = "decimal(8,2)")]
        public decimal? AssessmentScore { get; set; }

        // Certification
        [StringLength(50)]
        public string? CertificationStatus { get; set; }

        [StringLength(100)]
        public string? CertificateNumber { get; set; }

        // Placement
        [StringLength(50)]
        public string? PlacementStatus { get; set; }

        [StringLength(200)]
        public string? EmployerName { get; set; }

        [DataType(DataType.Date)]
        public DateTime? PlacementDate { get; set; }

        // CSR-specific
        [StringLength(500)]
        public string? ConsentOrRecordReference { get; set; }

        // Common
        [StringLength(1000)]
        public string? Remarks { get; set; }

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
    }
    public class CandidateExcelRow
    {
        // Candidate identification
        public string? CandidateId { get; set; }
        public string? ProgramId { get; set; }
        public string? BatchId { get; set; }

        // Personal details
        public string CandidateName { get; set; } = string.Empty;
        public string? MobileNumber { get; set; }

        [EmailAddress]
        public string? Email { get; set; }

        public string? Gender { get; set; }

        public DateTime? DOB { get; set; }

        public string? Qualification { get; set; }
        public string? State { get; set; }
        public string? District { get; set; }

        // Course / Job Role
        public string? CourseOrJobRole { get; set; }

        // Enrollment and training
        public DateTime? EnrollmentDate { get; set; }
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

        // CSR-specific
        public string? ConsentOrRecordReference { get; set; }

        // Common
        public string? Remarks { get; set; }
    }
}






