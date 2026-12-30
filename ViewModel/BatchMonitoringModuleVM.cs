using System.ComponentModel.DataAnnotations;

namespace TSSC.Unified.ViewModel
{
    // ---------- monitoring list ----------
    public class MonitoringBatchRowVM
    {
        public int Id { get; set; }
        public string BatchId { get; set; } = "";
        public string? TemplateType { get; set; }
        public string? Status { get; set; }
        public DateTime CreatedOn { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public int CandidateCount { get; set; }
        public string? ProjectName { get; set; }
        public string? SchemeName { get; set; }
        public string? CenterName { get; set; }
        public string? JobRoleName { get; set; }
        public string? TrainerName { get; set; }

        // latest screening
        public int? MonitoringId { get; set; }
        public DateTime? MonitoringDateTime { get; set; }
        public string? MonitoringStatus { get; set; }     // Scheduled | Completed | Cancelled
        public int ScreeningCount { get; set; }
        public int CompletedCount { get; set; }
        public string? LatestOutcome { get; set; }        // Completed | Pending | RequiresFollowUp (latest inspection report)

        // active flag
        public int? FlagId { get; set; }
        public string? FlagReason { get; set; }
        public string? FlagStatus { get; set; }           // Open | Scheduled

        public bool IsScheduled => string.Equals(MonitoringStatus, "Scheduled", StringComparison.OrdinalIgnoreCase);
        public bool IsFlagged => FlagId.HasValue;
    }

    public class MonitoringListVM
    {
        public string Scope { get; set; } = "all";        // all | flagged | scheduled | none
        public List<MonitoringBatchRowVM> Rows { get; set; } = new();
        public int TotalBatches { get; set; }
        public int FlaggedCount { get; set; }
        public int ScheduledCount { get; set; }
        public int NotMonitoredCount { get; set; }
        public int ReportsCount { get; set; }
    }

    // ---------- schedule ----------
    public class MonitoringScheduleVM
    {
        public int BatchId { get; set; }
        public int? MonitoringId { get; set; }            // set when rescheduling
        public string BatchNumber { get; set; } = "";
        public string? FlagReason { get; set; }
        public bool IsEdit => MonitoringId.HasValue;

        [Required(ErrorMessage = "Select a monitoring date and time.")]
        [Display(Name = "Date & Time")]
        public DateTime? MonitoringDateTime { get; set; }
    }

    // ---------- inspection report (official checklist) ----------
    public class InspectionReportVM : IValidatableObject
    {
        public int BatchMonitoringId { get; set; }
        public int BatchId { get; set; }
        public string? BatchNumber { get; set; }
        public string? CentreName { get; set; }
        public DateTime? MonitoringDateTime { get; set; }

        // 1. centre details
        [Required(ErrorMessage = "Enter the centre ID."), StringLength(50)] public string? CentreId { get; set; }
        [Required(ErrorMessage = "Enter the state."), StringLength(100)] public string? State { get; set; }
        [Required(ErrorMessage = "Enter the SPOC name."), StringLength(150)] public string? SpocName { get; set; }
        [Required(ErrorMessage = "Enter the contact number."), StringLength(20)]
        [RegularExpression(@"^[0-9+\-\s]{8,20}$", ErrorMessage = "Enter a valid contact number.")] public string? ContactNumber { get; set; }

        // 2. batch details
        [Range(0, 100000, ErrorMessage = "Enter 0 or more.")] public int TotalTrainees { get; set; }
        [Range(0, 100000, ErrorMessage = "Enter 0 or more.")] public int PresentCount { get; set; }
        [Range(0, 100000, ErrorMessage = "Enter 0 or more.")] public int AbsentCount { get; set; }
        [Range(0, 100000, ErrorMessage = "Enter 0 or more.")] public int DropOutCount { get; set; }

