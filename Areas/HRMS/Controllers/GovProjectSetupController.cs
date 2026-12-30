using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using TSSC.Unified.Models;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    // Government projects, step 1: choose the project mode, split the sanctioned target, define claim milestones.
    // GovProjectsTeam / Admin edit; PIATeam / PIAHead view.
    [Area("HRMS")]
    [Authorize(Roles = "GovProjectsTeam,PIATeam,PIAHead,Admin")]
    public class GovProjectSetupController : Controller
    {
        private readonly AppdbContext _db;
        public GovProjectSetupController(AppdbContext db) { _db = db; }

        // Government = ProjectTypeId 3, plus its children State (4) and Central (5)
        private static readonly int[] GovTypes = { 3, 4, 5 };
        private bool CanEdit => User.IsInRole("GovProjectsTeam") || User.IsInRole("Admin");

        private static readonly string[] States =
        {
            "Andhra Pradesh","Arunachal Pradesh","Assam","Bihar","Chhattisgarh","Goa","Gujarat","Haryana","Himachal Pradesh",
            "Jharkhand","Karnataka","Kerala","Madhya Pradesh","Maharashtra","Manipur","Meghalaya","Mizoram","Nagaland","Odisha",
            "Punjab","Rajasthan","Sikkim","Tamil Nadu","Telangana","Tripura","Uttar Pradesh","Uttarakhand","West Bengal",
            "Andaman and Nicobar Islands","Chandigarh","Dadra and Nagar Haveli and Daman and Diu","Delhi","Jammu and Kashmir",
            "Ladakh","Lakshadweep","Puducherry"
        };

        // ---------------- list ----------------
        [HttpGet]
        public async Task<IActionResult> Index(string? scope)
        {
            scope = scope is "pending" or "ready" ? scope : "all";

            var projects = await _db.AdminProjects.AsNoTracking()
                .Where(p => GovTypes.Contains(p.ProjectTypeId) && p.IsActive)
                .OrderBy(p => p.ProjectName)
                .Select(p => new { p.ProjectId, p.ProjectName, p.ProjectTypeId, p.StartDate, p.EndDate, p.ProjectCost, p.TotalTarget })
                .ToListAsync();
            var ids = projects.Select(p => p.ProjectId).ToList();

            var setups = await _db.GovProjectSetups.AsNoTracking().Where(s => ids.Contains(s.ProjectId)).ToDictionaryAsync(s => s.ProjectId);
            var targets = await _db.GovProjectTargets.AsNoTracking().Where(t => ids.Contains(t.ProjectId))
                .GroupBy(t => t.ProjectId).Select(g => new { g.Key, Sum = g.Sum(x => x.Target) }).ToDictionaryAsync(x => x.Key, x => x.Sum);
            var miles = await _db.GovProjectMilestones.AsNoTracking().Where(m => ids.Contains(m.ProjectId))
                .GroupBy(m => m.ProjectId).Select(g => new { g.Key, Sum = g.Sum(x => x.Percent) }).ToDictionaryAsync(x => x.Key, x => x.Sum);

            var rows = projects.Select(p =>
            {
                setups.TryGetValue(p.ProjectId, out var s);
                return new GovProjectRowVM
                {
                    ProjectId = p.ProjectId, ProjectName = p.ProjectName,
                    TypeName = TypeLabel(p.ProjectTypeId),
                    StartDate = p.StartDate, EndDate = p.EndDate, ProjectCost = p.ProjectCost, TotalTarget = p.TotalTarget ?? 0,
                    Mode = s?.Mode, SetupStatus = s?.Status,
                    AllocatedTarget = targets.TryGetValue(p.ProjectId, out var a) ? a : 0,
                    MilestonePercent = miles.TryGetValue(p.ProjectId, out var m) ? m : 0
                };
            }).ToList();

            var vm = new GovProjectListVM
            {
                Scope = scope, CanEdit = CanEdit, Total = rows.Count,
                Ready = rows.Count(r => r.SetupStatus == "Ready"),
                Pending = rows.Count(r => r.SetupStatus != "Ready")
            };
            vm.Rows = scope == "ready" ? rows.Where(r => r.SetupStatus == "Ready").ToList()
                    : scope == "pending" ? rows.Where(r => r.SetupStatus != "Ready").ToList() : rows;
            return View(vm);
        }

        private static string TypeLabel(int id) => id switch { 4 => "Government - State", 5 => "Government - Central", _ => "Government" };

        // ---------------- setup form ----------------
        [HttpGet]
        public async Task<IActionResult> Setup(int projectId)
        {
            var vm = await BuildAsync(projectId);
            if (vm == null) return NotFound();
            var s = await _db.GovProjectSetups.AsNoTracking().FirstOrDefaultAsync(x => x.ProjectId == projectId);
            vm.Mode = s?.Mode; vm.Status = s?.Status;
            vm.Targets = await _db.GovProjectTargets.AsNoTracking().Where(t => t.ProjectId == projectId).OrderBy(t => t.Id)
                .Select(t => new GovTargetRowVM { JobRoleId = t.JobRoleId, State = t.State, Location = t.Location, Target = t.Target }).ToListAsync();
            vm.Milestones = await _db.GovProjectMilestones.AsNoTracking().Where(m => m.ProjectId == projectId).OrderBy(m => m.SortOrder).ThenBy(m => m.Id)
                .Select(m => new GovMilestoneRowVM { Name = m.Name, Percent = m.Percent, DueDate = m.DueDate }).ToListAsync();
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Setup(GovProjectSetupVM vm, string submitAction)
        {
            if (!CanEdit) return Forbid();
            var shell = await BuildAsync(vm.ProjectId);
            if (shell == null) return NotFound();

            var existing = await _db.GovProjectSetups.FirstOrDefaultAsync(x => x.ProjectId == vm.ProjectId);
            if (existing?.Status == "Ready")
            {
                TempData["WarningMessage"] = "This project is already marked ready. It can no longer be changed here.";
                return RedirectToAction(nameof(Index));
            }

            // drop empty rows
            vm.Targets = (vm.Targets ?? new()).Where(t => t.JobRoleId.HasValue || !string.IsNullOrWhiteSpace(t.State) || t.Target.HasValue || !string.IsNullOrWhiteSpace(t.Location)).ToList();
            vm.Milestones = (vm.Milestones ?? new()).Where(m => !string.IsNullOrWhiteSpace(m.Name) || m.Percent.HasValue || m.DueDate.HasValue).ToList();

            bool markReady = submitAction == "ready";
            var errors = new List<string>();

            if (vm.Mode is not ("AssessmentOnly" or "TrainingAndAssessment")) errors.Add("Select the project mode.");

            var validRoles = shell.JobRoles.Select(j => j.Value).ToHashSet();
            for (int i = 0; i < vm.Targets.Count; i++)
            {
                var t = vm.Targets[i]; int n = i + 1;
                if (!t.JobRoleId.HasValue || !validRoles.Contains(t.JobRoleId.Value.ToString())) errors.Add($"Target row {n}: select a job role.");
                if (string.IsNullOrWhiteSpace(t.State) || !States.Contains(t.State)) errors.Add($"Target row {n}: select a state.");
                if (!t.Target.HasValue || t.Target <= 0) errors.Add($"Target row {n}: enter a target above 0.");
                if (t.Location?.Length > 150) errors.Add($"Target row {n}: location is too long.");
            }
            var dupe = vm.Targets.Where(t => t.JobRoleId.HasValue && !string.IsNullOrWhiteSpace(t.State))
                .GroupBy(t => (t.JobRoleId, t.State, Loc: (t.Location ?? "").Trim().ToLower())).FirstOrDefault(g => g.Count() > 1);
            if (dupe != null) errors.Add("The same job role, state and location is entered more than once.");

            for (int i = 0; i < vm.Milestones.Count; i++)
            {
                var m = vm.Milestones[i]; int n = i + 1;
                if (string.IsNullOrWhiteSpace(m.Name) || m.Name.Length > 200) errors.Add($"Milestone {n}: enter a name (up to 200 characters).");
                if (!m.Percent.HasValue || m.Percent <= 0 || m.Percent > 100) errors.Add($"Milestone {n}: enter a percentage between 0.01 and 100.");
            }

            int allocated = vm.Targets.Sum(t => t.Target ?? 0);
            decimal pct = vm.Milestones.Sum(m => m.Percent ?? 0);
            if (pct > 100) errors.Add($"Milestone percentages add up to {pct:0.##}%. The total cannot exceed 100%.");
            if (allocated > shell.TotalTarget && shell.TotalTarget > 0) errors.Add($"Targets add up to {allocated:N0}, which is above the sanctioned target of {shell.TotalTarget:N0}.");

            if (markReady)
            {
                if (vm.Targets.Count == 0) errors.Add("Add at least one target row before marking the project ready.");
                if (shell.TotalTarget <= 0) errors.Add("The project has no sanctioned total target in PMS. Set it there first.");
                else if (allocated != shell.TotalTarget) errors.Add($"Targets add up to {allocated:N0}; they must equal the sanctioned target of {shell.TotalTarget:N0}.");
                if (vm.Milestones.Count == 0) errors.Add("Add at least one claim milestone before marking the project ready.");
                else if (pct != 100) errors.Add($"Milestone percentages add up to {pct:0.##}%; they must total exactly 100%.");
            }

            if (errors.Count > 0)
            {
                foreach (var e in errors) ModelState.AddModelError(string.Empty, e);
                vm.ProjectName = shell.ProjectName; vm.TypeName = shell.TypeName; vm.StartDate = shell.StartDate; vm.EndDate = shell.EndDate;
                vm.ProjectCost = shell.ProjectCost; vm.TotalTarget = shell.TotalTarget; vm.CanEdit = true; vm.Status = existing?.Status;
                vm.JobRoles = shell.JobRoles; vm.States = shell.States;
                return View(vm);
            }

            var user = User.Identity?.Name;
            await using var tx = await _db.Database.BeginTransactionAsync();
            if (existing == null)
            {
                existing = new GovProjectSetup { ProjectId = vm.ProjectId };
                _db.GovProjectSetups.Add(existing);
            }
            existing.Mode = vm.Mode!; existing.UpdatedOn = DateTime.UtcNow; existing.UpdatedBy = user;
            if (markReady) { existing.Status = "Ready"; existing.ReadyOn = DateTime.UtcNow; existing.ReadyBy = user; }

            _db.GovProjectTargets.RemoveRange(_db.GovProjectTargets.Where(t => t.ProjectId == vm.ProjectId));
            _db.GovProjectMilestones.RemoveRange(_db.GovProjectMilestones.Where(m => m.ProjectId == vm.ProjectId));
            foreach (var t in vm.Targets)
                _db.GovProjectTargets.Add(new GovProjectTarget { ProjectId = vm.ProjectId, JobRoleId = t.JobRoleId!.Value, State = t.State!, Location = t.Location?.Trim(), Target = t.Target!.Value });
            int order = 1;
            foreach (var m in vm.Milestones)
                _db.GovProjectMilestones.Add(new GovProjectMilestone { ProjectId = vm.ProjectId, Name = m.Name!.Trim(), Percent = m.Percent!.Value, DueDate = m.DueDate, SortOrder = order++ });

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            TempData["SuccessMessage"] = markReady
                ? $"{shell.ProjectName} is marked ready for TP onboarding."
                : "Setup saved as draft.";
            return RedirectToAction(nameof(Index));
        }

        // ---------------- helpers ----------------
        private async Task<GovProjectSetupVM?> BuildAsync(int projectId)
        {
            var p = await _db.AdminProjects.AsNoTracking()
                .Where(x => x.ProjectId == projectId && GovTypes.Contains(x.ProjectTypeId))
                .Select(x => new { x.ProjectId, x.ProjectName, x.ProjectTypeId, x.StartDate, x.EndDate, x.ProjectCost, x.TotalTarget })
                .FirstOrDefaultAsync();
            if (p == null) return null;

            return new GovProjectSetupVM
            {
                ProjectId = p.ProjectId, ProjectName = p.ProjectName, TypeName = TypeLabel(p.ProjectTypeId),
                StartDate = p.StartDate, EndDate = p.EndDate, ProjectCost = p.ProjectCost, TotalTarget = p.TotalTarget ?? 0,
                CanEdit = CanEdit,
                JobRoles = await _db.JobRoles.AsNoTracking().OrderBy(j => j.JobRoleTitle)
                    .Select(j => new SelectListItem { Value = j.Id.ToString(), Text = j.JobRoleTitle }).ToListAsync(),
                States = States.ToList()
            };
        }
    }
}
