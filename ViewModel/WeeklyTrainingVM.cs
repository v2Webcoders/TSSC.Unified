using Microsoft.AspNetCore.Http;
using TSSC.Unified.Services;

namespace TSSC.Unified.ViewModel
{
    public class WeeklyRowVM
    {
        public int WeekNo { get; set; }
        public DateTime Start { get; set; }
        public DateTime End { get; set; }
        public bool IsOpen { get; set; }
        public int? SubmissionId { get; set; }
        public bool HasAttendance { get; set; }
        public int? AttendanceTotal { get; set; }
        public int? AttendancePresent { get; set; }
        public int PhotoCount { get; set; }
        public int VideoCount { get; set; }
        public DateTime? UpdatedOn { get; set; }
        // complete = attendance + at least one photo
        public bool IsComplete => HasAttendance && PhotoCount > 0;
        public double? AttendancePct =>
            AttendanceTotal is > 0 ? Math.Round((AttendancePresent ?? 0) * 100.0 / AttendanceTotal.Value, 1) : null;
    }

    public class WeeklyIndexVM
    {
        public int BatchRecordId { get; set; }
        public string BatchCode { get; set; } = "";
        public string? ProjectName { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public int CandidateCount { get; set; }
        public List<WeeklyRowVM> Weeks { get; set; } = new();
        public double? OverallAttendancePct { get; set; }

        public DateTime? CompletedOn { get; set; }
        public bool IsCompleted => CompletedOn.HasValue;
        public bool AllWeeksComplete { get; set; }
        public bool CanComplete { get; set; }
        public string? CompleteBlockedReason { get; set; }
        public List<int> MissingWeeks { get; set; } = new();
        public string? CompletionRemarks { get; set; }
        public List<WeeklyEligibilityRowVM> Eligibility { get; set; } = new();
    }

    public class WeeklyEligibilityRowVM
    {
        public int CandidateId { get; set; }
        public string SourceCandidateId { get; set; } = "";
        public string CandidateName { get; set; } = "";
        public int MarkedDays { get; set; }
        public int PresentDays { get; set; }
        public double? Pct => MarkedDays > 0 ? Math.Round(PresentDays * 100.0 / MarkedDays, 1) : null;
        public bool HasData => MarkedDays > 0;
        public bool Eligible => Pct.HasValue && Pct.Value >= TSSC.Unified.Services.WeeklyTrainingHelper.EligibilityThreshold;
    }

    public class WeeklyMediaVM
    {
        public int Id { get; set; }
        public string MediaType { get; set; } = "";
        public string? OriginalName { get; set; }
        public string? Url { get; set; }
    }

    public class WeeklyWeekVM
    {
        public int BatchRecordId { get; set; }
        public string BatchCode { get; set; } = "";
        public int WeekNo { get; set; }
        public DateTime Start { get; set; }
        public DateTime End { get; set; }
        public int? SubmissionId { get; set; }
        public string? AttendanceFileName { get; set; }
        public int? AttendanceTotal { get; set; }
        public int? AttendancePresent { get; set; }
        public List<WeeklyMediaVM> Photos { get; set; } = new();
        public List<WeeklyMediaVM> Videos { get; set; } = new();
        public string? VideoLinksText { get; set; }
        public List<WeeklyError> Errors { get; set; } = new();
    }

    // Reviewer screens (CSRTeam / COETeam)
    public class WeeklyBatchListItemVM
    {
        public int BatchRecordId { get; set; }
        public string BatchCode { get; set; } = "";
        public string? ProjectName { get; set; }
        public string? TpName { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string Status { get; set; } = "";
        public int TotalWeeks { get; set; }
        public int CompleteWeeks { get; set; }
        public double? AttendancePct { get; set; }
        public DateTime? CompletedOn { get; set; }
    }
}
