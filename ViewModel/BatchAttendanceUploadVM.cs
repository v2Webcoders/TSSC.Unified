using TSSC.Unified.Models;

namespace TSSC.Unified.ViewModel
{
    public class BatchAttendanceUploadVM
    {
        public int BatchRecordId { get; set; }

        public string? BatchCode { get; set; }

        public string? SchemeName { get; set; }

        public string? ProjectName { get; set; }

        public string? CenterName { get; set; }

        public string? JobRoleName { get; set; }

        public string? TrainerName { get; set; }

        public DateTime StartDate { get; set; }

        public DateTime EndDate { get; set; }

        public string? BatchStatus { get; set; }

        public string? AssessmentStatus { get; set; }

        public IFormFile? AttendanceFile { get; set; }

        public List<BatchAttendanceUpload> UploadHistory { get; set; }
            = new();

        public string? TemplateType { get; set; }
        public bool CanUpload { get; set; }
        public bool CanMarkReady { get; set; }
        public string? BlockReason { get; set; }
        public decimal ThresholdPercent { get; set; } = 75;
        public List<AttendanceSummaryRow> Summary { get; set; } = new();
        public List<TSSC.Unified.Services.ImportError> Errors { get; set; } = new();

    }
    public class AttendanceSummaryRow
    {
        public string CandidateKey { get; set; } = "";
        public string CandidateName { get; set; } = "";
        public int MarkedDays { get; set; }
        public int Present { get; set; }
        public int Absent { get; set; }
        public int Leave { get; set; }
        public decimal Percent { get; set; }
        public bool Below { get; set; }
    }
}
