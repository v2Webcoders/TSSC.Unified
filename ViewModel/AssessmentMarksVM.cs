using Microsoft.AspNetCore.Http;
using TSSC.Unified.Services;

namespace TSSC.Unified.ViewModel
{
    public class MarksQueueItemVM
    {
        public int BatchRecordId { get; set; }
        public string BatchCode { get; set; } = "";
        public string? ProjectName { get; set; }
        public string? TpName { get; set; }
        public string? AgencyName { get; set; }
        public DateTime? ScheduledDate { get; set; }
        public string? TemplateType { get; set; }
        public string? Route { get; set; }
        public bool SidhConfirmed { get; set; }
        public int Eligible { get; set; }
        public int LatestAttempt { get; set; }
        public int Passed { get; set; }
        public int Failed { get; set; }
        public int Absent { get; set; }
    }

    public class MarksAttemptCellVM
    {
        public int AttemptNo { get; set; }
        public string Result { get; set; } = "";
        public decimal? Theory { get; set; }
        public decimal? Practical { get; set; }
        public decimal? Total { get; set; }
        public DateTime AssessmentDate { get; set; }
        public string? Remarks { get; set; }
    }

    public class MarksCandidateVM
    {
        public string SourceCandidateId { get; set; } = "";
        public string CandidateName { get; set; } = "";
        public List<MarksAttemptCellVM> Attempts { get; set; } = new();
        public MarksAttemptCellVM? Latest => Attempts.OrderByDescending(a => a.AttemptNo).FirstOrDefault();
    }

    public class MarksUploadLogVM
    {
        public int Id { get; set; }
        public int AttemptNo { get; set; }
        public string FileName { get; set; } = "";
        public int RowCount { get; set; }
        public DateTime UploadedOn { get; set; }
    }

    public class AssessmentMarksVM
    {
        public int BatchRecordId { get; set; }
        public string BatchCode { get; set; } = "";
        public string? ProjectName { get; set; }
        public string? TpName { get; set; }
        public string? AgencyName { get; set; }
        public DateTime? ScheduledDate { get; set; }
        public DateTime BatchStart { get; set; }
        public string? TemplateType { get; set; }          // CSR | Paid
        public string? Route { get; set; }                 // Paid: SIDH | Portal
        public DateTime? SidhConfirmedOn { get; set; }
        public string? SidhReference { get; set; }

        public int Attempt { get; set; }                       // selected attempt
        public List<int> AllowedAttempts { get; set; } = new();
        public int ExpectedCount { get; set; }                 // candidates the selected attempt must contain

        public bool ShowAll { get; set; }                       // show every attempt in the results table
        public List<(string Id, string Name)> ExpectedCandidates { get; set; } = new();
        public List<MarksCandidateVM> Candidates { get; set; } = new();
        public int MaxAttempt { get; set; }
        public List<MarksUploadLogVM> Uploads { get; set; } = new();
        public List<WeeklyError> Errors { get; set; } = new();
    }
}
