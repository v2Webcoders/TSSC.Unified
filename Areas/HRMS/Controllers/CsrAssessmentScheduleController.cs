using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using QUIZAPP.Models;
using QUIZAPP.Services;
using System.Globalization;
using System.Security.Claims;
using TSSC.Unified.Models;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    // Assessment Team: request + schedule a CSR batch assessment in one action.
    [Area("HRMS")]
    [Authorize(Roles = "AssessmentTeam")]
    public class CsrAssessmentScheduleController : Controller
    {
        private readonly AppdbContext _db;
        private readonly EmailService _emailService;
        private readonly UserManager<AppUser> _userManager;
        private readonly IWebHostEnvironment _env;
        private readonly IConfiguration _config;

        public CsrAssessmentScheduleController(AppdbContext db, EmailService emailService,
            UserManager<AppUser> userManager, IWebHostEnvironment env, IConfiguration config)
        {
            _db = db; _emailService = emailService; _userManager = userManager; _env = env; _config = config;
        }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        // Agency email = the email of the agency's login (AssessmentAgency.UserId -> AspNetUsers).
        private async Task<List<AgencyOptionVM>> GetAgenciesAsync()
        {
            var rows = await (from a in _db.AssessmentAgency.AsNoTracking()
                              join u in _userManager.Users.AsNoTracking() on a.UserId equals u.Id into uj
                              from u in uj.DefaultIfEmpty()
                              orderby a.AgencyName
                              select new AgencyOptionVM { Id = a.Id, Name = a.AgencyName, Email = u != null ? u.Email : null, IsActive = a.IsActive })
                             .ToListAsync();
            return rows;
        }

        // CSR: training completed.  Paid: Philomena has requested the assessment.
        private static bool IsSchedulable(Batch b) => AssessmentRules.IsReady(b);

        // ---------------- queue ----------------
        [HttpGet]
        public async Task<IActionResult> Index(string? scope)
        {
            scope = scope is "scheduled" or "all" ? scope : "ready";
            var agencies = (await GetAgenciesAsync()).ToDictionary(a => a.Id, a => a.Name);

            var rows = await (from b in _db.Batches.AsNoTracking().Where(AssessmentRules.Ready)
                              join t in _db.TPRegistrations on b.TPId equals t.Id into tj
                              from t in tj.DefaultIfEmpty()
                              join p in _db.AdminProjects on b.ProjectId equals p.ProjectId into pj
                              from p in pj.DefaultIfEmpty()
                              orderby b.TrainingCompletedOn descending, b.StartDate descending
                              select new
                              {
                                  b.Id, b.BatchId, b.StartDate, b.EndDate, b.TrainingCompletedOn,
                                  b.AssessmentAgencyRefId, b.AssessmentScheduledDate, b.TemplateType, b.AssessmentRoute,
                                  Tp = t != null ? t.OrganizationName : null,
                                  Project = p != null ? p.ProjectName : null,
                                  Eligible = _db.BatchCandidates.Count(x => x.BatchRecordId == b.Id && x.Status == "Enrolled")
                              }).ToListAsync();

            var items = rows.Select(r => new AssessmentQueueItemVM
            {
                BatchRecordId = r.Id, BatchCode = r.BatchId, ProjectName = r.Project, TpName = r.Tp,
                StartDate = r.StartDate, EndDate = r.EndDate, TrainingCompletedOn = r.TrainingCompletedOn,
                EligibleCandidates = r.Eligible,
                AgencyName = r.AssessmentAgencyRefId.HasValue && agencies.TryGetValue(r.AssessmentAgencyRefId.Value, out var n) ? n : null,
                ScheduledDate = r.AssessmentScheduledDate,
                TemplateType = r.TemplateType, Route = r.AssessmentRoute
            });

            items = scope switch
            {
                "scheduled" => items.Where(i => i.IsScheduled),
                "all" => items,
                _ => items.Where(i => !i.IsScheduled && i.TrainingCompletedOn.HasValue)   // ready
            };
            return View(new AssessmentQueueVM { Scope = scope, Items = items.ToList() });
        }

        // ---------------- schedule form ----------------
        private async Task<AssessmentScheduleVM?> BuildAsync(int id, AssessmentScheduleVM? posted = null)
        {
            var b = await _db.Batches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (b == null || !IsSchedulable(b)) return null;

            var agencies = await GetAgenciesAsync();
            var vm = posted ?? new AssessmentScheduleVM();
            vm.BatchRecordId = b.Id;
            vm.BatchCode = b.BatchId;
            vm.StartDate = b.StartDate;
            vm.EndDate = b.EndDate;
            vm.TrainingCompletedOn = b.TrainingCompletedOn;
            vm.IsRescheduling = b.AssessmentScheduledDate.HasValue;
            vm.Agencies = agencies;
            vm.ProjectName = await _db.AdminProjects.Where(p => p.ProjectId == b.ProjectId).Select(p => p.ProjectName).FirstOrDefaultAsync();
            vm.TpName = await _db.TPRegistrations.Where(t => t.Id == b.TPId).Select(t => t.OrganizationName).FirstOrDefaultAsync();
            vm.CenterName = await _db.TrainingCenter.Where(c => c.Id == b.TrainingCenterId).Select(c => c.TrainingCenterName).FirstOrDefaultAsync();
            vm.JobRoleName = await _db.JobRoles.Where(j => j.Id == b.JobRoleId).Select(j => j.JobRoleTitle).FirstOrDefaultAsync();

            vm.Candidates = await _db.BatchCandidates.AsNoTracking()
                .Where(x => x.BatchRecordId == id).OrderBy(x => x.SourceCandidateId)
                .Select(x => new AssessmentCandidateRowVM
                {
                    SourceCandidateId = x.SourceCandidateId ?? "",
                    CandidateName = x.Candidate!.CandidateName,
                    Mobile = x.Candidate.MobileNumber,
                    Status = x.Status
                }).ToListAsync();

            var names = agencies.ToDictionary(a => a.Id, a => a.Name);
            vm.History = (await _db.BatchAssessmentSchedules.AsNoTracking()
                .Where(h => h.BatchRecordId == id).OrderByDescending(h => h.ScheduledOn).ToListAsync())
                .Select(h => new AssessmentHistoryRowVM
                {
                    AgencyName = names.TryGetValue(h.AssessmentAgencyRefId, out var n) ? n : null,
                    AssessmentDate = h.AssessmentDate, StartTime = h.StartTime, Mode = h.Mode,
                    Remarks = h.Remarks, ScheduledOn = h.ScheduledOn
                }).ToList();

            if (posted == null && b.AssessmentScheduledDate.HasValue)   // prefill when rescheduling
            {
                vm.AgencyId = b.AssessmentAgencyRefId;
                vm.AssessmentDate = b.AssessmentScheduledDate;
                vm.StartTime = b.AssessmentStartTime?.ToString(@"hh\:mm");
                vm.Mode = b.AssessmentMode ?? "Offline";
            }
            return vm;
        }

        [HttpGet]
        public async Task<IActionResult> Schedule(int id)
        {
            var vm = await BuildAsync(id);
            return vm == null ? NotFound() : View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Schedule(int id, AssessmentScheduleVM input)
        {
            var batch = await _db.Batches.FirstOrDefaultAsync(x => x.Id == id);
            if (batch == null || !IsSchedulable(batch)) return NotFound();

            var agencies = await GetAgenciesAsync();
            var agency = agencies.FirstOrDefault(a => a.Id == input.AgencyId && a.IsActive);
            if (input.AgencyId.HasValue && agency == null)
                ModelState.AddModelError(nameof(input.AgencyId), "Select a valid assessment agency.");

            if (input.AssessmentDate.HasValue)
            {
                if (input.AssessmentDate.Value.Date < DateTime.Today)
                    ModelState.AddModelError(nameof(input.AssessmentDate), "The assessment date cannot be in the past.");
                else if (input.AssessmentDate.Value.Date < batch.StartDate.Date)
                    ModelState.AddModelError(nameof(input.AssessmentDate), "The assessment date cannot be before the batch start date.");
            }

            TimeSpan? time = null;
            if (!string.IsNullOrWhiteSpace(input.StartTime))
            {
                if (TimeSpan.TryParseExact(input.StartTime.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out var t)) time = t;
                else ModelState.AddModelError(nameof(input.StartTime), "Enter the time as HH:mm.");
            }
            if (input.Mode is not ("Online" or "Offline"))
                ModelState.AddModelError(nameof(input.Mode), "Select Online or Offline.");

            var eligible = await _db.BatchCandidates.CountAsync(x => x.BatchRecordId == id && x.Status == "Enrolled");
            if (eligible == 0)
                ModelState.AddModelError(string.Empty, "This batch has no eligible candidates (enrolled and approved).");

            if (!ModelState.IsValid)
            {
                var vm = await BuildAsync(id, input);
                return View(vm);
            }

            var now = DateTime.UtcNow;
            var wasScheduled = batch.AssessmentScheduledDate.HasValue;

            await using (var tx = await _db.Database.BeginTransactionAsync())
            {
                batch.AssessmentAgencyRefId = agency!.Id;
                batch.AssessmentScheduledDate = input.AssessmentDate!.Value.Date;
                batch.AssessmentStartTime = time;
                batch.AssessmentMode = input.Mode;
                batch.AssessmentScheduleRemarks = string.IsNullOrWhiteSpace(input.Remarks) ? null : input.Remarks.Trim();
                batch.AssessmentScheduledByUserId = UserId;
                batch.AssessmentScheduledOn = now;
                batch.UpdatedOn = now;

                _db.BatchAssessmentSchedules.Add(new BatchAssessmentSchedule
                {
                    BatchRecordId = id,
                    AssessmentAgencyRefId = agency.Id,
                    AssessmentDate = input.AssessmentDate.Value.Date,
                    StartTime = time,
                    Mode = input.Mode!,
                    Remarks = batch.AssessmentScheduleRemarks,
                    EligibleCandidates = eligible,
                    ScheduledByUserId = UserId,
                    ScheduledOn = now
                });
                await _db.SaveChangesAsync();
                await tx.CommitAsync();
            }

            // ---- emails (a failure never undoes the schedule) ----
            var me = await _userManager.GetUserAsync(User);
            var projectName = await _db.AdminProjects.Where(p => p.ProjectId == batch.ProjectId).Select(p => p.ProjectName).FirstOrDefaultAsync();
            var tpName = await _db.TPRegistrations.Where(t => t.Id == batch.TPId).Select(t => t.OrganizationName).FirstOrDefaultAsync();
            var center = await _db.TrainingCenter.Where(c => c.Id == batch.TrainingCenterId).Select(c => c.TrainingCenterName).FirstOrDefaultAsync();
            var jobRole = await _db.JobRoles.Where(j => j.Id == batch.JobRoleId).Select(j => j.JobRoleTitle).FirstOrDefaultAsync();

            Dictionary<string, string> Replacements(string name) => new()
            {
                ["Name"] = name,
                ["Action"] = wasScheduled ? "rescheduled" : "scheduled",
                ["BatchId"] = batch.BatchId,
                ["ProjectName"] = projectName ?? "-",
                ["TPName"] = tpName ?? "-",
                ["CenterName"] = center ?? "-",
                ["JobRole"] = jobRole ?? "-",
                ["AgencyName"] = agency.Name,
                ["AssessmentDate"] = input.AssessmentDate.Value.ToString("dd MMM yyyy"),
                ["StartTime"] = time.HasValue ? DateTime.Today.Add(time.Value).ToString("hh:mm tt") : "To be confirmed",
                ["Mode"] = input.Mode!,
                ["CandidateCount"] = eligible.ToString(),
                ["Remarks"] = batch.AssessmentScheduleRemarks ?? "-",
                ["ScheduledBy"] = me?.UserName ?? "Assessment Team",
                ["BaseUrl"] = _config["AbsPath"] ?? "https://erp.tsscindia.com/"
            };

            var template = Path.Combine(_env.WebRootPath, "EmailTemplates", "AssessmentScheduled.html");
            var subject = $"Assessment {(wasScheduled ? "Rescheduled" : "Scheduled")} - Batch {batch.BatchId}";
            var sent = new List<string>(); var failed = new List<string>();

            async Task Send(string? to, string label, string name)
            {
                if (string.IsNullOrWhiteSpace(to)) { failed.Add(label + " (no email address)"); return; }
                try { await _emailService.SendEmailAsync(to, subject, template, Replacements(name)); sent.Add(label); }
                catch { failed.Add(label); }
            }
            await Send(agency.Email, "agency", agency.Name);
            await Send(me?.Email, "you", me?.UserName ?? "Assessment Team");

            TempData["SuccessMessage"] =
                $"Assessment {(wasScheduled ? "rescheduled" : "scheduled")} for batch {batch.BatchId}. " +
                (sent.Count > 0 ? $"Email sent to: {string.Join(", ", sent)}. " : "") +
                (failed.Count > 0 ? $"Email could not be sent to: {string.Join(", ", failed)}." : "");
            return RedirectToAction(nameof(Index), new { scope = "scheduled" });
        }
    }
}
