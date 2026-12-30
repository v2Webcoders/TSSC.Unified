using System.ComponentModel.DataAnnotations;

namespace TSSC.Unified.ViewModel
{
    public class CsrProjectItemVM
    {
        public int ProjectId { get; set; }
        public string ProjectName { get; set; } = "";
        public int Target { get; set; }
        public int Batches { get; set; }
        public int Enrolled { get; set; }
        public int Certified { get; set; }
        public decimal Budget { get; set; }
        public decimal Utilised { get; set; }
        public string Stage { get; set; } = "Open";      // Open | Reconciled | Closed
        public DateTime? ClosedOn { get; set; }
    }

    public class CsrProjectQueueVM
    {
        public string Scope { get; set; } = "open";      // open | closed | all
        public List<CsrProjectItemVM> Items { get; set; } = new();
    }

    public class CsrBatchRowVM
    {
        public int BatchRecordId { get; set; }
        public string BatchCode { get; set; } = "";
        public string? TpName { get; set; }
        public string? JobRoleName { get; set; }
        public DateTime? TrainingCompletedOn { get; set; }
        public int Enrolled { get; set; }
        public int Assessed { get; set; }
        public int Passed { get; set; }
        public int Certified { get; set; }
        public string Warning => TrainingCompletedOn == null ? "Training not completed"
                               : Certified == 0 ? "No certificates issued" : "";
    }

    public class CsrProjectClosureVM
    {
        public int ProjectId { get; set; }
        public string ProjectName { get; set; } = "";
        public string Stage { get; set; } = "Open";      // Open | Reconciled | Closed

        // achievements (live while open, snapshot when closed)
        public int Target { get; set; }
        public int AllocatedTarget { get; set; }
        public int BatchCount { get; set; }
        public int Enrolled { get; set; }
        public int Assessed { get; set; }
        public int Passed { get; set; }
        public int Failed { get; set; }
        public int Absent { get; set; }
        public int Certified { get; set; }
        public List<CsrBatchRowVM> Batches { get; set; } = new();
        public decimal AchievedPercent => Target <= 0 ? 0 : Math.Round(Certified * 100m / Target, 1);
        public decimal EnrolledPercent => Target <= 0 ? 0 : Math.Round(Enrolled * 100m / Target, 1);
        public decimal PassRate => Assessed == 0 ? 0 : Math.Round(Passed * 100m / Assessed, 1);

        // finance
        public decimal Budget { get; set; }
        [Range(0, 999999999, ErrorMessage = "Enter an amount of 0 or more.")] public decimal UtilTraining { get; set; }
        [Range(0, 999999999, ErrorMessage = "Enter an amount of 0 or more.")] public decimal UtilAssessment { get; set; }
        [Range(0, 999999999, ErrorMessage = "Enter an amount of 0 or more.")] public decimal UtilCertification { get; set; }
        [Range(0, 999999999, ErrorMessage = "Enter an amount of 0 or more.")] public decimal UtilOther { get; set; }
        [StringLength(1000)] public string? FinanceRemarks { get; set; }
        public DateTime? ReconciledOn { get; set; }
        public decimal Utilised => UtilTraining + UtilAssessment + UtilCertification + UtilOther;
        public decimal Balance => Budget - Utilised;
        public decimal UtilisedPercent => Budget <= 0 ? 0 : Math.Round(Utilised * 100m / Budget, 1);

        // CSR head
        [Required(ErrorMessage = "Enter the impact assessment notes."), StringLength(2000)] public string? ImpactNotes { get; set; }
        [Required(ErrorMessage = "Enter the closing remarks."), StringLength(1000)] public string? ClosingRemarks { get; set; }
        [Range(typeof(bool), "true", "true", ErrorMessage = "Tick the box to confirm.")] public bool Confirm { get; set; }
        public DateTime? ClosedOn { get; set; }

        public bool IsOpen => Stage == "Open";
        public bool IsReconciled => Stage == "Reconciled";
        public bool IsClosed => Stage == "Closed";
    }
}
