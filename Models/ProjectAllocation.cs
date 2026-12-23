using System.ComponentModel.DataAnnotations.Schema;
using System.ComponentModel.DataAnnotations;

namespace TSSC.Unified.Models
{
    [Table("ProjectAllocation", Schema = "dbo")]
    public class ProjectAllocation
    {
        public int Id { get; set; }
        public int ProjectId { get; set; }
        public Project Project { get; set; } = null!;
        public int TpId { get; set; }
        [ForeignKey(nameof(TpId))]
        public TPRegistration Tp { get; set; } = null!;
        public int Target { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public bool IsActive { get; set; } = true;
        public string CreatedBy { get; set; } = "";
        public DateTime CreatedOn { get; set; }
    }

    public class AllocationInput
    {
        [Range(1, int.MaxValue)] public int ProjectId { get; set; }
        [Range(1, int.MaxValue)] public int TpId { get; set; }
        [Range(1, int.MaxValue)] public int Target { get; set; }
        [Required] public DateTime? StartDate { get; set; }
        [Required] public DateTime? EndDate { get; set; }
    }
}
