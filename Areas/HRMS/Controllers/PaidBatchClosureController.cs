using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using System.Data;
using System.Security.Claims;
using TSSC.Unified.Models;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    // Paid stage 06 - Philomena reviews a Paid batch (both SIDH and Portal routes) and closes it:
    // achievements vs enrolled, collections / costs / refunds, net revenue, closing remarks.
    [Area("HRMS")]
    [Authorize(Roles = "PaidProgramsTeam")]
    public class PaidBatchClosureController : Controller
    {
        private readonly AppdbContext _db;
        public PaidBatchClosureController(AppdbContext db) { _db = db; }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        // Paid, assessment requested, payment verified, results stage complete:
        //   SIDH   -> SIDH upload confirmed
        //   Portal -> at least one certificate issued
        private IQueryable<Batch> ClosableOrClosed() =>
            _db.Batches.Where(b => b.TemplateType == "Paid" && b.AssessmentRequestedOn != null &&
                _db.BatchPayments.Any(p => p.BatchRecordId == b.Id && p.Status == "Verified") &&
                ((b.AssessmentRoute == "SIDH" && b.SidhConfirmedOn != null) ||
                 (b.AssessmentRoute == "Portal" && _db.BatchCertificates.Any(c => c.BatchRecordId == b.Id && c.Status == "Issued"))));

        // Target per (ProjectId, TpId) from dbo.ProjectAllocation (active rows; the latest Id wins).
        private async Task<Dictionary<(int, int), int>> AllocationTargetsAsync()
        {
            var map = new Dictionary<(int, int), int>();
            var conn = _db.Database.GetDbConnection();
            var wasClosed = conn.State != ConnectionState.Open;
            if (wasClosed) await _db.Database.OpenConnectionAsync();
            try
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT ProjectId, TpId, Target FROM dbo.ProjectAllocation WHERE IsActive = 1 ORDER BY Id";
                using var rd = await cmd.ExecuteReaderAsync();
                while (await rd.ReadAsync())
                    map[(Convert.ToInt32(rd.GetValue(0)), Convert.ToInt32(rd.GetValue(1)))] = rd.IsDBNull(2) ? 0 : Convert.ToInt32(rd.GetValue(2));
            }
            finally { if (wasClosed) await _db.Database.CloseConnectionAsync(); }
            return map;
        }

        // ---------------- list ----------------
        [HttpGet]
        public async Task<IActionResult> Index(string? scope)
        {
            if (string.IsNullOrEmpty(scope)) return RedirectToAction(nameof(Index), new { scope = "ready" });
            scope = scope is "closed" or "all" ? scope : "ready";

            var q = from b in ClosableOrClosed().AsNoTracking()
                    join t in _db.TPRegistrations on b.TPId equals t.Id into tj from t in tj.DefaultIfEmpty()
                    join p in _db.AdminProjects on b.ProjectId equals p.ProjectId into pj from p in pj.DefaultIfEmpty()
                    join j in _db.JobRoles on b.JobRoleId equals j.Id into jj from j in jj.DefaultIfEmpty()
                    join c in _db.BatchClosures on b.Id equals c.BatchRecordId into cj from c in cj.DefaultIfEmpty()
                    select new
                    {
                        b.Id, b.BatchId, b.AssessmentRoute, ProjId = (int?)b.ProjectId, TpKey = (int?)b.TPId,
                        Tp = t != null ? t.OrganizationName : null,
                        Project = p != null ? p.ProjectName : null,
                        Job = j != null ? j.JobRoleTitle : null,
                        Enrolled = _db.BatchCandidates.Count(x => x.BatchRecordId == b.Id && x.Status == "Enrolled"),
                        Fee = _db.BatchPayments.Where(x => x.BatchRecordId == b.Id && x.Status == "Verified").Sum(x => (decimal?)x.Amount) ?? 0m,
                        Closed = c != null,
                        ClosedOn = c != null ? (DateTime?)c.ClosedOn : null,
                        Passed = c != null ? c.PassedCount : 0,
                        SnapTarget = c != null ? c.AllocationTarget : null,
                        Coll = c != null ? c.AssessmentFeeCollected + c.OtherCollections : 0m,
                        Net = c != null ? c.NetRevenue : 0m
                    };

            q = scope switch
            {
                "closed" => q.Where(x => x.Closed),
                "all" => q,
                _ => q.Where(x => !x.Closed)
            };

            var rows = await q.OrderBy(x => x.Closed).ThenByDescending(x => x.Id).ToListAsync();
            var targets = await AllocationTargetsAsync();
            var vm = new ClosureQueueVM
            {
                Scope = scope,
                Items = rows.Select(r => new ClosureItemVM
                {
                    BatchRecordId = r.Id, BatchCode = r.BatchId, ProjectName = r.Project, TpName = r.Tp, JobRoleName = r.Job,
                    Route = r.AssessmentRoute, Enrolled = r.Enrolled, Passed = r.Passed,
                    AllocationTarget = r.SnapTarget ?? (r.ProjId.HasValue && r.TpKey.HasValue && targets.TryGetValue((r.ProjId.Value, r.TpKey.Value), out var tg) ? tg : (int?)null),
                    Collections = r.Closed ? r.Coll : r.Fee, NetRevenue = r.Net, ClosedOn = r.ClosedOn
                }).ToList()
            };
            vm.TotalCollections = vm.Items.Where(i => i.IsClosed).Sum(i => i.Collections);
            vm.TotalNetRevenue = vm.Items.Where(i => i.IsClosed).Sum(i => i.NetRevenue);
            return View(vm);
        }

        // ---------------- build the review model ----------------
        private async Task<ClosureVM?> BuildAsync(int id)
        {
            var row = await (from b in ClosableOrClosed().AsNoTracking().Where(x => x.Id == id)
                             join t in _db.TPRegistrations on b.TPId equals t.Id into tj from t in tj.DefaultIfEmpty()
                             join p in _db.AdminProjects on b.ProjectId equals p.ProjectId into pj from p in pj.DefaultIfEmpty()
                             join j in _db.JobRoles on b.JobRoleId equals j.Id into jj from j in jj.DefaultIfEmpty()
                             select new
                             {
                                 b.Id, b.BatchId, b.AssessmentRoute, ProjId = (int?)b.ProjectId, TpKey = (int?)b.TPId, b.TrainingCompletedOn, b.SidhReference, b.SidhConfirmedOn,
                                 Tp = t != null ? t.OrganizationName : null,
                                 Project = p != null ? p.ProjectName : null,
                                 Job = j != null ? j.JobRoleTitle : null
                             }).FirstOrDefaultAsync();
            if (row == null) return null;

            var vm = new ClosureVM
            {
                BatchRecordId = row.Id, BatchCode = row.BatchId, ProjectName = row.Project, TpName = row.Tp, JobRoleName = row.Job,
                Route = row.AssessmentRoute, TrainingCompletedOn = row.TrainingCompletedOn,
                SidhReference = row.SidhReference, SidhConfirmedOn = row.SidhConfirmedOn
            };
            vm.AllocProjectId = row.ProjId; vm.AllocTpId = row.TpKey;

            vm.PaymentVerifiedOn = await _db.BatchPayments.AsNoTracking()
                .Where(x => x.BatchRecordId == id && x.Status == "Verified").Select(x => x.VerifiedOn).FirstOrDefaultAsync();

            var closure = await _db.BatchClosures.AsNoTracking().FirstOrDefaultAsync(c => c.BatchRecordId == id);
            if (closure != null)
            {
                vm.IsClosed = true; vm.ClosedOn = closure.ClosedOn;
                vm.Enrolled = closure.EnrolledCount; vm.Assessed = closure.AssessedCount; vm.Passed = closure.PassedCount;
                vm.Failed = closure.FailedCount; vm.Absent = closure.AbsentCount; vm.Certified = closure.CertifiedCount;
                vm.NotAssessed = Math.Max(0, closure.EnrolledCount - closure.AssessedCount - closure.AbsentCount);
                vm.AssessmentFeeCollected = closure.AssessmentFeeCollected; vm.OtherCollections = closure.OtherCollections;
                vm.AssessmentAgencyCost = closure.AssessmentAgencyCost; vm.OtherCosts = closure.OtherCosts;
                vm.RefundAmount = closure.RefundAmount; vm.RefundReason = closure.RefundReason;
                vm.AllocationTarget = closure.AllocationTarget; vm.AllocationEnrolled = closure.AllocationEnrolled ?? 0;
                vm.AllocationPassed = closure.AllocationPassed ?? 0;
                vm.Remarks = closure.Remarks; vm.Confirm = true;
                return vm;
            }

            await FillLiveFiguresAsync(vm);
            return vm;
        }

        // Figures that are always read from the database (never from the posted form)
        private async Task FillLiveFiguresAsync(ClosureVM vm)
        {
            var id = vm.BatchRecordId;
            vm.Enrolled = await _db.BatchCandidates.CountAsync(x => x.BatchRecordId == id && x.Status == "Enrolled");

            var results = await _db.BatchAssessmentResults.AsNoTracking().Where(r => r.BatchRecordId == id)
                .Select(r => new { r.CandidateId, r.AttemptNo, r.Result }).ToListAsync();
            var latest = results.GroupBy(r => r.CandidateId).Select(g => g.OrderByDescending(x => x.AttemptNo).First()).ToList();
            vm.Passed = latest.Count(x => x.Result == "Pass");
            vm.Failed = latest.Count(x => x.Result == "Fail");
            vm.Absent = latest.Count(x => x.Result == "Absent");
            vm.Assessed = vm.Passed + vm.Failed;
            vm.NotAssessed = Math.Max(0, vm.Enrolled - latest.Count);

            // target vs achievement for the whole allocation (all Paid batches of this TP on this project)
            if (vm.AllocProjectId.HasValue && vm.AllocTpId.HasValue)
            {
                var targets = await AllocationTargetsAsync();
                if (targets.TryGetValue((vm.AllocProjectId.Value, vm.AllocTpId.Value), out var tg)) vm.AllocationTarget = tg;

                var pid = vm.AllocProjectId.Value; var tid = vm.AllocTpId.Value;
                var batchIds = await _db.Batches.AsNoTracking()
                    .Where(b => b.TemplateType == "Paid" && (int?)b.ProjectId == pid && (int?)b.TPId == tid)
                    .Select(b => b.Id).ToListAsync();
                vm.AllocationBatches = batchIds.Count;
                vm.AllocationEnrolled = await _db.BatchCandidates.CountAsync(x => batchIds.Contains(x.BatchRecordId) && x.Status == "Enrolled");
                var allRes = await _db.BatchAssessmentResults.AsNoTracking().Where(r => batchIds.Contains(r.BatchRecordId))
                    .Select(r => new { r.BatchRecordId, r.CandidateId, r.AttemptNo, r.Result }).ToListAsync();
                vm.AllocationPassed = allRes.GroupBy(r => new { r.BatchRecordId, r.CandidateId })
                    .Select(g => g.OrderByDescending(x => x.AttemptNo).First()).Count(x => x.Result == "Pass");
            }

            vm.Certified = await _db.BatchCertificates.CountAsync(c => c.BatchRecordId == id && c.Status == "Issued");
            vm.AssessmentFeeCollected = await _db.BatchPayments.Where(x => x.BatchRecordId == id && x.Status == "Verified")
                .SumAsync(x => (decimal?)x.Amount) ?? 0m;
        }

        // ---------------- close ----------------
        [HttpGet]
        public async Task<IActionResult> Close(int id)
        {
            var vm = await BuildAsync(id);
            return vm == null ? NotFound() : View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Close(int id, ClosureVM form)
        {
            if (await _db.BatchClosures.AnyAsync(c => c.BatchRecordId == id))
            {
                TempData["ErrorMessage"] = "This batch is already closed.";
                return RedirectToAction(nameof(Report), new { id });
            }

            var vm = await BuildAsync(id);
            if (vm == null) return NotFound();

            // take only the editable fields from the form
            vm.OtherCollections = form.OtherCollections; vm.AssessmentAgencyCost = form.AssessmentAgencyCost;
            vm.OtherCosts = form.OtherCosts; vm.RefundAmount = form.RefundAmount;
            vm.RefundReason = form.RefundReason?.Trim(); vm.Remarks = form.Remarks?.Trim(); vm.Confirm = form.Confirm;

            if (vm.RefundAmount > 0 && string.IsNullOrWhiteSpace(vm.RefundReason))
                ModelState.AddModelError(nameof(vm.RefundReason), "Enter the reason for the refund.");
            if (!ModelState.IsValid) return View(vm);

            _db.BatchClosures.Add(new BatchClosure
            {
                BatchRecordId = id, AssessmentRoute = vm.Route,
                EnrolledCount = vm.Enrolled, AssessedCount = vm.Assessed, PassedCount = vm.Passed,
                FailedCount = vm.Failed, AbsentCount = vm.Absent, CertifiedCount = vm.Certified,
                AssessmentFeeCollected = vm.AssessmentFeeCollected, OtherCollections = vm.OtherCollections,
                AssessmentAgencyCost = vm.AssessmentAgencyCost, OtherCosts = vm.OtherCosts,
                RefundAmount = vm.RefundAmount, RefundReason = vm.RefundAmount > 0 ? vm.RefundReason : null,
                AllocationTarget = vm.AllocationTarget, AllocationEnrolled = vm.AllocationEnrolled, AllocationPassed = vm.AllocationPassed,
                NetRevenue = vm.NetRevenue, Remarks = vm.Remarks!, Status = "Closed",
                ClosedOn = DateTime.UtcNow, ClosedByUserId = UserId
            });
            await _db.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Batch {vm.BatchCode} closed.";
            return RedirectToAction(nameof(Report), new { id });
        }

        // ---------------- report (read-only, printable) ----------------
        [HttpGet]
        public async Task<IActionResult> Report(int id)
        {
            var vm = await BuildAsync(id);
            if (vm == null) return NotFound();
            if (!vm.IsClosed) return RedirectToAction(nameof(Close), new { id });
            return View(vm);
        }

        // ---------------- Excel for management ----------------
        [HttpGet]
        public async Task<IActionResult> Export()
        {
            var rows = await (from c in _db.BatchClosures.AsNoTracking()
                              join b in _db.Batches on c.BatchRecordId equals b.Id
                              join t in _db.TPRegistrations on b.TPId equals t.Id into tj from t in tj.DefaultIfEmpty()
                              join p in _db.AdminProjects on b.ProjectId equals p.ProjectId into pj from p in pj.DefaultIfEmpty()
                              join j in _db.JobRoles on b.JobRoleId equals j.Id into jj from j in jj.DefaultIfEmpty()
                              orderby c.ClosedOn descending
                              select new
                              {
                                  b.BatchId, Project = p != null ? p.ProjectName : "", Tp = t != null ? t.OrganizationName : "",
                                  Job = j != null ? j.JobRoleTitle : "", c.AssessmentRoute, c.EnrolledCount, c.AssessedCount,
                                  c.AllocationTarget, c.PassedCount, c.FailedCount, c.AbsentCount, c.CertifiedCount, c.AssessmentFeeCollected,
                                  c.OtherCollections, c.AssessmentAgencyCost, c.OtherCosts, c.RefundAmount, c.NetRevenue,
                                  c.Remarks, c.ClosedOn
                              }).ToListAsync();

            using var wb = new XLWorkbook();
            var ws = wb.AddWorksheet("Paid batch closure");
            string[] head = { "Batch", "Project", "Training Partner", "Job Role", "Route", "Enrolled", "Assessed", "Passed", "Failed",
                              "Absent", "Certified", "Assessment fee collected", "Other collections", "Assessment agency cost",
                              "Other costs", "Refunds", "Net revenue", "Closing remarks", "Closed on", "Allocation target" };
            for (int i = 0; i < head.Length; i++) ws.Cell(1, i + 1).Value = head[i];
            ws.Range(1, 1, 1, head.Length).Style.Font.Bold = true;
            ws.Range(1, 1, 1, head.Length).Style.Fill.BackgroundColor = XLColor.LightGray;

            int r = 2;
            foreach (var x in rows)
            {
                var vals = new object[] { x.BatchId, x.Project, x.Tp, x.Job, x.AssessmentRoute, x.EnrolledCount, x.AssessedCount,
                    x.PassedCount, x.FailedCount, x.AbsentCount, x.CertifiedCount, x.AssessmentFeeCollected, x.OtherCollections,
                    x.AssessmentAgencyCost, x.OtherCosts, x.RefundAmount, x.NetRevenue, x.Remarks,
                    x.ClosedOn.ToLocalTime().ToString("dd/MM/yyyy"), x.AllocationTarget };
                for (int i = 0; i < vals.Length; i++)
                {
                    var cell = ws.Cell(r, i + 1);
                    if (vals[i] is decimal d) { cell.Value = d; cell.Style.NumberFormat.Format = "#,##0.00"; }
                    else if (vals[i] is int n) cell.Value = n;
                    else cell.Value = vals[i]?.ToString() ?? "";
                }
                r++;
            }
            if (rows.Count > 0)
            {
                ws.Cell(r, 1).Value = "Total"; ws.Cell(r, 1).Style.Font.Bold = true;
                foreach (var col in new[] { 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17 })
                {
                    var c = ws.Cell(r, col);
                    c.FormulaA1 = $"SUM({ws.Cell(2, col).Address}:{ws.Cell(r - 1, col).Address})";
                    c.Style.Font.Bold = true;
                    if (col >= 12) c.Style.NumberFormat.Format = "#,##0.00";
                }
            }
            ws.Columns().AdjustToContents();
            ws.Column(18).Width = 50;
            ws.SheetView.FreezeRows(1);

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"Paid_Batch_Closure_{DateTime.Now:yyyyMMdd}.xlsx");
        }
    }
}
