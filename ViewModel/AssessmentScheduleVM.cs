using System.ComponentModel.DataAnnotations;

namespace TSSC.Unified.ViewModel
{
    public class AgencyOptionVM
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string? Email { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class AssessmentQueueItemVM
    {
        public int BatchRecordId { get; set; }
        public string BatchCode { get; set; } = "";
        public string? ProjectName { get; set; }
        public string? TpName { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public DateTime? TrainingCompletedOn { get; set; }
        public int EligibleCandidates { get; set; }
        public string? AgencyName { get; set; }
        public DateTime? ScheduledDate { get; set; }
        public string? TemplateType { get; set; }     // CSR | Paid
        public string? Route { get; set; }            // Paid only: SIDH | Portal
        public bool IsScheduled => ScheduledDate.HasValue;
    }

    public class AssessmentQueueVM
    {
        public string Scope { get; set; } = "ready";   // ready | scheduled | all
        public List<AssessmentQueueItemVM> Items { get; set; } = new();
    }

    public class AssessmentCandidateRowVM
    {
        public string SourceCandidateId { get; set; } = "";
        public string CandidateName { get; set; } = "";
        public string Mobile { get; set; } = "";
        public string Status { get; set; } = "";
        public bool Eligible => string.Equals(Status, "Enrolled", StringComparison.OrdinalIgnoreCase);
    }

    public class AssessmentHistoryRowVM
    {
        public string? AgencyName { get; set; }
        public DateTime AssessmentDate { get; set; }
        public TimeSpan? StartTime { get; set; }
        public string Mode { get; set; } = "";
        public string? Remarks { get; set; }
        public DateTime ScheduledOn { get; set; }
    }

    public class AssessmentScheduleVM
    {
        public int BatchRecordId { get; set; }

        // read-only info
        public string BatchCode { get; set; } = "";
        public string? ProjectName { get; set; }
        public string? TpName { get; set; }
        public string? CenterName { get; set; }
        public string? JobRoleName { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public DateTime? TrainingCompletedOn { get; set; }
        public bool IsRescheduling { get; set; }
        public List<AssessmentCandidateRowVM> Candidates { get; set; } = new();
        public List<AgencyOptionVM> Agencies { get; set; } = new();
        public List<AssessmentHistoryRowVM> History { get; set; } = new();

        // form
        [Required(ErrorMessage = "Select an assessment agency.")]
        public int? AgencyId { get; set; }

        [Required(ErrorMessage = "Select the assessment date.")]
        [DataType(DataType.Date)]
        public DateTime? AssessmentDate { get; set; }

        public string? StartTime { get; set; }   // HH:mm (optional)

        [Required(ErrorMessage = "Select the mode.")]
        public string? Mode { get; set; } = "Offline";

        [StringLength(500)]
        public string? Remarks { get; set; }
    }
}
