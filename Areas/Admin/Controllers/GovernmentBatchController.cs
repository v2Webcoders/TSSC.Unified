using System.Globalization;
using System.Security.Claims;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using TSSC.Unified.Models;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;
using static TSSC.Unified.ViewModel.GovernmentBatchVM;
// using TSSC.Unified.Data; using TSSC.Unified.Models;

namespace TSSC.Unified.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public class GovernmentBatchController : Controller
{
    private const long MaxFileBytes = 10 * 1024 * 1024;
    private readonly AppdbContext _context;
    private readonly IGovernmentBatchImportService _import;
    private readonly IExcelTemplateService _templates;

    public GovernmentBatchController(AppdbContext context, IGovernmentBatchImportService import,
                                     IExcelTemplateService templates)
    { _context = context; _import = import; _templates = templates; }

    // ---------------------------------------------------------------- list
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var items = await _context.Batches.AsNoTracking()
            .Where(x => x.TemplateType == GovernmentBatchImportService.GovernmentType)
            .OrderByDescending(x => x.CreatedOn)
            .Select(x => new GovBatchListItemVM
            {
                Id = x.Id,
                BatchId = x.BatchId,
                SchemeType = x.GovernmentSchemeType,
                SchemeProgramModel = x.SchemeProgramModel,
                SubScheme = x.SubScheme,
                JobRole = x.ExternalJobRoleName,
                BatchType = x.GovernmentBatchType,
                BatchSize = x.BatchSize,
                EnrolledCandidates = x.EnrolledCandidates,
                StartDate = x.StartDate,
                EndDate = x.EndDate,
                TpName = x.ExternalTPName,
                TcName = x.ExternalTCName,
                State = x.State,
                AgencyName = x.AssessmentAgencyName,
                AgencyRefId = x.AssessmentAgencyRefId,
                Rate = x.Rate,
                Amount = x.Amount,
                Manager = x.Manager,
                CurrentStatus = x.CurrentStatus,
                IsAssessmentCompleted = x.IsAssessmentCompleted,
                ActualAssessmentDate = x.ActualAssessmentDate,
                CreatedOn = x.CreatedOn
            }).ToListAsync();
        return View(items);
    }

    // ---------------------------------------------------------------- upload
    [HttpGet]
    public async Task<IActionResult> Upload() =>
        View(new GovUploadVM { Recent = await LoadRecentAsync() });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Upload(GovUploadVM vm)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Forbid();

        var file = vm.GovernmentFile;
        if (file == null || file.Length == 0)
            ModelState.AddModelError(nameof(vm.GovernmentFile), "Please select the Government batch Excel file.");
        else if (!string.Equals(Path.GetExtension(file.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
            ModelState.AddModelError(nameof(vm.GovernmentFile), "Only .xlsx Excel files are supported.");
        else if (file.Length > MaxFileBytes)
            ModelState.AddModelError(nameof(vm.GovernmentFile), "The Excel file cannot exceed 10 MB.");

        if (!ModelState.IsValid)
        {
            vm.Recent = await LoadRecentAsync();
            return View(vm);
        }

        var result = await _import.ImportAsync(file!, userId);

        TempData["GovSummary"] = result.FileRejected
            ? "The file was rejected. No batches were created or updated."
            : $"{result.Created} batch(es) created, {result.Updated} updated, {result.NotImported} row(s) not imported.";

        if (result.LogId.HasValue)
            return RedirectToAction(nameof(Result), new { id = result.LogId.Value });

        // the upload log could not be saved, so show the outcome here
        TempData["ErrorMessage"] = TempData["GovSummary"];
        return RedirectToAction(nameof(Upload));
    }

    // ---------------------------------------------------------------- result report
    [HttpGet]
    public async Task<IActionResult> Result(int id)
    {
        var log = await _context.BatchUploadLogs.AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == id && l.TemplateType == GovernmentBatchImportService.GovernmentType);
        if (log == null) return NotFound();

        var (fileErrors, issues) = ParseReport(log.ErrorReport);
        return View(new GovResultVM
        {
            LogId = log.Id,
            FileName = log.FileName,
            UploadedOn = log.UploadedOn,
            Status = log.Status,
            TotalRows = log.TotalRows,
            Imported = log.SuccessRows,
            NotImported = log.FailedRows,
            FileErrors = fileErrors,
            Issues = issues
        });
    }

    [HttpGet]
    public async Task<IActionResult> DownloadReport(int id)
    {
        var log = await _context.BatchUploadLogs.AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == id && l.TemplateType == GovernmentBatchImportService.GovernmentType);
        if (log == null) return NotFound();

        var (fileErrors, issues) = ParseReport(log.ErrorReport);
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Not imported");
        string[] hdr = { "Row", "Batch ID", "Result", "Column", "Reason" };
        for (var i = 0; i < hdr.Length; i++)
        {
            var c = ws.Cell(1, i + 1); c.Value = hdr[i];
            c.Style.Font.Bold = true; c.Style.Font.FontColor = XLColor.White;
            c.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F4E79");
        }
        var r = 2;
        foreach (var e in fileErrors) { ws.Cell(r, 1).Value = "File"; ws.Cell(r, 5).Value = e; r++; }
        foreach (var i in issues)
        {
            ws.Cell(r, 1).Value = i.Row; ws.Cell(r, 2).Value = i.BatchId; ws.Cell(r, 3).Value = i.Kind;
            ws.Cell(r, 4).Value = i.Column; ws.Cell(r, 5).Value = i.Message; r++;
        }
        ws.Column(1).Width = 8; ws.Column(2).Width = 22; ws.Column(3).Width = 10; ws.Column(4).Width = 32; ws.Column(5).Width = 90;
        ws.SheetView.FreezeRows(1);

        using var ms = new MemoryStream(); wb.SaveAs(ms);
        return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    $"Government_Upload_{log.Id}_Report.xlsx");
    }

    [HttpGet]
    public IActionResult DownloadTemplate() =>
        File(_templates.GenerateGovernmentTemplate(),
             "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
             "Government_Batch_Template.xlsx");

    // ---------------------------------------------------------------- helpers
    private async Task<List<GovUploadHistoryItem>> LoadRecentAsync() =>
        await _context.BatchUploadLogs.AsNoTracking()
            .Where(l => l.TemplateType == GovernmentBatchImportService.GovernmentType)
            .OrderByDescending(l => l.UploadedOn).Take(10)
            .Select(l => new GovUploadHistoryItem
            {
                Id = l.Id,
                FileName = l.FileName,
                UploadedOn = l.UploadedOn,
                TotalRows = l.TotalRows,
                SuccessRows = l.SuccessRows,
                FailedRows = l.FailedRows,
                Status = l.Status
            }).ToListAsync();

    private static (List<string> FileErrors, List<GovRowIssue> Issues) ParseReport(string? report)
    {
        var fileErrors = new List<string>(); var issues = new List<GovRowIssue>();
        if (string.IsNullOrWhiteSpace(report)) return (fileErrors, issues);
        foreach (var line in report.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
        {
            var p = line.Split(" | ", 5, StringSplitOptions.None);
            if (p[0] == "File" && p.Length >= 2) { fileErrors.Add(string.Join(" | ", p.Skip(1))); continue; }
            if (p.Length == 5 && p[0].StartsWith("Row ") && int.TryParse(p[0].Substring(4), out var row))
                issues.Add(new GovRowIssue(row, p[1], p[2], p[3], p[4]));
        }
        return (fileErrors, issues);
    }

    // ---------------------------------------------------------------- details
    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var b = await _context.Batches.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && x.TemplateType == GovernmentBatchImportService.GovernmentType);
        if (b == null) return NotFound();

        var audit = await _context.BatchAuditLogs.AsNoTracking()
            .Where(a => a.BatchRecordId == id).OrderByDescending(a => a.ChangedOn).Take(100).ToListAsync();

        var uids = audit.Select(a => a.ChangedByUserId).Append(b.CreatedByUserId).Append(b.UpdatedByUserId)
            .Where(u => !string.IsNullOrEmpty(u)).Select(u => u!).Distinct().ToList();
        var users = await _context.Users.AsNoTracking().Where(u => uids.Contains(u.Id))
            .Select(u => new { u.Id, Name = u.UserName ?? u.Email ?? u.Id })
            .ToDictionaryAsync(u => u.Id, u => u.Name);

        var role = await _context.JobRoles.AsNoTracking().Where(j => j.Id == b.JobRoleId)
            .Select(j => j.JobRoleTitle + " (" + j.QPCode + ")").FirstOrDefaultAsync();

        return View(new GovBatchDetailsVM
        {
            Batch = b,
            JobRoleDisplay = role,
            Audit = audit,
            Users = users,
            Locked = GovernmentBatchImportService.IsLockedForUpload(b)
        });
    }

    // ---------------------------------------------------------------- edit
    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var b = await _context.Batches.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && x.TemplateType == GovernmentBatchImportService.GovernmentType);
        if (b == null) return NotFound();
        var vm = ToEditVM(b);
        await LoadRolesAsync(vm, b.JobRoleId);
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(GovBatchEditVM vm)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var b = await _context.Batches
            .FirstOrDefaultAsync(x => x.Id == vm.Id && x.TemplateType == GovernmentBatchImportService.GovernmentType);
        if (b == null || string.IsNullOrEmpty(userId)) return NotFound();

        // job role: must be approved and active, unless it is unchanged
        JobRole? role = null;
        var roleChanged = vm.JobRoleId != b.JobRoleId;
        if (vm.JobRoleId.HasValue && roleChanged)
        {
            var today = DateTime.Today;
            role = await _context.JobRoles.AsNoTracking().FirstOrDefaultAsync(j => j.Id == vm.JobRoleId.Value &&
                       j.IsActive && j.Status == "Approved" && (j.ValidTo == null || j.ValidTo >= today));
            if (role == null) ModelState.AddModelError(nameof(vm.JobRoleId), "Select an approved, active job role.");
        }
        var newStatus = vm.Status?.Trim() ?? "";
        var statusChanged = !string.Equals(newStatus, b.Status, StringComparison.Ordinal);
        if (statusChanged)
        {
            if (!GovBatchEditVM.StatusOptions.Contains(newStatus))
                ModelState.AddModelError(nameof(vm.Status), "Select a valid status.");
            else if (newStatus == "Rejected" && string.IsNullOrWhiteSpace(vm.StatusRemarks))
                ModelState.AddModelError(nameof(vm.StatusRemarks), "Remarks are required when rejecting a batch.");
        }
        if (!ModelState.IsValid)
        {
            FillReadOnly(vm, b);                       // these fields are not posted back
            await LoadRolesAsync(vm, b.JobRoleId);
            return View(vm);
        }

        var changes = new List<BatchAuditLog>();
        string? N(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        string? F(object? v) => v switch
        {
            null => null,
            DateTime d => d.ToString("dd/MM/yyyy"),
            decimal m => m.ToString("0.##", CultureInfo.InvariantCulture),
            bool x => x ? "Yes" : "No",
            string s => s,
            _ => v.ToString()
        };
        void Track(string field, object? oldV, object? newV, Action apply)
        {
            var o = F(oldV); var n = F(newV);
            if (o == n) return;
            apply();
            changes.Add(new BatchAuditLog
            {
                BatchRecordId = b.Id,
                FieldName = field,
                ChangedByUserId = userId,
                Source = "Edit",
                OldValue = o?.Length > 1000 ? o[..1000] : o,
                NewValue = n?.Length > 1000 ? n[..1000] : n
            });
        }

        Track("Tracker Source", b.TrackerSource, N(vm.TrackerSource), () => b.TrackerSource = N(vm.TrackerSource));
        Track("Scheme Type", b.GovernmentSchemeType, N(vm.GovernmentSchemeType), () => b.GovernmentSchemeType = N(vm.GovernmentSchemeType));
        Track("Scheme/Program/Model", b.SchemeProgramModel, N(vm.SchemeProgramModel), () =>
        { b.SchemeProgramModel = N(vm.SchemeProgramModel); b.ExternalSchemeName = N(vm.SchemeProgramModel); });
        Track("Sub Scheme", b.SubScheme, N(vm.SubScheme), () => b.SubScheme = N(vm.SubScheme));
        if (roleChanged && role != null)
            Track("Job Role", b.JobRoleId, role.Id, () =>
            {
                b.JobRoleId = role.Id;
                var gjr = $"{role.JobRoleTitle} - ({role.QPCode})" + (string.IsNullOrWhiteSpace(role.QPVersion) ? "" : $" - {role.QPVersion}");
                b.ExternalJobRoleName = gjr.Length > 200 ? gjr[..200] : gjr;
               // b.ExternalJobRoleName = $"{role.JobRoleTitle} - ({role.QPCode})" + (string.IsNullOrWhiteSpace(role.QPVersion) ? "" : $" - {role.QPVersion}");
            });
        Track("Batch Type", b.GovernmentBatchType, N(vm.GovernmentBatchType), () => b.GovernmentBatchType = N(vm.GovernmentBatchType));
        Track("Batch Size", b.BatchSize, vm.BatchSize, () => b.BatchSize = vm.BatchSize);
        Track("Enrolled Candidates", b.EnrolledCandidates, vm.EnrolledCandidates, () => b.EnrolledCandidates = vm.EnrolledCandidates);
        Track("Start Date", b.StartDate, vm.StartDate!.Value.Date, () => b.StartDate = vm.StartDate!.Value.Date);
        Track("End Date", b.EndDate, vm.EndDate!.Value.Date, () => b.EndDate = vm.EndDate!.Value.Date);
        Track("TP Name", b.ExternalTPName, N(vm.ExternalTPName), () => b.ExternalTPName = N(vm.ExternalTPName));
        Track("TC Name", b.ExternalTCName, N(vm.ExternalTCName), () => b.ExternalTCName = N(vm.ExternalTCName));
        Track("State", b.State, N(vm.State), () => b.State = N(vm.State));
        Track("TP Spoc Name", b.TPSpocName, N(vm.TPSpocName), () => b.TPSpocName = N(vm.TPSpocName));
        Track("TP Spoc Email", b.TPSpocEmail, N(vm.TPSpocEmail), () => b.TPSpocEmail = N(vm.TPSpocEmail));
        Track("TP Spoc Mobile", b.TPSpocMobile, N(vm.TPSpocMobile), () => b.TPSpocMobile = N(vm.TPSpocMobile));
        Track("Aligned", b.IsAligned, vm.IsAligned, () => b.IsAligned = vm.IsAligned);
        Track("Batch Received Date", b.BatchReceivedDate, vm.BatchReceivedDate?.Date, () => b.BatchReceivedDate = vm.BatchReceivedDate?.Date);
        Track("Assigned Date", b.AssignedDate, vm.AssignedDate?.Date, () => b.AssignedDate = vm.AssignedDate?.Date);
        Track("Rate", b.Rate, vm.Rate, () => b.Rate = vm.Rate);
        Track("Amount", b.Amount, vm.Amount, () => b.Amount = vm.Amount);
        Track("Manager", b.Manager, N(vm.Manager), () => b.Manager = N(vm.Manager));
        Track("Current Status", b.CurrentStatus, N(vm.CurrentStatus), () => b.CurrentStatus = N(vm.CurrentStatus));



        var remarks = N(vm.StatusRemarks);
        if (statusChanged)
        {
            Track("Status", b.Status, newStatus, () => b.Status = newStatus);
            if (newStatus is "Approved" or "Rejected")
            {
                b.ApprovedOn = DateTime.UtcNow;
                b.ApprovedByUserId = userId;
            }
            if (remarks == null && newStatus == "Approved") remarks = "Approved by admin";
        }
        if (statusChanged || remarks != N(b.ApprovalRemarks))
            Track("Status Remarks", b.ApprovalRemarks, remarks, () => b.ApprovalRemarks = remarks);
        if (changes.Count == 0)
        {
            TempData["SuccessMessage"] = "No changes were made.";
            return RedirectToAction(nameof(Details), new { id = b.Id });
        }

        b.UpdatedOn = DateTime.UtcNow;
        b.UpdatedByUserId = userId;
        _context.BatchAuditLogs.AddRange(changes);
        await _context.SaveChangesAsync();                 // batch and audit rows are saved together

        TempData["SuccessMessage"] = $"Batch {b.BatchId} updated ({changes.Count} field(s) changed).";
        return RedirectToAction(nameof(Details), new { id = b.Id });
    }

    // ---------------------------------------------------------------- edit helpers
    private static GovBatchEditVM ToEditVM(Batch b)
    {
        var vm = new GovBatchEditVM
        {
            Id = b.Id,
            TrackerSource = b.TrackerSource,
            GovernmentSchemeType = b.GovernmentSchemeType,
            SchemeProgramModel = b.SchemeProgramModel,
            SubScheme = b.SubScheme,
            JobRoleId = b.JobRoleId,
            GovernmentBatchType = b.GovernmentBatchType,
            BatchSize = b.BatchSize,
            EnrolledCandidates = b.EnrolledCandidates,
            StartDate = b.StartDate,
            EndDate = b.EndDate,
            ExternalTPName = b.ExternalTPName,
            ExternalTCName = b.ExternalTCName,
            State = b.State,
            TPSpocName = b.TPSpocName,
            TPSpocEmail = b.TPSpocEmail,
            TPSpocMobile = b.TPSpocMobile,
            IsAligned = b.IsAligned,
            BatchReceivedDate = b.BatchReceivedDate,
            AssignedDate = b.AssignedDate,
            Rate = b.Rate,
            Amount = b.Amount,
            Manager = b.Manager,
            CurrentStatus = b.CurrentStatus,
            Status = b.Status,
            StatusRemarks = b.ApprovalRemarks,
        };
        FillReadOnly(vm, b);
        return vm;
    }

    private static void FillReadOnly(GovBatchEditVM vm, Batch b)
    {
        vm.BatchId = b.BatchId;  vm.AgencyName = b.AssessmentAgencyName;
        vm.IsAssessmentCompleted = b.IsAssessmentCompleted; vm.ActualAssessmentDate = b.ActualAssessmentDate;
        vm.Locked = GovernmentBatchImportService.IsLockedForUpload(b);

    }

    private async Task LoadRolesAsync(GovBatchEditVM vm, int? currentRoleId)
    {
        var today = DateTime.Today;
        vm.JobRoles = await _context.JobRoles.AsNoTracking()
            .Where(j => (j.IsActive && j.Status == "Approved" && (j.ValidTo == null || j.ValidTo >= today)) || j.Id == currentRoleId)
            .OrderBy(j => j.JobRoleTitle)
            .Select(j => new SelectListItem { Value = j.Id.ToString(), Text = j.JobRoleTitle + " (" + j.QPCode + ")" })
            .ToListAsync();
    }
}