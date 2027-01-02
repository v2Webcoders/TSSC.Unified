using TSSC.Unified.Services;

namespace TSSC.Unified.ViewModel
{
    public class AgencyResultRowVM
    {
        public int BatchRecordId { get; set; }
        public string BatchCode { get; set; } = "";
        public string? ProjectName { get; set; }
        public DateTime? ScheduledDate { get; set; }
        public int? NextAttempt { get; set; }          // null = nothing left to upload
        public string State { get; set; } = "";        // To upload | Submitted | Returned | Completed
        public string? ReturnRemarks { get; set; }
    }

    public class AgencyResultUploadVM
    {
        public AgencyResultRowVM Batch { get; set; } = new();
        public List<WeeklyError> Errors { get; set; } = new();
    }

    public class AgencyReviewListVM
    {
        public int Id { get; set; }
        public string BatchCode { get; set; } = "";
        public string? ProjectName { get; set; }
        public string? AgencyName { get; set; }
        public int AttemptNo { get; set; }
        public int PassCount { get; set; }
        public int FailCount { get; set; }
        public int AbsentCount { get; set; }
        public string Status { get; set; } = "";
        public DateTime SubmittedOn { get; set; }
    }

    public class AgencyReviewVM
    {
        public AgencyReviewListVM Head { get; set; } = new();
        public List<(string Id, string Name, AssessmentMarkRow Mark)> Rows { get; set; } = new();
        public List<WeeklyError> Errors { get; set; } = new();
        public string? ReturnRemarks { get; set; }
    }
}
