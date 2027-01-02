using Microsoft.AspNetCore.Mvc.Rendering;

namespace TSSC.Unified.ViewModel
{
    public class GovBatchRowVM
    {
        public int RowNo { get; set; }                 // Excel row number
        public string? TrackerSource { get; set; }
        public string? SchemeType { get; set; }        // PMKVY / Non PMKVY
        public string? SchemeProgramModel { get; set; }
        public string? SubScheme { get; set; }
        public string? BatchId { get; set; }
        public string? JobRoleText { get; set; }
        public string? QpCode { get; set; }
        public int? JobRoleId { get; set; }
        public string? JobRoleTitle { get; set; }
        public string? BatchType { get; set; }
        public int? BatchSize { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public string? TPName { get; set; }
        public string? TCName { get; set; }
        public string? State { get; set; }
        public int? Enrolled { get; set; }
        public string? AAName { get; set; }
        public string? AAId { get; set; }
        public string? SpocName { get; set; }
        public string? SpocEmail { get; set; }
        public string? SpocMobile { get; set; }
        public bool? Aligned { get; set; }
        public DateTime? ReceivedDate { get; set; }
        public DateTime? AssignedDate { get; set; }
        public decimal? Rate { get; set; }
        public decimal? Amount { get; set; }
        public string? Manager { get; set; }
        public string? CurrentStatus { get; set; }
        public bool? AssessmentDone { get; set; }
        public DateTime? ActualAssessmentDate { get; set; }
        public List<string> Errors { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
        public bool IsValid => Errors.Count == 0;
    }

    public class GovRoleCheckVM
    {
        public string JobRole { get; set; } = "";
        public int Target { get; set; }
        public int Existing { get; set; }
        public int InFile { get; set; }
        public int After => Existing + InFile;
        public bool Over => After > Target;
    }

    public class GovUploadPreviewVM
    {
        public string Token { get; set; } = "";
        public int ProjectId { get; set; }
        public string ProjectName { get; set; } = "";
        public string FileName { get; set; } = "";
        public List<GovBatchRowVM> Rows { get; set; } = new();
        public List<GovRoleCheckVM> RoleChecks { get; set; } = new();
        public List<string> FileErrors { get; set; } = new();
        public int Total => Rows.Count;
        public int ErrorRows => Rows.Count(r => !r.IsValid);
        public int ValidRows => Rows.Count(r => r.IsValid);
        public int WarningRows => Rows.Count(r => r.IsValid && r.Warnings.Count > 0);
        public bool CanImport => FileErrors.Count == 0 && Rows.Count > 0 && ErrorRows == 0;
    }

    public class GovExistingBatchVM
    {
        public string BatchId { get; set; } = "";
        public string? TrackerSource { get; set; }
        public string? SchemeType { get; set; }
        public string? SchemeProgramModel { get; set; }
        public string? SubScheme { get; set; }
        public string? QpCode { get; set; }
        public string? JobRole { get; set; }
        public string? BatchType { get; set; }
        public int? BatchSize { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string? TP { get; set; }
        public string? TC { get; set; }
        public string? State { get; set; }
        public int? Enrolled { get; set; }
        public string? AAName { get; set; }
        public string? AAId { get; set; }
        public string? SpocName { get; set; }
        public string? SpocEmail { get; set; }
        public string? SpocMobile { get; set; }
        public bool? Aligned { get; set; }
        public DateTime? ReceivedDate { get; set; }
        public DateTime? AssignedDate { get; set; }
        public decimal? Rate { get; set; }
        public decimal? Amount { get; set; }
        public string? Manager { get; set; }
        public string? CurrentStatus { get; set; }
        public bool? AssessmentDone { get; set; }
        public DateTime? ActualAssessmentDate { get; set; }
        public string? Status { get; set; }
    }

    public class GovBatchUploadIndexVM
    {
        public List<SelectListItem> Projects { get; set; } = new();
        public int? ProjectId { get; set; }
        public string? ProjectName { get; set; }
        public string? Mode { get; set; }
        public int BatchCount { get; set; }
        public int EnrolledTotal { get; set; }
        public List<GovExistingBatchVM> Batches { get; set; } = new();
        public bool CanUpload { get; set; }
    }
}