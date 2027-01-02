using Microsoft.AspNetCore.Mvc.Rendering;

namespace TSSC.Unified.ViewModel
{
    public class GovCandRowVM
    {
        public int RowNo { get; set; }
        public string? BatchId { get; set; }
        public int? BatchRecordId { get; set; }
        public string? SourceCandidateId { get; set; }
        public string? Name { get; set; }
        public DateTime? DOB { get; set; }
        public string? Gender { get; set; }
        public string? Mobile { get; set; }
        public string? Email { get; set; }
        public string? Qualification { get; set; }
        public string? State { get; set; }
        public string? District { get; set; }
        public int? ExistingCandidateId { get; set; }      // an existing Candidates row will be linked instead of creating a new one
        public List<string> Errors { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
        public bool IsValid => Errors.Count == 0;
    }

    public class GovCandBatchCheckVM
    {
        public int BatchRecordId { get; set; }
        public string BatchId { get; set; } = "";
        public string? JobRole { get; set; }
        public int Declared { get; set; }          // enrolled candidates declared on the batch
        public int Existing { get; set; }          // candidates already uploaded
        public int InFile { get; set; }
        public int After => Existing + InFile;
        public bool Over => After > Declared;
        public bool Complete => After == Declared;
    }

    public class GovCandPreviewVM
    {
        public int ProjectId { get; set; }
        public string ProjectName { get; set; } = "";
        public string FileName { get; set; } = "";
        public string Token { get; set; } = "";
        public List<string> FileErrors { get; set; } = new();
        public List<GovCandRowVM> Rows { get; set; } = new();
        public List<GovCandBatchCheckVM> BatchChecks { get; set; } = new();
        public int Total => Rows.Count;
        public int ValidRows => Rows.Count(r => r.IsValid);
        public int ErrorRows => Rows.Count(r => !r.IsValid);
        public int WarningRows => Rows.Count(r => r.IsValid && r.Warnings.Count > 0);
        public bool CanImport => FileErrors.Count == 0 && Rows.Count > 0 && ErrorRows == 0;
    }

    public class GovCandBatchSummaryVM
    {
        public string BatchId { get; set; } = "";
        public string? JobRole { get; set; }
        public string? TP { get; set; }
        public string? TC { get; set; }
        public int Declared { get; set; }
        public int Uploaded { get; set; }
    }

    public class GovCandListRowVM
    {
        public string BatchId { get; set; } = "";
        public string? CandidateId { get; set; }
        public string Name { get; set; } = "";
        public DateTime? DOB { get; set; }
        public string? Gender { get; set; }
        public string? Mobile { get; set; }
        public string? Email { get; set; }
        public string? Qualification { get; set; }
        public string? State { get; set; }
        public string? District { get; set; }
        public string? Status { get; set; }
    }

    public class GovCandDetailRowVM
    {
        public string? CandidateId { get; set; }
        public string Name { get; set; } = "";
        public DateTime? DOB { get; set; }
        public string? Gender { get; set; }
        public string? Mobile { get; set; }
        public string? Email { get; set; }
        public string? Qualification { get; set; }
        public string? State { get; set; }
        public string? District { get; set; }
        public string? ProgramId { get; set; }
        public DateTime? EnrollmentDate { get; set; }
        public string? Status { get; set; }
        public string? CourseOrJobRole { get; set; }
        public DateTime? TrainingStartDate { get; set; }
        public DateTime? TrainingEndDate { get; set; }
        public string? AssessmentStatus { get; set; }
        public decimal? AssessmentScore { get; set; }
        public string? CertificationStatus { get; set; }
        public string? CertificateNumber { get; set; }
        public string? PlacementStatus { get; set; }
        public string? EmployerName { get; set; }
        public DateTime? PlacementDate { get; set; }
        public string? ConsentOrRecordReference { get; set; }
        public string? Remarks { get; set; }
    }

    public class GovCandBatchDetailsVM
    {
        public int ProjectId { get; set; }
        public string ProjectName { get; set; } = "";
        public GovExistingBatchVM Batch { get; set; } = new();     // from GovBatchUploadVM.cs (Step 17)
        public List<GovCandDetailRowVM> Candidates { get; set; } = new();
    }

    public class GovCandUploadIndexVM
    {
        public List<SelectListItem> Projects { get; set; } = new();
        public int? ProjectId { get; set; }
        public string? ProjectName { get; set; }
        public bool CanUpload { get; set; }
        public int BatchCount { get; set; }
        public int DeclaredTotal { get; set; }
        public int UploadedTotal { get; set; }
        public List<GovCandBatchSummaryVM> Batches { get; set; } = new();
        public List<GovCandListRowVM> Candidates { get; set; } = new();
    }
}
