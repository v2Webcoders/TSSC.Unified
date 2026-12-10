using System.ComponentModel.DataAnnotations;

namespace TSSC.Unified.ViewModel
{
    public class BatchReuploadVM
    {
        public int Id { get; set; }
        public string BatchId { get; set; } = string.Empty;
        public string TemplateType { get; set; } = string.Empty;
        public int CurrentCandidateCount { get; set; }

        [Required(ErrorMessage = "Please select the Excel file.")]
        public IFormFile? CandidateFile { get; set; }

        [Range(typeof(bool), "true", "true",
            ErrorMessage = "Please confirm that the candidate list will be replaced.")]
        public bool ConfirmReplace { get; set; }
    }
}
