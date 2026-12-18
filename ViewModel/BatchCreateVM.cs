using Microsoft.AspNetCore.Mvc.Rendering;
using System.ComponentModel.DataAnnotations;

namespace TSSC.Unified.ViewModel
{
    public class BatchCreateVM
    {
        //[Required(ErrorMessage = "Batch Name is required.")]
        public string BatchName { get; set; } = string.Empty;
        public string? BatchCode { get; set; }

        [Required(ErrorMessage = "Please select Job Role.")]
        public int? JobRoleId { get; set; }

        public int? TPId { get; set; }
       
        //[Required(ErrorMessage = "Start Date is required.")]
        public DateTime? StartDate { get; set; }

        //[Required(ErrorMessage = "End Date is required.")]
        public DateTime? EndDate { get; set; }

        public string? BatchMasterTrainer { get; set; }
        public int? AssessmentAgencyId { get; set; }

        public string? AssignedBy { get; set; }

        public DateTime? AssignedDate { get; set; }
        public List<SelectListItem> JobRoleList { get; set; } = new();

        public List<SelectListItem> TPList { get; set; } = new();
        public List<int> SelectedTrainerIds { get; set; } = new();
        // =====================================
        // DOMAIN TRAINING
        // =====================================

        [Required(ErrorMessage = "Domain Start Date is required.")]
        public DateTime? DomainStartDate { get; set; }

        [Required(ErrorMessage = "Domain End Date is required.")]
        public DateTime? DomainEndDate { get; set; }

        //[Required(ErrorMessage = "Please select Domain Master Trainer.")]
        public int? DomainMasterTrainerId { get; set; }


        // =====================================
        // PLATFORM TRAINING
        // =====================================

        [Required(ErrorMessage = "Platform Start Date is required.")]
        public DateTime? PlatformStartDate { get; set; }

        [Required(ErrorMessage = "Platform End Date is required.")]
        public DateTime? PlatformEndDate { get; set; }

        //[Required(ErrorMessage = "Please select Platform Master Trainer.")]
        public int? PlatformMasterTrainerId { get; set; }


        // =====================================
        // MASTER TRAINER DROPDOWN
        // =====================================

        public List<SelectListItem> MasterTrainerList { get; set; } = new();
        public int? DomainAssessmentAgencyId { get; set; }

        public int? PlatformAssessmentAgencyId { get; set; }

        public List<SelectListItem> AssessmentAgencyList { get; set; } = new();
        // Domain Result
        public bool DomainResultUploaded { get; set; }
        public DateTime? DomainResultUploadedDate { get; set; }
        public string? DomainResultFileName { get; set; }
        public string? DomainResultFilePath { get; set; }

        // Platform Result
        public bool PlatformResultUploaded { get; set; }
        public DateTime? PlatformResultUploadedDate { get; set; }
        public string? PlatformResultFileName { get; set; }
        public string? PlatformResultFilePath { get; set; }
        public DateTime? AgencyReassignDate { get; set; }

        public DateTime? MasterTrainerReassignDate { get; set; }
    }
}
