using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models
{
    // DbSets to add to AppdbContext:
    //   public DbSet<GovProjectSetup> GovProjectSetups { get; set; }
    //   public DbSet<GovProjectTarget> GovProjectTargets { get; set; }
    //   public DbSet<GovProjectMilestone> GovProjectMilestones { get; set; }
    [Table("GovProjectSetups")]
    public class GovProjectSetup
    {
        public int Id { get; set; }
        public int ProjectId { get; set; }
        [Required, StringLength(30)] public string Mode { get; set; } = "TrainingAndAssessment";
        [Required, StringLength(10)] public string Status { get; set; } = "Draft";
        public DateTime UpdatedOn { get; set; } = DateTime.UtcNow;
        [StringLength(256)] public string? UpdatedBy { get; set; }
        public DateTime? ReadyOn { get; set; }
        [StringLength(256)] public string? ReadyBy { get; set; }
    }

    [Table("GovProjectTargets")]
    public class GovProjectTarget
    {
        public int Id { get; set; }
        public int ProjectId { get; set; }
        public int JobRoleId { get; set; }
        [Required, StringLength(100)] public string State { get; set; } = "";
        [StringLength(150)] public string? Location { get; set; }
        public int Target { get; set; }
    }

    [Table("GovProjectMilestones")]
    public class GovProjectMilestone
    {
        public int Id { get; set; }
        public int ProjectId { get; set; }
        [Required, StringLength(200)] public string Name { get; set; } = "";
        [Column(TypeName = "decimal(5,2)")] public decimal Percent { get; set; }
        [Column(TypeName = "date")] public DateTime? DueDate { get; set; }
        public int SortOrder { get; set; }
    }
}
