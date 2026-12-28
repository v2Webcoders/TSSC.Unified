namespace TSSC.Unified.ViewModel
{
    public class ApprovalProjectOptionVM { public int ProjectId { get; set; } public string ProjectName { get; set; } = ""; }
    public class ApprovalTpOptionVM { public int TpId { get; set; } public string TpName { get; set; } = ""; }

    public class ApprovalBatchOptionVM
    {
        public int Id { get; set; }
        public string BatchId { get; set; } = "";
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public int? BatchSize { get; set; }
        public int Filled { get; set; }
        public string SeatsText => BatchSize.HasValue ? $"{Math.Max(BatchSize.Value - Filled, 0)} seats left" : "no size set";
    }

    public class ApprovalRowVM
    {
        public int RegistrationId { get; set; }
        public string SourceCandidateId { get; set; } = "";
        public string CandidateName { get; set; } = "";
        public string Mobile { get; set; } = "";
        public string? Email { get; set; }
        public string? Gender { get; set; }
        public DateTime? DOB { get; set; }
        public string? Qualification { get; set; }
        public string? State { get; set; }
        public string? District { get; set; }
        public string? ProgramId { get; set; }
        public string? TpRemarks { get; set; }
        public string Status { get; set; } = "";
        public string? ReviewRemarks { get; set; }
        public string? BatchId { get; set; }
        public DateTime RegisteredOn { get; set; }
        public bool HasDocument { get; set; }
        public string? DocumentName { get; set; }

    }

    public class PaidCandidateApprovalVM
    {
        public List<ApprovalProjectOptionVM> Projects { get; set; } = new();
        public List<ApprovalTpOptionVM> Tps { get; set; } = new();
        public int? ProjectId { get; set; }
        public int? TpId { get; set; }
        public string Status { get; set; } = "Registered";

        public int Registered { get; set; }
        public int Approved { get; set; }
        public int Rejected { get; set; }
        public int Assigned { get; set; }

        public List<ApprovalRowVM> Rows { get; set; } = new();
        public List<ApprovalBatchOptionVM> Batches { get; set; } = new();
    }
}
