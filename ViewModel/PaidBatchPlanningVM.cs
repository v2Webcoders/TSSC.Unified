using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using TSSC.Unified.Models;

namespace TSSC.Unified.ViewModel;

public class PaidBatchRowVM
{
    public int Id { get; set; }
    public string BatchId { get; set; } = "";
    public string? ProjectName { get; set; }
    public string? TpName { get; set; }
    public string? CenterName { get; set; }
    public string? JobRoleName { get; set; }
    public string? TrainerName { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public int? BatchSize { get; set; }
    public int CandidateCount { get; set; }
    public string Status { get; set; } = "";
    public DateTime? TrainingCompletedOn { get; set; }
}

public class PaidBatchCreateVM : IValidatableObject
{
    [Required(ErrorMessage = "Select a project.")] public int? ProjectId { get; set; }
    [Required(ErrorMessage = "Select a training partner.")] public int? TpId { get; set; }
    [Required, StringLength(50)] public string BatchId { get; set; } = "";
    [Required(ErrorMessage = "Select a scheme.")] public int? SchemeId { get; set; }
    [Required(ErrorMessage = "Select a job role.")] public int? JobRoleId { get; set; }
    [Required(ErrorMessage = "Select a training centre.")] public int? TrainingCenterId { get; set; }
    [Required(ErrorMessage = "Select a trainer.")] public int? TrainerRegistrationId { get; set; }
    [Required, Range(1, 1000, ErrorMessage = "Batch size must be between 1 and 1000.")] public int? BatchSize { get; set; }
    [Required, DataType(DataType.Date)] public DateTime? StartDate { get; set; }
    [Required, DataType(DataType.Date)] public DateTime? EndDate { get; set; }

    public List<SelectListItem> Projects { get; set; } = new();
    public List<SelectListItem> Tps { get; set; } = new();
    public List<SelectListItem> Schemes { get; set; } = new();
    public List<SelectListItem> JobRoles { get; set; } = new();
    public List<SelectListItem> Centers { get; set; } = new();
    public List<SelectListItem> Trainers { get; set; } = new();

    public IEnumerable<ValidationResult> Validate(ValidationContext ctx)
    {
        if (StartDate.HasValue && EndDate.HasValue && EndDate.Value.Date < StartDate.Value.Date)
            yield return new ValidationResult("End Date cannot be earlier than Start Date.", new[] { nameof(EndDate) });
    }
    
}

public class PaidBatchCandidateRowVM
{
    public string SourceCandidateId { get; set; } = "";
    public string CandidateName { get; set; } = "";
    public string Mobile { get; set; } = "";
    public string? Email { get; set; }
    public string? Gender { get; set; }
    public DateTime? DOB { get; set; }
    public string? Qualification { get; set; }
    public string? State { get; set; }
    public string? District { get; set; }
    public string? ProgramId { get; set; }
    public string Status { get; set; } = "";
    public int? RegistrationId { get; set; }
    public bool HasDocument { get; set; }
    public string? DocumentName { get; set; }
}

public class PaidBatchDetailsVM
{
    public int Id { get; set; }
    public string BatchId { get; set; } = "";
    public string Status { get; set; } = "";
    public string? ProjectName { get; set; }
    public string? TpName { get; set; }
    public string? SchemeName { get; set; }
    public string? CenterName { get; set; }
    public string? JobRoleName { get; set; }
    public string? TrainerName { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public int? BatchSize { get; set; }
    public List<PaidBatchCandidateRowVM> Candidates { get; set; } = new();
    public List<BatchAttendanceUpload> AttendanceUploads { get; set; } = new();
    public DateTime? TrainingCompletedOn { get; set; }
    public string? PaymentState { get; set; }
}
