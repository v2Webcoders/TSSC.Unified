namespace TSSC.Unified.ViewModel
{
    public class PiaRowVM
    {
        public int RowNo { get; set; }
        public Dictionary<string, string> Values { get; set; } = new();
        public string? CandidateId { get; set; }
        public string? Name { get; set; }
        public string? Gender { get; set; }
        public DateTime? DOB { get; set; }
        public string? Mobile { get; set; }
        public string? Email { get; set; }
        public string? AadhaarLast4 { get; set; }
        public int? ExistingCandidateId { get; set; }
        public bool ReplacesReturned { get; set; }
        public List<string> Errors { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
        public bool IsValid => Errors.Count == 0;
        public string? Get(string header) => Values.TryGetValue(header, out var v) ? v : null;
    }

    public class PiaBatchVM
    {
        public int Id { get; set; }
        public int ProjectId { get; set; }
        public string BatchId { get; set; } = "";
        public string? ProjectName { get; set; }
        public string? JobRole { get; set; }
        public string? TpText { get; set; }          // TP name as received from the Government portal
        public string? TC { get; set; }
        public string? State { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public int Enrolled { get; set; }
        public int? TpId { get; set; }
        public string? TpName { get; set; }          // assigned registered TP
        public int Pending { get; set; }
        public int Approved { get; set; }
        public int Returned { get; set; }
        public int Remaining => Math.Max(0, Enrolled - Pending - Approved);
    }

    public class PiaCandidateVM
    {
        public int LinkId { get; set; }              // BatchCandidates.Id
        public string? CandidateId { get; set; }
        public string Name { get; set; } = "";
        public string? Gender { get; set; }
        public DateTime? DOB { get; set; }
        public string? Mobile { get; set; }
        public string? Email { get; set; }
        public string? Education { get; set; }
        public string? State { get; set; }
        public string? District { get; set; }
        public string Status { get; set; } = "";
        public string? Note { get; set; }
        public Dictionary<string, string?> Profile { get; set; } = new();
    }

    public class PiaBatchPageVM
    {
        public PiaBatchVM Batch { get; set; } = new();
        public List<PiaCandidateVM> Candidates { get; set; } = new();
    }

    public class PiaPreviewVM
    {
        public PiaBatchVM Batch { get; set; } = new();
        public string FileName { get; set; } = "";
        public string Token { get; set; } = "";
        public List<string> FileErrors { get; set; } = new();
        public List<PiaRowVM> Rows { get; set; } = new();
        public int ErrorRows => Rows.Count(r => !r.IsValid);
        public bool CanImport => FileErrors.Count == 0 && Rows.Count > 0 && ErrorRows == 0;
    }

    public class PiaTpOptionVM { public int Id { get; set; } public string Name { get; set; } = ""; public string? Status { get; set; } public bool HasLogin { get; set; } }

    public class PiaAssignGroupVM
    {
        public string TpText { get; set; } = "";
        public int Batches { get; set; }
        public int Assigned { get; set; }
        public int? CurrentTpId { get; set; }
        public int? SuggestedTpId { get; set; }
    }

    public class PiaApprovalIndexVM
    {
        public List<PiaBatchVM> Batches { get; set; } = new();
        public List<PiaAssignGroupVM> Groups { get; set; } = new();
        public List<PiaTpOptionVM> Tps { get; set; } = new();
    }
}
