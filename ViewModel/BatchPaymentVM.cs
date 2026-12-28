namespace TSSC.Unified.ViewModel
{
    public class BatchPaymentRowVM
    {
        public int Id { get; set; }
        public decimal Amount { get; set; }
        public int CandidateCount { get; set; }
        public string Status { get; set; } = "";
        public string? TransactionId { get; set; }        // PayU txnid
        public string? PaymentId { get; set; }            // PayU mihpayid
        public DateTime InitiatedOn { get; set; }
        public DateTime? PaidOn { get; set; }
        public DateTime? VerifiedOn { get; set; }
        public string? Remarks { get; set; }              // failure reason or Finance remarks
    }

    public class BatchPaymentVM
    {
        public int BatchRecordId { get; set; }
        public string BatchCode { get; set; } = "";
        public string? ProjectName { get; set; }
        public decimal? ProjectBudget { get; set; }       // AdminProjects.ProjectCost
        public decimal? FeePerCandidate { get; set; }
        public int Candidates { get; set; }               // enrolled
        public decimal AmountDue { get; set; }            // fee x candidates, 0 when already paid
        public decimal TotalAmount { get; set; }          // fee x candidates
        public bool TrainingCompleted { get; set; }
        public string State { get; set; } = "";           // NotReady | Due | InProgress | AwaitingVerification | Verified
        public string? BlockReason { get; set; }
        public bool CanPay { get; set; }
        public bool HasPendingCheck { get; set; }         // an Initiated payment exists
        public List<BatchPaymentRowVM> Payments { get; set; } = new();
    }

    public class FinancePaymentItemVM
    {
        public int PaymentId { get; set; }
        public int BatchRecordId { get; set; }
        public string BatchCode { get; set; } = "";
        public string? ProjectName { get; set; }
        public string? TpName { get; set; }
        public int CandidateCount { get; set; }
        public decimal FeePerCandidate { get; set; }
        public decimal Amount { get; set; }
        public string Status { get; set; } = "";
        public string? TransactionId { get; set; }
        public string? GatewayPaymentId { get; set; }
        public DateTime? PaidOn { get; set; }
        public DateTime? VerifiedOn { get; set; }
        public string? Remarks { get; set; }
    }

    public class ProjectFeeRowVM
    {
        public int ProjectId { get; set; }
        public string ProjectName { get; set; } = "";
        public decimal? ProjectCost { get; set; }
        public decimal? FeePerCandidate { get; set; }
        public int Target { get; set; }
    }
}
