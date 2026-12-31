using System.ComponentModel.DataAnnotations;

namespace TSSC.Unified.ViewModel
{
    public class JobRoleViewModel
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Please enter QP Code.")]
        public string QPCode { get; set; }

        [Required(ErrorMessage = "Please enter Job Role Title.")]
        public string JobRoleTitle { get; set; }

        public string Description { get; set; }

        public int? SubSectorId { get; set; }
        public string? NewSubSectorName { get; set; }

        public string QPVersion { get; set; }

        public string NSQFLevel { get; set; }

        public string EducationQualification { get; set; }

        public decimal? QPHours { get; set; }
        [Required(ErrorMessage = "Please enter ValidFrom date.")]
        [DataType(DataType.Date)]
        public DateTime? ValidFrom { get; set; }
        [Required(ErrorMessage = "Please enter ValidTo date.")]
        [DataType(DataType.Date)]
        public DateTime? ValidTo { get; set; }
        [Required(ErrorMessage = "Please select Job Role Category.")]
        public string? JobRoleCategory { get; set; }
        public decimal Credits { get; set; }
        public string? Occupation { get; set; }
        public List<JobRoleDocumentViewModel> Documents { get; set; }
            = new List<JobRoleDocumentViewModel>();
        public string UploadFormKey { get; set; } = Guid.NewGuid().ToString();
    }

    public class JobRoleDocumentViewModel
    {
        public string? DocumentType { get; set; }

        public string? Language { get; set; }

        public IFormFile? File { get; set; }
        public string? FileName { get; set; }

        public string? FilePath { get; set; }
    }
}