        // 3. trainer details
        [Required(ErrorMessage = "Select Yes or No.")] public bool? TrainerNameVerified { get; set; }
        [StringLength(300)] public string? TrainerNameVerifiedRemarks { get; set; }
        [Required(ErrorMessage = "Select Yes or No.")] public bool? TrainerDetailsAvailable { get; set; }
        [StringLength(300)] public string? TrainerDetailsAvailableRemarks { get; set; }
        [Required(ErrorMessage = "Select Yes or No.")] public bool? TrainerAssignedToBatch { get; set; }
        [StringLength(300)] public string? TrainerAssignedToBatchRemarks { get; set; }

        // 4. document verification
        [Required(ErrorMessage = "Select Yes or No.")] public bool? QaTrainerDone { get; set; }
        [StringLength(300)] public string? QaTrainerDoneRemarks { get; set; }
        [Required(ErrorMessage = "Select Yes or No.")] public bool? QaTraineeDone { get; set; }
        [StringLength(300)] public string? QaTraineeDoneRemarks { get; set; }
        [Required(ErrorMessage = "Select Available or Pending.")] public string? SupportingDocsStatus { get; set; }
        [StringLength(300)] public string? SupportingDocsStatusRemarks { get; set; }
        [Required(ErrorMessage = "Select Available or Pending.")] public string? VideoRecordsStatus { get; set; }
        [StringLength(300)] public string? VideoRecordsStatusRemarks { get; set; }

        // 5. final status
        [Required(ErrorMessage = "Select the final inspection status.")] public string? FinalStatus { get; set; }
        [Required(ErrorMessage = "Enter the observations / remarks."), StringLength(2000)] public string? Observations { get; set; }

        // 6. sign-off
        [Required(ErrorMessage = "Enter the inspector's name."), StringLength(150)] public string? InspectedBy { get; set; }
        [Required(ErrorMessage = "Select the inspection date.")] public DateTime? InspectionDate { get; set; }

        // optional evidence
        public IFormFile? MonitoringPhotos { get; set; }
        public IFormFile? SupportingDocument { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext ctx)
        {
            if (PresentCount + AbsentCount + DropOutCount > TotalTrainees)
                yield return new ValidationResult("Present + absent + drop out cannot be more than the total trainees.", new[] { nameof(PresentCount) });
            if (FinalStatus is not null and not ("Completed" or "Pending" or "RequiresFollowUp"))
                yield return new ValidationResult("Invalid status.", new[] { nameof(FinalStatus) });
            if (SupportingDocsStatus is not null and not ("Available" or "Pending"))
                yield return new ValidationResult("Invalid status.", new[] { nameof(SupportingDocsStatus) });
            if (VideoRecordsStatus is not null and not ("Available" or "Pending"))
                yield return new ValidationResult("Invalid status.", new[] { nameof(VideoRecordsStatus) });
            if (InspectionDate.HasValue && InspectionDate.Value.Date > DateTime.Today)
                yield return new ValidationResult("The inspection date cannot be in the future.", new[] { nameof(InspectionDate) });
        }
    }

    // ---------- history ----------
    public class ScreeningHistoryRowVM
    {
        public int MonitoringId { get; set; }
        public DateTime MonitoringDateTime { get; set; }
        public string Status { get; set; } = "";
        public string? FinalStatus { get; set; }          // from the inspection report, if any
        public bool HasReport { get; set; }
        public DateTime CreatedOn { get; set; }
    }

    public class FlagHistoryRowVM
    {
        public int Id { get; set; }
        public string Reason { get; set; } = "";
        public string Status { get; set; } = "";
        public DateTime FlaggedOn { get; set; }
        public DateTime? ClosedOn { get; set; }
        public string? ClosingNote { get; set; }
    }

    public class BatchMonitoringHistoryVM
    {
        public int BatchId { get; set; }
        public string BatchNumber { get; set; } = "";
        public string? TemplateType { get; set; }
        public List<ScreeningHistoryRowVM> Screenings { get; set; } = new();
        public List<FlagHistoryRowVM> Flags { get; set; } = new();
    }
}
