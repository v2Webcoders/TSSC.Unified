using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using QUIZAPP.Models;
using QUIZAPP.Services;
using TSSC.Unified.Models;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    // Assessment Team: review results uploaded by agencies, approve (saved like a direct marks upload) or return.
    [Area("HRMS")]
    [Authorize(Roles = "AssessmentTeam")]
    public class AgencyResultsController : Controller
    {
        private readonly AppdbContext _db;
        private readonly IWebHostEnvironment _env;
        private readonly EmailService _email;
        private readonly UserManager<AppUser> _users;
        private readonly IConfiguration _config;
        public AgencyResultsController(AppdbContext db, IWebHostEnvironment env, EmailService email, UserManager<AppUser> users, IConfiguration config)
        { _db = db; _env = env; _email = email; _users = users; _config = config; }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        private IQueryable<AgencyReviewListVM> Heads(IQueryable<AgencyResultSubmission> source) =>
            from s in source
            join b in _db.Batches on s.BatchRecordId equals b.Id
            select new AgencyReviewListVM
            {
                Id = s.Id, BatchCode = b.BatchId, AttemptNo = s.AttemptNo, Status = s.Status, SubmittedOn = s.SubmittedOn,
                PassCount = s.PassCount, FailCount = s.FailCount, AbsentCount = s.AbsentCount,
                ProjectName = _db.AdminProjects.Where(p => p.ProjectId == b.ProjectId).Select(p => p.ProjectName).FirstOrDefault(),
                AgencyName = _db.AssessmentAgency.Where(a => a.Id == s.AgencyRefId).Select(a => a.AgencyName).FirstOrDefault()
            };

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var list = await Heads(_db.AgencyResultSubmissions.AsNoTracking()).ToListAsync();
            return View(list.OrderBy(x => x.Status == "Submitted" ? 0 : 1).ThenByDescending(x => x.Id).ToList());
        }

        // reads the submitted Excel again, against the candidates expected now
        private async Task<(Batch batch, List<(int cid, string key, string name)> expected, AssessmentMarksParseResult parsed, string file)?>
            ReadAsync(AgencyResultSubmission s)
        {
            var batch = await _db.Batches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == s.BatchRecordId);
            var (full, ok) = AgencyResultStore.Resolve(AgencyResultStore.Root(_env.ContentRootPath), s.ResultFilePath);
            if (batch == null || !ok) return null;
            var expected = await AgencyResultStore.ExpectedAsync(_db, s.BatchRecordId, s.AttemptNo);
            using var fs = System.IO.File.OpenRead(full);
            var parsed = AssessmentMarksHelper.Parse(fs, batch.BatchId, s.AttemptNo, batch.StartDate, expected.Select(e => (e.key, e.name)).ToList());
            return (batch, expected, parsed, full);
        }

        [HttpGet]
        public async Task<IActionResult> Review(int id)
        {
            var s = await _db.AgencyResultSubmissions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (s == null) return NotFound();
            var vm = new AgencyReviewVM
            {
                Head = await Heads(_db.AgencyResultSubmissions.AsNoTracking().Where(x => x.Id == id)).FirstAsync(),
                ReturnRemarks = s.ReturnRemarks
            };
            var read = await ReadAsync(s);
            if (read == null) vm.Errors.Add(new WeeklyError { Column = "File", Message = "The submitted file was not found." });
            else
            {
                var names = read.Value.expected.ToDictionary(e => e.key, e => e.name, StringComparer.OrdinalIgnoreCase);
                vm.Rows = read.Value.parsed.Rows.Select(r => (r.CandidateKey, names[r.CandidateKey], r)).ToList();
                if (s.Status == "Submitted") vm.Errors.AddRange(read.Value.parsed.Errors);
            }
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Approve(int id)
        {
            var s = await _db.AgencyResultSubmissions.FirstOrDefaultAsync(x => x.Id == id);
            if (s == null) return NotFound();
            IActionResult Fail(string msg) { TempData["ErrorMessage"] = msg; return RedirectToAction(nameof(Review), new { id }); }

            if (s.Status != "Submitted") return Fail("These results are no longer waiting for approval.");
            if (await _db.BatchAssessmentResults.AnyAsync(r => r.BatchRecordId == s.BatchRecordId && r.AttemptNo == s.AttemptNo))
                return Fail($"Marks for attempt {s.AttemptNo} were already uploaded directly. Return these results to the agency.");
            var read = await ReadAsync(s);
            if (read == null) return Fail("The submitted file was not found. Return the results to the agency.");
            var (batch, expected, parsed, file) = read.Value;
            if (!parsed.Success) return Fail("The file no longer matches the batch. Return it to the agency.");

            var byKey = expected.ToDictionary(e => e.key, e => e.cid, StringComparer.OrdinalIgnoreCase);
            var cids = byKey.Values.ToList();
            if (await _db.BatchCertificates.AnyAsync(c => c.BatchRecordId == s.BatchRecordId && c.Status == "Issued" && cids.Contains(c.CandidateId)))
                return Fail("A certificate is already issued for one of these candidates. Marks cannot be changed.");

            var now = DateTime.UtcNow;
            string? copied = null;
            try
            {
                await using var tx = await _db.Database.BeginTransactionAsync();
                foreach (var row in parsed.Rows)
                    _db.BatchAssessmentResults.Add(new BatchAssessmentResult
                    {
                        BatchRecordId = s.BatchRecordId, CandidateId = byKey[row.CandidateKey], AttemptNo = s.AttemptNo,
                        AssessmentDate = row.AssessmentDate, TheoryMarks = row.Theory, PracticalMarks = row.Practical,
                        TotalMarks = row.Total, Result = row.Result, Remarks = row.Remarks,
                        UploadedByUserId = s.SubmittedByUserId, UploadedOn = now
                    });

                // same upload history as the direct marks screen (so the file can be downloaded there too)
                var rel = Path.Combine(s.BatchRecordId.ToString(), $"attempt{s.AttemptNo}_{Guid.NewGuid():N}.xlsx");
                copied = Path.Combine(_env.ContentRootPath, "App_Data", "assessment-marks", rel);
                Directory.CreateDirectory(Path.GetDirectoryName(copied)!);
                System.IO.File.Copy(file, copied);
                _db.BatchAssessmentUploads.Add(new BatchAssessmentUpload
                {
                    BatchRecordId = s.BatchRecordId, AttemptNo = s.AttemptNo, FileName = s.ResultFileName,
                    FilePath = rel.Replace('\\', '/'), RowCount = parsed.Rows.Count, UploadedByUserId = s.SubmittedByUserId, UploadedOn = now
                });

                var enrol = await _db.BatchCandidates.Where(x => x.BatchRecordId == s.BatchRecordId && cids.Contains(x.CandidateId)).ToListAsync();
                foreach (var e in enrol)
                {
                    var row = parsed.Rows.First(r => byKey[r.CandidateKey] == e.CandidateId);
                    e.AssessmentStatus = row.Result;
                    e.AssessmentScore = row.Total;
                }

                s.Status = "Approved"; s.ReviewedByUserId = UserId; s.ReviewedOn = now;
                await _db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            catch (Exception ex)
            {
                if (copied != null && System.IO.File.Exists(copied)) System.IO.File.Delete(copied);
                _db.ChangeTracker.Clear();
                return Fail("Could not approve. Nothing was saved. " + (ex.InnerException?.Message ?? ex.Message));
            }

            TempData["SuccessMessage"] = batch.AssessmentRoute == "SIDH"
                ? "Results approved. SIDH route: now confirm the SIDH upload on the marks screen."
                : "Results approved. The Certification Team can now generate certificates.";
            return RedirectToAction(nameof(Review), new { id });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Return(int id, string? reason)
        {
            var s = await _db.AgencyResultSubmissions.FirstOrDefaultAsync(x => x.Id == id);
            if (s == null) return NotFound();
            reason = reason?.Trim();
            if (s.Status != "Submitted" || string.IsNullOrEmpty(reason) || reason.Length > 1000)
            {
                TempData["ErrorMessage"] = s.Status != "Submitted" ? "These results are no longer waiting for approval."
                    : "Enter the reason for returning (up to 1000 characters).";
                return RedirectToAction(nameof(Review), new { id });
            }
            s.Status = "Returned"; s.ReturnRemarks = reason; s.ReviewedByUserId = UserId; s.ReviewedOn = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            var mail = "";
            try
            {
                var agency = await _db.AssessmentAgency.AsNoTracking().FirstAsync(a => a.Id == s.AgencyRefId);
                var user = await _users.FindByIdAsync(agency.UserId!);
                var code = await _db.Batches.Where(b => b.Id == s.BatchRecordId).Select(b => b.BatchId).FirstAsync();
                var me = await _users.GetUserAsync(User);
                var template = Path.Combine(_env.WebRootPath, "EmailTemplates", "GovAssessmentReturned.html");   // from Step 24, wording is generic
                await _email.SendEmailAsync(user!.Email!, $"Assessment results returned - Batch {code}", template, new Dictionary<string, string>
                {
                    ["Name"] = agency.AgencyName, ["BatchId"] = code, ["Reason"] = reason,
                    ["ReturnedBy"] = me?.UserName ?? "Assessment Team", ["BaseUrl"] = _config["AbsPath"] ?? "https://erp.tsscindia.com/"
                });
                mail = " The agency has been e-mailed.";
            }
            catch { mail = " The e-mail to the agency could not be sent."; }

            TempData["SuccessMessage"] = "Results returned to the agency." + mail;
            return RedirectToAction(nameof(Review), new { id });
        }

        [HttpGet]
        public async Task<IActionResult> DownloadFile(int id, string kind)
        {
            var s = await _db.AgencyResultSubmissions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (s == null) return NotFound();
            var (rel, name) = kind switch
            {
                "result" => (s.ResultFilePath, s.ResultFileName),
                "attendance" => (s.AttendanceFilePath, s.AttendanceFileName),
                "marks" => (s.MarksFilePath, s.MarksFileName),
                _ => ("", "")
            };
            var (full, ok) = AgencyResultStore.Resolve(AgencyResultStore.Root(_env.ContentRootPath), rel);
            return ok ? PhysicalFile(full, AgencyResultStore.ContentType(full), name) : NotFound();
        }
    }
}
