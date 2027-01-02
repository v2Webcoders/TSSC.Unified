using Microsoft.AspNetCore.Mvc.Rendering;

namespace TSSC.Unified.ViewModel
{
    // ----- Assessment Team (HRMS) -----
    public class PiaAssessBatchVM
    {
        public int Id { get; set; }
        public int ProjectId { get; set; }
        public string BatchId { get; set; } = "";
        public string? ProjectName { get; set; }
        public string? JobRole { get; set; }
        public string? TP { get; set; }
        public string? TC { get; set; }
        public int Declared { get; set; }
        public int Candidates { get; set; }
        public int? AgencyId { get; set; }
        public string? AgencyName { get; set; }
        public DateTime? AssessmentDate { get; set; }
        public TimeSpan? StartTime { get; set; }
        public string? Mode { get; set; }
        public string? SubStatus { get; set; }         // latest submission: Submitted | Returned | Approved
        public int? SubmissionId { get; set; }
        public bool Approved { get; set; }
        public string State =>
            Approved ? "Approved" :
            SubStatus == "Submitted" ? "Submitted" :
            SubStatus == "Returned" ? "Returned" :
            AgencyId.HasValue && AssessmentDate.HasValue ? "Aligned" :
            Candidates > 0 ? "Ready to align" : "Needs candidates";
    }

    public class PiaAssessIndexVM
    {
        public string Scope { get; set; } = "todo";
        public List<PiaAssessBatchVM> Rows { get; set; } = new();
        public int TodoCount { get; set; }
        public int SubmittedCount { get; set; }
        public int ApprovedCount { get; set; }
        public int AllCount { get; set; }
    }

    public class PiaAlignVM
    {
        public int Id { get; set; }
        public string BatchId { get; set; } = "";
        public int ProjectId { get; set; }
        public string? ProjectName { get; set; }
        public string? JobRole { get; set; }
        public string? TP { get; set; }
        public string? TC { get; set; }
        public DateTime BatchStart { get; set; }
        public int Candidates { get; set; }
        public bool WasAligned { get; set; }
        public string? ReturnNote { get; set; }
        public List<AgencyOptionVM> Agencies { get; set; } = new();
        public List<PiaLogLineVM> Logs { get; set; } = new();
        // form
        public int? AgencyId { get; set; }
        public DateTime? AssessmentDate { get; set; }
        public string? StartTime { get; set; }
        public string? Mode { get; set; }
        public string? Remarks { get; set; }
    }

    public class PiaLogLineVM { public string Action { get; set; } = ""; public string? Note { get; set; } public string? By { get; set; } public DateTime On { get; set; } }

    public class PiaReviewRowVM
    {
        public string CandidateKey { get; set; } = "";
        public string Name { get; set; } = "";
        public DateTime AssessmentDate { get; set; }
        public decimal? Theory { get; set; }
        public decimal? Practical { get; set; }
        public decimal? Total { get; set; }
        public string Result { get; set; } = "";
        public string? Remarks { get; set; }
    }

    public class PiaReviewVM
    {
        public int SubmissionId { get; set; }
        public int BatchRecordId { get; set; }
        public string BatchId { get; set; } = "";
        public string? ProjectName { get; set; }
        public string? JobRole { get; set; }
        public string? AgencyName { get; set; }
        public DateTime? AlignedDate { get; set; }
        public string Status { get; set; } = "";
        public DateTime SubmittedOn { get; set; }
        public DateTime? ReviewedOn { get; set; }
        public string? ReturnNote { get; set; }
        public int PassCount { get; set; }
        public int FailCount { get; set; }
        public int AbsentCount { get; set; }
        public string? ResultFileName { get; set; }
        public string? AttendanceFileName { get; set; }
        public string? MarksSheetFileName { get; set; }
        public List<PiaReviewRowVM> Rows { get; set; } = new();
        public int Certificates { get; set; }
        public List<PiaLogLineVM> Logs { get; set; } = new();
        public bool CanDecide => Status == "Submitted";
    }

    // ----- Assessment agency (Agency area) -----
    public class PiaAgencyBatchVM
    {
        public int Id { get; set; }
        public string BatchId { get; set; } = "";
        public string? ProjectName { get; set; }
        public string? JobRole { get; set; }
        public int Candidates { get; set; }
        public DateTime? AssessmentDate { get; set; }
        public TimeSpan? StartTime { get; set; }
        public string? Mode { get; set; }
        public string? Remarks { get; set; }
        public string? SubStatus { get; set; }
        public int? SubmissionId { get; set; }
        public string? ReturnNote { get; set; }
        public bool Approved { get; set; }
        public string State => Approved ? "Approved" : SubStatus == "Submitted" ? "Submitted" : SubStatus == "Returned" ? "Returned" : "Awaiting results";
        public bool CanUpload => !Approved && SubStatus != "Submitted";
    }

    public class PiaUploadErrorVM { public int Row { get; set; } public string Column { get; set; } = ""; public string Message { get; set; } = ""; }

    public class PiaAgencyUploadVM
    {
        public PiaAgencyBatchVM Batch { get; set; } = new();
        public List<PiaUploadErrorVM> Errors { get; set; } = new();
    }
}
