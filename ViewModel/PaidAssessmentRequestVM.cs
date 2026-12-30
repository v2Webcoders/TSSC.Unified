using System.ComponentModel.DataAnnotations;

namespace TSSC.Unified.ViewModel
{
    public class PaidAssessmentItemVM
    {
        public int BatchRecordId { get; set; }
        public string BatchCode { get; set; } = "";
        public string? ProjectName { get; set; }
        public string? TpName { get; set; }
        public string? JobRoleName { get; set; }
        public int Candidates { get; set; }
        public DateTime? TrainingCompletedOn { get; set; }
        public DateTime? PaymentVerifiedOn { get; set; }
        public string? Route { get; set; }
        public DateTime? RequestedOn { get; set; }
        public DateTime? ScheduledDate { get; set; }
        public int LatestAttempt { get; set; }
        public int Passed { get; set; }
        public int Failed { get; set; }
        public bool SidhConfirmed { get; set; }
        public bool IsRequested => RequestedOn.HasValue;
        public bool IsScheduled => ScheduledDate.HasValue;
        public string Stage => LatestAttempt > 0 ? "Results uploaded" : IsScheduled ? "Scheduled" : IsRequested ? "Requested" : "Ready to request";
    }

    public class PaidAssessmentQueueVM
    {
        public string Scope { get; set; } = "ready";     // ready | requested | all
        public List<PaidAssessmentItemVM> Items { get; set; } = new();
    }

    public class PaidAssessmentRequestVM
    {
        public int BatchRecordId { get; set; }
        public string BatchCode { get; set; } = "";
        public string? ProjectName { get; set; }
        public string? TpName { get; set; }
        public string? JobRoleName { get; set; }
        public int Candidates { get; set; }
        public DateTime? TrainingCompletedOn { get; set; }
        public DateTime? PaymentVerifiedOn { get; set; }
        public bool IsUpdate { get; set; }               // already requested, not yet scheduled
        public bool Locked { get; set; }                 // scheduled: route can no longer change

        [Required(ErrorMessage = "Choose how the results are issued.")]
        public string? Route { get; set; }               // SIDH | Portal
        [StringLength(500)] public string? Remarks { get; set; }
    }
}
