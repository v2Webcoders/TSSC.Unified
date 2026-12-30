using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using QUIZAPP.Models;
using QUIZAPP.Services;   // EmailService
using TSSC.Unified.Models;      // BatchMonitoring, BatchMonitoringReport, new entities (and AppUser, if it lives here)
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    // Monitoring Team: optional screening on ANY batch (flagged or not), repeatable, checklist-based report.
    [Area("HRMS")]
    [Authorize(Roles = "MonitoringTeam")]
    public class BatchMonitoringController : Controller
    {
        private readonly AppdbContext _db;
        private readonly UserManager<AppUser> _userManager;
        private readonly IWebHostEnvironment _env;

        private readonly EmailService _email;

        public BatchMonitoringController(AppdbContext db, UserManager<AppUser> userManager, IWebHostEnvironment env, EmailService email)
        { _db = db; _userManager = userManager; _env = env; _email = email; }

        // Template file: copy EmailTemplates/MonitoringNotification.html next to your other mail templates and fix this path if needed.
        private string MailTemplate => Path.Combine(_env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot"), "EmailTemplates", "MonitoringNotification.html");

        // Who gets the mail: the Training Partner and the Monitoring Team member who acted (self).
        private async Task SendMonitoringMailAsync(Batch batch, DateTime when, string kind)
        {
            try
            {
                var to = new List<(string Email, string Name)>();

                // ADJUST: column name of the email field on TPRegistrations
                var tp = await _db.TPRegistrations.AsNoTracking().Where(t => t.Id == batch.TPId)
                    .Select(t => new { t.Email, Name = t.OrganizationName }).FirstOrDefaultAsync();
                if (tp != null) to.Add((tp.Email, tp.Name));


                var me = await _userManager.GetUserAsync(User);
                if (me != null) to.Add((me.Email, me.UserName));

                var centre = await _db.TrainingCenter.Where(c => c.Id == batch.TrainingCenterId).Select(c => c.TrainingCenterName).FirstOrDefaultAsync();
                var role = await _db.JobRoles.Where(j => j.Id == batch.JobRoleId).Select(j => j.JobRoleTitle).FirstOrDefaultAsync();

                await _email.NotifyMonitoringAsync(kind, batch.BatchId, when, centre ?? "-", role ?? "-", me?.UserName ?? "Monitoring Team", to, MailTemplate);
            }
            catch (Exception ex)
            {
                // the screening is already saved; never fail the action because of mail
                System.Diagnostics.Debug.WriteLine("Monitoring mail failed: " + ex.Message);
                TempData["WarningMessage"] = "Saved, but the notification email could not be sent.";
            }
        }

        private static bool Is(string? a, string b) => string.Equals(a?.Trim(), b, StringComparison.OrdinalIgnoreCase);

        // ---------------- list ----------------
        [HttpGet]
        public async Task<IActionResult> BatchList(string? scope)
        {
            scope = scope is "flagged" or "scheduled" or "none" ? scope : "all";

            var rows = await _db.Batches.AsNoTracking()
                .OrderByDescending(b => b.CreatedOn)
                .Select(b => new MonitoringBatchRowVM
                {
                    Id = b.Id,
                    BatchId = b.BatchId,
                    TemplateType = b.TemplateType,
                    Status = b.Status,
                    CreatedOn = b.CreatedOn,
                    StartDate = b.StartDate,
                    EndDate = b.EndDate,
                    CandidateCount = _db.BatchCandidates.Count(c => c.BatchRecordId == b.Id),

                    ProjectName = _db.AdminProjects.Where(p => p.ProjectId == b.ProjectId).Select(p => p.ProjectName).FirstOrDefault(),
                    SchemeName = _db.Scheme.Where(s => s.SchemeId == b.SchemeId).Select(s => s.SchemeName).FirstOrDefault(),
                    CenterName = _db.TrainingCenter.Where(c => c.Id == b.TrainingCenterId).Select(c => c.TrainingCenterName).FirstOrDefault(),
                    JobRoleName = _db.JobRoles.Where(j => j.Id == b.JobRoleId).Select(j => j.JobRoleTitle).FirstOrDefault(),
                    TrainerName = _db.TrainerRegistration.Where(t => t.Id == b.TrainerRegistrationId).Select(t => t.CandidateName).FirstOrDefault(),

                    MonitoringId = _db.BatchMonitorings.Where(m => m.BatchId == b.Id)
                        .OrderByDescending(m => m.CreatedOn).ThenByDescending(m => m.Id).Select(m => (int?)m.Id).FirstOrDefault(),
                    MonitoringDateTime = _db.BatchMonitorings.Where(m => m.BatchId == b.Id)
                        .OrderByDescending(m => m.CreatedOn).ThenByDescending(m => m.Id).Select(m => (DateTime?)m.MonitoringDateTime).FirstOrDefault(),
                    MonitoringStatus = _db.BatchMonitorings.Where(m => m.BatchId == b.Id)
                        .OrderByDescending(m => m.CreatedOn).ThenByDescending(m => m.Id).Select(m => m.Status).FirstOrDefault(),
                    ScreeningCount = _db.BatchMonitorings.Count(m => m.BatchId == b.Id && m.Status != "Cancelled"),
                    CompletedCount = _db.BatchMonitorings.Count(m => m.BatchId == b.Id && m.Status == "Completed"),
                    LatestOutcome = _db.BatchInspectionReports.Where(r => r.BatchMonitoring.BatchId == b.Id)
                        .OrderByDescending(r => r.SubmittedOn).Select(r => r.FinalStatus).FirstOrDefault(),

                    FlagId = _db.BatchMonitoringFlags.Where(f => f.BatchId == b.Id && (f.Status == "Open" || f.Status == "Scheduled"))
                        .Select(f => (int?)f.Id).FirstOrDefault(),
                    FlagReason = _db.BatchMonitoringFlags.Where(f => f.BatchId == b.Id && (f.Status == "Open" || f.Status == "Scheduled"))
                        .Select(f => f.Reason).FirstOrDefault(),
                    FlagStatus = _db.BatchMonitoringFlags.Where(f => f.BatchId == b.Id && (f.Status == "Open" || f.Status == "Scheduled"))
                        .Select(f => f.Status).FirstOrDefault()
                }).ToListAsync();

            var vm = new MonitoringListVM
            {
                Scope = scope,
                TotalBatches = rows.Count,
                FlaggedCount = rows.Count(r => r.IsFlagged),
                ScheduledCount = rows.Count(r => r.IsScheduled),
                NotMonitoredCount = rows.Count(r => r.ScreeningCount == 0),
                ReportsCount = rows.Sum(r => r.CompletedCount)
            };
            IEnumerable<MonitoringBatchRowVM> list = rows;
            if (scope == "flagged") list = rows.Where(r => r.IsFlagged);
            else if (scope == "scheduled") list = rows.Where(r => r.IsScheduled);
            else if (scope == "none") list = rows.Where(r => r.ScreeningCount == 0);
            vm.Rows = list.OrderByDescending(r => r.IsFlagged).ThenByDescending(r => r.CreatedOn).ToList();
            return View(vm);
        }

        // ---------------- flag a batch ----------------
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Flag(int batchId, string? reason, string? returnScope)
        {
            reason = reason?.Trim();
            if (string.IsNullOrEmpty(reason) || reason.Length > 500)
            {
                TempData["ErrorMessage"] = "Enter the reason for flagging (up to 500 characters).";
                return RedirectToAction(nameof(BatchList), new { scope = returnScope });
            }
            if (!await _db.Batches.AnyAsync(b => b.Id == batchId)) return NotFound();
            if (await _db.BatchMonitoringFlags.AnyAsync(f => f.BatchId == batchId && (f.Status == "Open" || f.Status == "Scheduled")))
            {
                TempData["WarningMessage"] = "This batch is already flagged.";
                return RedirectToAction(nameof(BatchList), new { scope = returnScope });
            }
            _db.BatchMonitoringFlags.Add(new BatchMonitoringFlag
            {
                BatchId = batchId,
                Reason = reason,
                Status = "Open",
                FlaggedByUserId = _userManager.GetUserId(User)
            });
            await _db.SaveChangesAsync();
            TempData["SuccessMessage"] = "Batch flagged for monitoring.";
            return RedirectToAction(nameof(BatchList), new { scope = returnScope });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DismissFlag(int flagId, string? note, string? returnScope)
        {
            note = note?.Trim();
            if (string.IsNullOrEmpty(note) || note.Length > 500)
            {
                TempData["ErrorMessage"] = "Enter a note explaining why the flag is dismissed (up to 500 characters).";
                return RedirectToAction(nameof(BatchList), new { scope = returnScope });
            }
            var f = await _db.BatchMonitoringFlags.FirstOrDefaultAsync(x => x.Id == flagId);
            if (f == null) return NotFound();
            if (f.Status is not ("Open" or "Scheduled"))
            {
                TempData["WarningMessage"] = "This flag is already closed.";
                return RedirectToAction(nameof(BatchList), new { scope = returnScope });
            }
            f.Status = "Dismissed"; f.ClosedOn = DateTime.UtcNow; f.ClosedByUserId = _userManager.GetUserId(User); f.ClosingNote = note;
            await _db.SaveChangesAsync();
            TempData["SuccessMessage"] = "Flag dismissed.";
            return RedirectToAction(nameof(BatchList), new { scope = returnScope });
        }

        // ---------------- schedule / reschedule ----------------
        [HttpGet]
        public async Task<IActionResult> ScheduleScreening(int batchId, int? monitoringId)
        {
            var batch = await _db.Batches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == batchId);
            if (batch == null) return NotFound();

            var vm = new MonitoringScheduleVM { BatchId = batch.Id, BatchNumber = batch.BatchId };
            vm.FlagReason = await _db.BatchMonitoringFlags.Where(f => f.BatchId == batchId && (f.Status == "Open" || f.Status == "Scheduled"))
                .Select(f => f.Reason).FirstOrDefaultAsync();

            var open = await _db.BatchMonitorings.AsNoTracking().Where(m => m.BatchId == batchId && m.Status == "Scheduled").FirstOrDefaultAsync();
            if (monitoringId.HasValue)
            {
                var m = await _db.BatchMonitorings.AsNoTracking().FirstOrDefaultAsync(x => x.Id == monitoringId && x.BatchId == batchId);
                if (m == null) return NotFound();
                if (m.Status != "Scheduled") { TempData["ErrorMessage"] = "Only a scheduled screening can be changed."; return RedirectToAction(nameof(BatchList)); }
                vm.MonitoringId = m.Id; vm.MonitoringDateTime = m.MonitoringDateTime;
            }
            else if (open != null)
            {   // one scheduled screening at a time: edit it instead
                return RedirectToAction(nameof(ScheduleScreening), new { batchId, monitoringId = open.Id });
            }
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ScheduleScreening(MonitoringScheduleVM vm)
        {
            var batch = await _db.Batches.FirstOrDefaultAsync(x => x.Id == vm.BatchId);
            if (batch == null) return NotFound();
            vm.BatchNumber = batch.BatchId;
            vm.FlagReason = await _db.BatchMonitoringFlags.Where(f => f.BatchId == vm.BatchId && (f.Status == "Open" || f.Status == "Scheduled"))
                .Select(f => f.Reason).FirstOrDefaultAsync();

            if (vm.MonitoringDateTime.HasValue && vm.MonitoringDateTime.Value < DateTime.Now)
                ModelState.AddModelError(nameof(vm.MonitoringDateTime), "The monitoring date and time cannot be in the past.");
            if (!ModelState.IsValid) return View(vm);

            var when = vm.MonitoringDateTime!.Value;
            BatchMonitoring m;
            if (vm.MonitoringId.HasValue)
            {
                m = (await _db.BatchMonitorings.FirstOrDefaultAsync(x => x.Id == vm.MonitoringId && x.BatchId == vm.BatchId))!;
                if (m == null) return NotFound();
                if (m.Status != "Scheduled") { TempData["ErrorMessage"] = "Only a scheduled screening can be changed."; return RedirectToAction(nameof(BatchList)); }
                m.MonitoringDateTime = when; m.UpdatedOn = DateTime.UtcNow;
            }
            else
            {
                if (await _db.BatchMonitorings.AnyAsync(x => x.BatchId == vm.BatchId && x.Status == "Scheduled"))
                {
                    TempData["WarningMessage"] = "A screening is already scheduled for this batch. Edit it instead.";
                    return RedirectToAction(nameof(BatchList));
                }
                m = new BatchMonitoring { BatchId = vm.BatchId, MonitoringDateTime = when, Status = "Scheduled", CreatedOn = DateTime.UtcNow };
                _db.BatchMonitorings.Add(m);
            }
            await _db.SaveChangesAsync();

            // an open flag is now being dealt with
            var flag = await _db.BatchMonitoringFlags.FirstOrDefaultAsync(f => f.BatchId == vm.BatchId && f.Status == "Open");
            if (flag != null) { flag.Status = "Scheduled"; flag.BatchMonitoringId = m.Id; await _db.SaveChangesAsync(); }

            await SendMonitoringMailAsync(batch, when, vm.MonitoringId.HasValue ? "Rescheduled" : "Scheduled");

            TempData["SuccessMessage"] = vm.MonitoringId.HasValue
                ? $"Screening updated for batch {batch.BatchId}." : $"Screening scheduled for batch {batch.BatchId}.";
            return RedirectToAction(nameof(BatchList));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelScreening(int monitoringId)
        {
            var m = await _db.BatchMonitorings.Include(x => x.Batch).FirstOrDefaultAsync(x => x.Id == monitoringId);
            if (m == null) return NotFound();
            if (m.Status != "Scheduled") { TempData["WarningMessage"] = "Only a scheduled screening can be cancelled."; return RedirectToAction(nameof(BatchList)); }
            m.Status = "Cancelled"; m.UpdatedOn = DateTime.UtcNow;
            var flag = await _db.BatchMonitoringFlags.FirstOrDefaultAsync(f => f.BatchMonitoringId == monitoringId && f.Status == "Scheduled");
            if (flag != null) { flag.Status = "Open"; flag.BatchMonitoringId = null; }
            await _db.SaveChangesAsync();
            await SendMonitoringMailAsync(m.Batch, m.MonitoringDateTime, "Cancelled");
            TempData["SuccessMessage"] = "Screening cancelled.";
            return RedirectToAction(nameof(BatchList));
        }

        // ---------------- inspection report (official checklist) ----------------
        [HttpGet]
        public async Task<IActionResult> SubmitInspection(int monitoringId)
        {
            var m = await _db.BatchMonitorings.AsNoTracking().Include(x => x.Batch).FirstOrDefaultAsync(x => x.Id == monitoringId);
            if (m == null) return NotFound();
            if (m.Status != "Scheduled") { TempData["ErrorMessage"] = "A report can only be submitted for a scheduled screening."; return RedirectToAction(nameof(BatchList)); }
            if (await _db.BatchInspectionReports.AnyAsync(r => r.BatchMonitoringId == monitoringId))
            { TempData["WarningMessage"] = "A report has already been submitted for this screening."; return RedirectToAction(nameof(BatchList)); }

            var user = await _userManager.GetUserAsync(User);
            var vm = new InspectionReportVM
            {
                BatchMonitoringId = m.Id,
                BatchId = m.BatchId,
                BatchNumber = m.Batch.BatchId,
                MonitoringDateTime = m.MonitoringDateTime,
                TotalTrainees = await _db.BatchCandidates.CountAsync(c => c.BatchRecordId == m.BatchId),
                InspectedBy = user?.Name ?? user?.UserName,
                InspectionDate = DateTime.Today
            };
            vm.CentreName = await _db.TrainingCenter.Where(c => c.Id == m.Batch.TrainingCenterId).Select(c => c.TrainingCenterName).FirstOrDefaultAsync();
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        [RequestSizeLimit(25 * 1024 * 1024)]
        public async Task<IActionResult> SubmitInspection(InspectionReportVM vm)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Unauthorized();

            var m = await _db.BatchMonitorings.Include(x => x.Batch).FirstOrDefaultAsync(x => x.Id == vm.BatchMonitoringId);
            if (m == null) return NotFound();
            if (m.Status != "Scheduled") { TempData["ErrorMessage"] = "A report can only be submitted for a scheduled screening."; return RedirectToAction(nameof(BatchList)); }
            if (await _db.BatchInspectionReports.AnyAsync(r => r.BatchMonitoringId == vm.BatchMonitoringId))
            { TempData["WarningMessage"] = "A report has already been submitted for this screening."; return RedirectToAction(nameof(BatchList)); }

            vm.BatchId = m.BatchId; vm.BatchNumber = m.Batch.BatchId; vm.MonitoringDateTime = m.MonitoringDateTime;
            vm.CentreName = await _db.TrainingCenter.Where(c => c.Id == m.Batch.TrainingCenterId).Select(c => c.TrainingCenterName).FirstOrDefaultAsync();

            if (vm.MonitoringPhotos is { Length: > 0 })
            {
                var ext = Path.GetExtension(vm.MonitoringPhotos.FileName).ToLowerInvariant();
                if (ext is not (".jpg" or ".jpeg" or ".png")) ModelState.AddModelError(nameof(vm.MonitoringPhotos), "Photos must be JPG, JPEG or PNG.");
                if (vm.MonitoringPhotos.Length > 5 * 1024 * 1024) ModelState.AddModelError(nameof(vm.MonitoringPhotos), "The photo must be 5 MB or smaller.");
            }
            if (vm.SupportingDocument is { Length: > 0 })
            {
                var ext = Path.GetExtension(vm.SupportingDocument.FileName).ToLowerInvariant();
                if (ext != ".pdf") ModelState.AddModelError(nameof(vm.SupportingDocument), "The supporting document must be a PDF.");
                if (vm.SupportingDocument.Length > 5 * 1024 * 1024) ModelState.AddModelError(nameof(vm.SupportingDocument), "The document must be 5 MB or smaller.");
            }
            if (!ModelState.IsValid) return View(vm);

            var web = _env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot");
            var folder = Path.Combine(web, "uploads", "monitoring-reports", m.BatchId.ToString());
            Directory.CreateDirectory(folder);

            async Task<string?> SaveAsync(IFormFile? file, string prefix)
            {
                if (file == null || file.Length == 0) return null;
                var name = $"{prefix}_{Guid.NewGuid():N}{Path.GetExtension(file.FileName).ToLowerInvariant()}";
                await using var s = new FileStream(Path.Combine(folder, name), FileMode.CreateNew);
                await file.CopyToAsync(s);
                return $"/uploads/monitoring-reports/{m.BatchId}/{name}";
            }

            string? photo = null, doc = null;
            await using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                photo = await SaveAsync(vm.MonitoringPhotos, "photo");
                doc = await SaveAsync(vm.SupportingDocument, "document");

                _db.BatchInspectionReports.Add(new BatchInspectionReport
                {
                    BatchMonitoringId = m.Id,
                    SubmittedByUserId = user.Id,
                    SubmittedOn = DateTime.UtcNow,
                    CentreId = vm.CentreId!.Trim(),
                    State = vm.State!.Trim(),
                    SpocName = vm.SpocName!.Trim(),
                    ContactNumber = vm.ContactNumber!.Trim(),
                    TotalTrainees = vm.TotalTrainees,
                    PresentCount = vm.PresentCount,
                    AbsentCount = vm.AbsentCount,
                    DropOutCount = vm.DropOutCount,
                    TrainerNameVerified = vm.TrainerNameVerified!.Value,
                    TrainerNameVerifiedRemarks = vm.TrainerNameVerifiedRemarks?.Trim(),
                    TrainerDetailsAvailable = vm.TrainerDetailsAvailable!.Value,
                    TrainerDetailsAvailableRemarks = vm.TrainerDetailsAvailableRemarks?.Trim(),
                    TrainerAssignedToBatch = vm.TrainerAssignedToBatch!.Value,
                    TrainerAssignedToBatchRemarks = vm.TrainerAssignedToBatchRemarks?.Trim(),
                    QaTrainerDone = vm.QaTrainerDone!.Value,
                    QaTrainerDoneRemarks = vm.QaTrainerDoneRemarks?.Trim(),
                    QaTraineeDone = vm.QaTraineeDone!.Value,
                    QaTraineeDoneRemarks = vm.QaTraineeDoneRemarks?.Trim(),
                    SupportingDocsStatus = vm.SupportingDocsStatus!,
                    SupportingDocsStatusRemarks = vm.SupportingDocsStatusRemarks?.Trim(),
                    VideoRecordsStatus = vm.VideoRecordsStatus!,
                    VideoRecordsStatusRemarks = vm.VideoRecordsStatusRemarks?.Trim(),
                    FinalStatus = vm.FinalStatus!,
                    Observations = vm.Observations!.Trim(),
                    InspectedBy = vm.InspectedBy!.Trim(),
                    InspectionDate = vm.InspectionDate!.Value.Date,
                    MonitoringPhotosPath = photo,
                    SupportingDocumentPath = doc
                });
                m.Status = "Completed"; m.UpdatedOn = DateTime.UtcNow;

                // close the flag that this screening was dealing with
                var flags = await _db.BatchMonitoringFlags
                    .Where(f => f.BatchId == m.BatchId && (f.Status == "Open" || f.Status == "Scheduled")).ToListAsync();
                foreach (var f in flags)
                { f.Status = "Resolved"; f.BatchMonitoringId = m.Id; f.ClosedOn = DateTime.UtcNow; f.ClosedByUserId = user.Id; f.ClosingNote = "Screening completed."; }
                await _db.SaveChangesAsync();

                // a follow-up is needed: raise a new flag so the batch stays on the radar
                if (vm.FinalStatus == "RequiresFollowUp")
                {
                    var reason = "Follow-up required after inspection: " + vm.Observations!.Trim();
                    _db.BatchMonitoringFlags.Add(new BatchMonitoringFlag
                    {
                        BatchId = m.BatchId,
                        Reason = reason.Length > 500 ? reason[..497] + "..." : reason,
                        Status = "Open",
                        FlaggedByUserId = user.Id
                    });
                    await _db.SaveChangesAsync();
                }
                await tx.CommitAsync();
            }
            catch
            {
                await tx.RollbackAsync();
                foreach (var p in new[] { photo, doc })
                {
                    if (string.IsNullOrWhiteSpace(p)) continue;
                    var full = Path.Combine(web, p.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                    if (System.IO.File.Exists(full)) System.IO.File.Delete(full);
                }
                throw;
            }

            TempData["SuccessMessage"] = vm.FinalStatus == "RequiresFollowUp"
                ? $"Report submitted for batch {m.Batch.BatchId}. The batch has been flagged for follow-up."
                : $"Report submitted for batch {m.Batch.BatchId}.";
            return RedirectToAction(nameof(BatchList));
        }

        // ---------------- view report (new checklist or an earlier-format report) ----------------
        [HttpGet]
        public async Task<IActionResult> ViewReport(int monitoringId)
        {
            var insp = await _db.BatchInspectionReports.AsNoTracking()
                .Include(r => r.BatchMonitoring).ThenInclude(m => m.Batch)
                .FirstOrDefaultAsync(r => r.BatchMonitoringId == monitoringId);
            if (insp != null)
            {
                var u = await _userManager.FindByIdAsync(insp.SubmittedByUserId);
                ViewBag.SubmittedByName = u?.UserName;
                ViewBag.CentreName = await _db.TrainingCenter.Where(x => x.Id == insp.BatchMonitoring.Batch.TrainingCenterId).Select(x => x.TrainingCenterName).FirstOrDefaultAsync();
                return View("ViewInspection", insp);
            }

            var legacy = await _db.BatchMonitoringReports.AsNoTracking()
                .Include(r => r.BatchMonitoring).ThenInclude(m => m.Batch)
                .FirstOrDefaultAsync(r => r.BatchMonitoringId == monitoringId);
            if (legacy == null) return NotFound("Monitoring report not found.");
            return View("ViewLegacyReport", legacy);
        }

        // ---------------- history of one batch ----------------
        [HttpGet]
        public async Task<IActionResult> History(int batchId)
        {
            var batch = await _db.Batches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == batchId);
            if (batch == null) return NotFound();

            var vm = new BatchMonitoringHistoryVM { BatchId = batch.Id, BatchNumber = batch.BatchId, TemplateType = batch.TemplateType };
            vm.Screenings = await _db.BatchMonitorings.AsNoTracking().Where(m => m.BatchId == batchId)
                .OrderByDescending(m => m.CreatedOn).ThenByDescending(m => m.Id)
                .Select(m => new ScreeningHistoryRowVM
                {
                    MonitoringId = m.Id,
                    MonitoringDateTime = m.MonitoringDateTime,
                    Status = m.Status,
                    CreatedOn = m.CreatedOn,
                    FinalStatus = _db.BatchInspectionReports.Where(r => r.BatchMonitoringId == m.Id).Select(r => r.FinalStatus).FirstOrDefault(),
                    HasReport = _db.BatchInspectionReports.Any(r => r.BatchMonitoringId == m.Id) || _db.BatchMonitoringReports.Any(r => r.BatchMonitoringId == m.Id)
                }).ToListAsync();
            vm.Flags = await _db.BatchMonitoringFlags.AsNoTracking().Where(f => f.BatchId == batchId)
                .OrderByDescending(f => f.FlaggedOn)
                .Select(f => new FlagHistoryRowVM { Id = f.Id, Reason = f.Reason, Status = f.Status, FlaggedOn = f.FlaggedOn, ClosedOn = f.ClosedOn, ClosingNote = f.ClosingNote })
                .ToListAsync();
            return View(vm);
        }
    }
}