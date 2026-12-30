using System.ComponentModel.DataAnnotations;

namespace TSSC.Unified.ViewModel
{
    public class ClosureItemVM
    {
        public int BatchRecordId { get; set; }
        public string BatchCode { get; set; } = "";
        public string? ProjectName { get; set; }
        public string? TpName { get; set; }
        public string? JobRoleName { get; set; }
        public string? Route { get; set; }
        public int Enrolled { get; set; }
        public int Passed { get; set; }
        public int? AllocationTarget { get; set; }
        public decimal Collections { get; set; }
        public decimal NetRevenue { get; set; }
        public DateTime? ClosedOn { get; set; }
        public bool IsClosed => ClosedOn.HasValue;
    }

    public class ClosureQueueVM
    {
        public string Scope { get; set; } = "ready";   // ready | closed | all
        public List<ClosureItemVM> Items { get; set; } = new();
        // totals of closed batches in the list
        public decimal TotalCollections { get; set; }
        public decimal TotalNetRevenue { get; set; }
    }

    // Achievements + money for one batch; used by the Close page and the Report page
    public class ClosureVM
    {
        public int BatchRecordId { get; set; }
        public string BatchCode { get; set; } = "";
        public string? ProjectName { get; set; }
        public string? TpName { get; set; }
        public string? JobRoleName { get; set; }
        public string? Route { get; set; }
        public DateTime? TrainingCompletedOn { get; set; }
        public DateTime? PaymentVerifiedOn { get; set; }
        public int? AllocProjectId { get; set; }
        public int? AllocTpId { get; set; }
        public string? SidhReference { get; set; }
        public DateTime? SidhConfirmedOn { get; set; }

        // achievements
        public int Enrolled { get; set; }
        public int Assessed { get; set; }      // latest result Pass or Fail
        public int Passed { get; set; }
        public int Failed { get; set; }
        public int Absent { get; set; }
        public int NotAssessed { get; set; }   // enrolled with no result at all
        public int Certified { get; set; }
        // target vs achievement for the project allocation (this project + this Training Partner)
        public int? AllocationTarget { get; set; }
        public int AllocationEnrolled { get; set; }
        public int AllocationPassed { get; set; }
        public int AllocationBatches { get; set; }
        public decimal? AllocationEnrolledPercent => AllocationTarget is > 0 ? Math.Round(AllocationEnrolled * 100m / AllocationTarget.Value, 1) : null;
        public decimal? AllocationPassedPercent => AllocationTarget is > 0 ? Math.Round(AllocationPassed * 100m / AllocationTarget.Value, 1) : null;
        public decimal PassPercent => Assessed == 0 ? 0 : Math.Round(Passed * 100m / Assessed, 1);

        // money
        public decimal AssessmentFeeCollected { get; set; }

        [Range(0, 99999999, ErrorMessage = "Enter an amount of 0 or more.")]
        public decimal OtherCollections { get; set; }
        [Range(0, 99999999, ErrorMessage = "Enter an amount of 0 or more.")]
        public decimal AssessmentAgencyCost { get; set; }
        [Range(0, 99999999, ErrorMessage = "Enter an amount of 0 or more.")]
        public decimal OtherCosts { get; set; }
        [Range(0, 99999999, ErrorMessage = "Enter an amount of 0 or more.")]
        public decimal RefundAmount { get; set; }
        [StringLength(500)] public string? RefundReason { get; set; }

        [Required(ErrorMessage = "Enter the closing remarks."), StringLength(1000)]
        public string? Remarks { get; set; }

        [Range(typeof(bool), "true", "true", ErrorMessage = "Tick the box to confirm the figures are reconciled.")]
        public bool Confirm { get; set; }

        public decimal TotalCollections => AssessmentFeeCollected + OtherCollections;
        public decimal TotalOutflow => AssessmentAgencyCost + OtherCosts + RefundAmount;
        public decimal NetRevenue => TotalCollections - TotalOutflow;

        // state
        public bool IsClosed { get; set; }
        public DateTime? ClosedOn { get; set; }
        public string? ClosedBy { get; set; }
    }
}
