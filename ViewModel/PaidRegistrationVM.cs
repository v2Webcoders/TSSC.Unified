namespace TSSC.Unified.ViewModel
{
    public class PaidRegistrationRowVM
    {
        public int Row { get; set; }
        public string? CandidateId { get; set; }
        public string? ProgramId { get; set; }
        public string? CandidateName { get; set; }
        public string? Mobile { get; set; }
        public string? Email { get; set; }
        public string? Gender { get; set; }
        public DateTime? DOB { get; set; }
        public string? Qualification { get; set; }
        public string? State { get; set; }
        public string? District { get; set; }
        public string? Remarks { get; set; }
    }

    public class PaidRegistrationError
    {
        public int Row { get; set; }
        public string Column { get; set; } = "";
        public string Message { get; set; } = "";
    }

    public class PaidRegistrationListItemVM
    {
        public string SourceCandidateId { get; set; } = "";
        public string CandidateName { get; set; } = "";
        public string Mobile { get; set; } = "";
        public string? Email { get; set; }
        public string? ProgramId { get; set; }
        public string? Gender { get; set; }
        public DateTime? DOB { get; set; }
        public string? Qualification { get; set; }
        public string? State { get; set; }
        public string? District { get; set; }
        public string? TpRemarks { get; set; }
        public string Status { get; set; } = "";
        public string? ReviewRemarks { get; set; }
        public string? BatchId { get; set; }
        public DateTime RegisteredOn { get; set; }
        public int RegistrationId { get; set; }
        public bool HasDocument { get; set; }
        public string? DocumentName { get; set; }
        public bool CanUploadDocument { get; set; }

    }

    public class PaidProjectOptionVM
    {
        public int ProjectId { get; set; }
        public string ProjectName { get; set; } = "";
    }

    public class PaidRegistrationVM
    {
        public List<PaidProjectOptionVM> Projects { get; set; } = new();
        public int? ProjectId { get; set; }
        public string? ProjectName { get; set; }

        public int Registered { get; set; }
        public int Approved { get; set; }
        public int Rejected { get; set; }
        public int Assigned { get; set; }

        public List<PaidRegistrationListItemVM> Items { get; set; } = new();
        public List<PaidRegistrationError> Errors { get; set; } = new();
    }
}
