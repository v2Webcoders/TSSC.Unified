using Microsoft.AspNetCore.Mvc.Rendering;

namespace TSSC.Unified.ViewModel
{
    public class GovProjectRowVM
    {
        public int ProjectId { get; set; }
        public string ProjectName { get; set; } = "";
        public string TypeName { get; set; } = "";
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public decimal? ProjectCost { get; set; }
        public int TotalTarget { get; set; }
        public string? Mode { get; set; }
        public string? SetupStatus { get; set; }      // null = not started | Draft | Ready
        public int AllocatedTarget { get; set; }
        public decimal MilestonePercent { get; set; }
    }

    public class GovProjectListVM
    {
        public string Scope { get; set; } = "all";    // all | pending | ready
        public List<GovProjectRowVM> Rows { get; set; } = new();
        public int Total { get; set; }
        public int Pending { get; set; }
        public int Ready { get; set; }
        public bool CanEdit { get; set; }
    }

    public class GovTargetRowVM
    {
        public int? JobRoleId { get; set; }
        public string? State { get; set; }
        public string? Location { get; set; }
        public int? Target { get; set; }
    }

    public class GovMilestoneRowVM
    {
        public string? Name { get; set; }
        public decimal? Percent { get; set; }
        public DateTime? DueDate { get; set; }
    }

    public class GovProjectSetupVM
    {
        public int ProjectId { get; set; }
        public string? Mode { get; set; }

        // read-only header
        public string ProjectName { get; set; } = "";
        public string TypeName { get; set; } = "";
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public decimal? ProjectCost { get; set; }
        public int TotalTarget { get; set; }
        public string? Status { get; set; }           // Draft | Ready
        public bool CanEdit { get; set; }

        public List<GovTargetRowVM> Targets { get; set; } = new();
        public List<GovMilestoneRowVM> Milestones { get; set; } = new();

        public List<SelectListItem> JobRoles { get; set; } = new();
        public List<string> States { get; set; } = new();
    }
}
