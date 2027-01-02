namespace TSSC.Unified.ViewModel
{
    public class GovClaimsProjectRowVM
    {
        public int ProjectId { get; set; }
        public string ProjectName { get; set; } = "";
        public string TypeName { get; set; } = "";
        public decimal? Cost { get; set; }
        public int Milestones { get; set; }
        public int Claims { get; set; }
        public int Reconciled { get; set; }
        public decimal ClaimedAmount { get; set; }
        public decimal ReleasedAmount { get; set; }
        public bool Closed { get; set; }
    }

    public class GovClaimsIndexVM
    {
        public List<GovClaimsProjectRowVM> Rows { get; set; } = new();
        public decimal TotalClaimed { get; set; }
        public decimal TotalReleased { get; set; }
        public int OpenProjects { get; set; }
        public int ClosedProjects { get; set; }
    }

    public class GovReleaseVM { public int Id { get; set; } public decimal Amount { get; set; } public DateTime ReceivedOn { get; set; } public string Reference { get; set; } = ""; public string? Remarks { get; set; } public string? RecordedBy { get; set; } }
    public class GovLogVM { public string Action { get; set; } = ""; public string? Note { get; set; } public string? By { get; set; } public DateTime On { get; set; } }

    public class GovMilestoneClaimVM
    {
        public int MilestoneId { get; set; }
        public string Name { get; set; } = "";
        public decimal Percent { get; set; }
        public DateTime? DueDate { get; set; }
        public decimal Amount { get; set; }               // % of project cost (or the saved claim amount)
        public int? ClaimId { get; set; }
        public string? Status { get; set; }
        public string? EvidenceNotes { get; set; }
        public int BatchCount { get; set; }
        public int EnrolledCount { get; set; }
        public int AssessedBatchCount { get; set; }
        public string? ReturnNote { get; set; }
        public DateTime? ClientSubmittedOn { get; set; }
        public string? ClientReference { get; set; }
        public string? ReconcileNote { get; set; }
        public decimal Released { get; set; }
        public List<GovReleaseVM> Releases { get; set; } = new();
        public List<GovLogVM> Logs { get; set; } = new();
        public decimal Outstanding => Amount - Released;
    }

    public class GovClaimsProjectVM
    {
        public int ProjectId { get; set; }
        public string ProjectName { get; set; } = "";
        public string TypeName { get; set; } = "";
        public decimal? Cost { get; set; }
        public string? Mode { get; set; }
        public bool Closed { get; set; }
        public DateTime? ClosedOn { get; set; }
        public string? ClosedBy { get; set; }
        public List<GovMilestoneClaimVM> Milestones { get; set; } = new();
        public int BatchCount { get; set; }
        public int EnrolledCount { get; set; }
        public int AssessedBatchCount { get; set; }
        public bool CanPia { get; set; }
        public bool CanFinance { get; set; }
        public bool CanClose { get; set; }
        public List<string> CloseBlockers { get; set; } = new();
        public decimal TotalClaim => Milestones.Sum(m => m.Amount);
        public decimal TotalReleased => Milestones.Sum(m => m.Released);
        public string? UcPath { get; set; }
        public string? AuditPath { get; set; }
        public string? CompletionPath { get; set; }
        public string? ClosureRemarks { get; set; }
    }
}
