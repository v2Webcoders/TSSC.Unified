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
    }
}
