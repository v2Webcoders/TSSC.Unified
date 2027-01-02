using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.TP.Controllers
{
    // PIA flow: the Training Partner uploads candidates for its own batches; they stay "Pending" until the Gov Projects Team approves.
    [Area("TP")]
    [Authorize(Roles = "TrainingPartner")]
    public class TPGovCandidatesController : Controller
    {
        private readonly AppdbContext _db;
        public TPGovCandidatesController(AppdbContext db) { _db = db; }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        private Task<int?> TpIdAsync() =>
            _db.TPRegistrations.AsNoTracking().Where(t => t.ApplicationUserId == UserId).Select(t => (int?)t.Id).FirstOrDefaultAsync();

        // a batch of this TP only
        private async Task<PiaBatchVM?> MyBatchAsync(int id)
        {
            var tp = await TpIdAsync();
            return tp == null ? null : (await PiaCandidateStore.BatchesAsync(_db, tp, id)).FirstOrDefault();
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var tp = await TpIdAsync();
            if (tp == null) return Forbid();
            return View(await PiaCandidateStore.BatchesAsync(_db, tp));
        }

        [HttpGet]
        public async Task<IActionResult> Batch(int id)
        {
            var b = await MyBatchAsync(id);
            if (b == null) return NotFound();
            return View(new PiaBatchPageVM { Batch = b, Candidates = await PiaCandidateStore.CandidatesAsync(_db, id) });
        }

        [HttpGet]
        public async Task<IActionResult> Template(int id)
        {
            var b = await MyBatchAsync(id);
            if (b == null) return NotFound();
            return File(PiaCandidateFormat.Template(b.BatchId), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Candidates_{b.BatchId}.xlsx");
        }

        // ================= upload + validate =================
        [HttpPost, ValidateAntiForgeryToken]
        [RequestSizeLimit(10 * 1024 * 1024)]
        public async Task<IActionResult> Upload(int id, IFormFile? file)
        {
            var b = await MyBatchAsync(id);
            if (b == null) return NotFound();
            if (file == null || file.Length == 0 || !file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) || file.Length > 5 * 1024 * 1024)
            { TempData["ErrorMessage"] = "Upload an .xlsx file of up to 5 MB."; return RedirectToAction(nameof(Batch), new { id }); }

            var vm = new PiaPreviewVM { Batch = b, FileName = Path.GetFileName(file.FileName) };
            try
            {
                using var s = file.OpenReadStream();
                (vm.Rows, vm.FileErrors) = PiaCandidateFormat.Read(s);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                vm.FileErrors.Add("The file could not be read as an Excel workbook. Use the downloaded template.");
            }
            if (vm.FileErrors.Count == 0) await CheckAgainstDatabaseAsync(vm.Rows, b);

            vm.Token = Guid.NewGuid().ToString("N");
            CleanOldTempFiles();
            System.IO.File.WriteAllText(TempFile(vm.Token), JsonSerializer.Serialize(new Stored { UserId = UserId, Vm = vm }));
            return View("Preview", vm);
        }

        private async Task CheckAgainstDatabaseAsync(List<PiaRowVM> rows, PiaBatchVM b)
        {
            // limits of the existing Candidates table
            var meta = (await _db.QueryAsync("SELECT COLUMN_NAME, CHARACTER_MAXIMUM_LENGTH, IS_NULLABLE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA='dbo' AND TABLE_NAME='Candidates'",
                r => (Name: r.GetString(0), Len: r.IsDBNull(1) ? (int?)null : Convert.ToInt32(r.GetValue(1)), Nullable: r.GetString(2) == "YES")))
                .ToDictionary(x => x.Name, x => (x.Len, x.Nullable), StringComparer.OrdinalIgnoreCase);
            var map = new (string Column, string Header)[] { ("CandidateName", "FullName"), ("Email", "EmailID"), ("Qualification", "EducationLevel"), ("State", "DomicileState"), ("District", "DomicileDistrict") };

            var links = (await _db.QueryAsync(@"SELECT c.SourceCandidateId, bc.BatchRecordId, bc.Status, b.BatchId FROM dbo.BatchCandidates bc
                    JOIN dbo.Candidates c ON c.Id = bc.CandidateId JOIN dbo.Batches b ON b.Id = bc.BatchRecordId
                    WHERE b.ProjectId = @p AND b.TemplateType = 'Government' AND c.SourceCandidateId IS NOT NULL",
                r => (Src: r.GetString(0).Trim().ToUpperInvariant(), Batch: r.GetInt32(1), Status: r.Str(2), Code: r.GetString(3)), ("@p", b.ProjectId)))
                .GroupBy(x => x.Src).ToDictionary(g => g.Key, g => g.ToList());

            var seen = new HashSet<string>();
            int used = b.Pending + b.Approved;
            foreach (var r in rows)
            {
                foreach (var (column, header) in map)
                {
                    if (!meta.TryGetValue(column, out var m)) continue;
                    var v = r.Get(header);
                    if (v == null) { if (!m.Nullable && !r.Errors.Contains($"{header} is required.")) r.Errors.Add($"{header} is required."); }
                    else if (m.Len is > 0 && v.Length > m.Len) r.Errors.Add($"{header} is longer than {m.Len} characters.");
                }

                if (string.IsNullOrWhiteSpace(r.CandidateId)) continue;
                var key = r.CandidateId.Trim().ToUpperInvariant();
                if (!seen.Add(key)) { r.Errors.Add($"CandidateID {r.CandidateId} appears more than once in this file."); continue; }

                if (links.TryGetValue(key, out var existing))
                {
                    var here = existing.FirstOrDefault(x => x.Batch == b.Id);
                    var other = existing.FirstOrDefault(x => x.Batch != b.Id);
                    if (other.Code != null) r.Errors.Add($"CandidateID {r.CandidateId} is already in batch {other.Code} of this project.");
                    else if (here.Status == PiaCandidateStore.Returned) r.ReplacesReturned = true;
                    else r.Errors.Add($"CandidateID {r.CandidateId} is already uploaded in this batch.");
                }

                var c = (await _db.QueryAsync(@"SELECT c.Id, c.CandidateName, c.DOB, (SELECT COUNT(*) FROM dbo.BatchCandidates x WHERE x.CandidateId = c.Id AND x.BatchRecordId <> @b)
                        FROM dbo.Candidates c WHERE c.SourceCandidateId = @s",
                    x => (Id: x.GetInt32(0), Name: x.Str(1) ?? "", Dob: x.Date(2), Elsewhere: Convert.ToInt32(x.GetValue(3))), ("@s", r.CandidateId.Trim()), ("@b", b.Id))).FirstOrDefault();
                if (c.Id > 0)
                {
                    bool same = string.Equals(c.Name.Trim(), (r.Name ?? "").Trim(), StringComparison.OrdinalIgnoreCase) && c.Dob?.Date == r.DOB?.Date;
                    bool canCorrect = r.ReplacesReturned && c.Elsewhere == 0;          // a returned record used only here can be corrected
                    if (!same && !canCorrect) r.Errors.Add($"CandidateID {r.CandidateId} already belongs to a different candidate.");
                    else r.ExistingCandidateId = c.Id;
                }
                if (r.IsValid && ++used > b.Enrolled) r.Errors.Add($"Batch {b.BatchId} has {b.Enrolled} enrolled candidates; this row is above that number.");
            }
        }

        // ================= temp storage =================
        private class Stored { public string? UserId { get; set; } public PiaPreviewVM Vm { get; set; } = new(); }
        private static string TempFile(string token) => Path.Combine(Path.GetTempPath(), "piacand_" + token + ".json");
        private static void CleanOldTempFiles()
        {
            foreach (var f in Directory.EnumerateFiles(Path.GetTempPath(), "piacand_*.json"))
                if (System.IO.File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddHours(-4)) { try { System.IO.File.Delete(f); } catch { } }
        }
        private Stored? Load(string? token)
        {
            if (string.IsNullOrEmpty(token) || !Regex.IsMatch(token, "^[0-9a-f]{32}$")) return null;
            var f = TempFile(token); if (!System.IO.File.Exists(f)) return null;
            var s = JsonSerializer.Deserialize<Stored>(System.IO.File.ReadAllText(f));
            return s != null && s.UserId == UserId ? s : null;
        }

        [HttpGet]
        public IActionResult ErrorReport(string token)
        {
            var s = Load(token); if (s == null) return NotFound();
            using var wb = new XLWorkbook(); var ws = wb.Worksheets.Add("Errors");
            string[] h = { "Excel row", "CandidateID", "Name", "Errors", "Warnings" };
            for (int i = 0; i < h.Length; i++) { ws.Cell(1, i + 1).Value = h[i]; ws.Cell(1, i + 1).Style.Font.Bold = true; }
            int n = 2;
            foreach (var e in s.Vm.FileErrors) { ws.Cell(n++, 4).SetValue(e); }
            foreach (var r in s.Vm.Rows.Where(x => x.Errors.Count > 0 || x.Warnings.Count > 0))
            {
                ws.Cell(n, 1).Value = r.RowNo; ws.Cell(n, 2).SetValue(r.CandidateId ?? ""); ws.Cell(n, 3).SetValue(r.Name ?? "");
                ws.Cell(n, 4).SetValue(string.Join("; ", r.Errors)); ws.Cell(n, 5).SetValue(string.Join("; ", r.Warnings)); n++;
            }
            ws.Columns(1, 3).AdjustToContents(); ws.Column(4).Width = 70; ws.Column(5).Width = 50;
            using var ms = new MemoryStream(); wb.SaveAs(ms);
            return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "Candidate_Upload_Errors.xlsx");
        }

        // ================= save =================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Confirm(string token)
        {
            var s = Load(token);
            if (s == null) { TempData["ErrorMessage"] = "The upload has expired. Upload the file again."; return RedirectToAction(nameof(Index)); }
            var vm = s.Vm;
            var b = await MyBatchAsync(vm.Batch.Id);
            if (b == null) return NotFound();
            if (!vm.CanImport) { TempData["ErrorMessage"] = "The file still has errors."; return RedirectToAction(nameof(Batch), new { id = b.Id }); }

            var cols = PiaCandidateFormat.Columns.Where(c => c.Db != null).ToList();
            var names = string.Join(", ", cols.Select(c => c.Db));
            var pars = string.Join(", ", cols.Select((c, i) => "@p" + i));
            var sets = string.Join(", ", cols.Select((c, i) => c.Db + " = @p" + i));
            var upsertProfile = $@"IF EXISTS (SELECT 1 FROM dbo.CandidateProfiles WHERE CandidateId = @c)
                    UPDATE dbo.CandidateProfiles SET {sets}, AadhaarLast4 = @a4, UpdatedOn = SYSUTCDATETIME() WHERE CandidateId = @c
                ELSE INSERT INTO dbo.CandidateProfiles (CandidateId, AadhaarLast4, {names}) VALUES (@c, @a4, {pars})";

            await using var tx = await _db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            try
            {
                var now = (await PiaCandidateStore.BatchesAsync(_db, b.TpId, b.Id)).First();
                if (now.Pending + now.Approved + vm.Rows.Count > now.Enrolled) throw new InvalidOperationException("The batch candidate count changed. Upload the file again.");

                foreach (var r in vm.Rows)
                {
                    var core = new (string, object?)[]
                    {
                        ("@Name", r.Name!.Trim()), ("@Dob", r.DOB), ("@Mobile", r.Mobile), ("@Email", r.Email), ("@Gender", r.Gender),
                        ("@Qual", r.Get("EducationLevel")), ("@State", r.Get("DomicileState")), ("@District", r.Get("DomicileDistrict"))
                    };
                    int candidateId;
                    if (r.ExistingCandidateId is int existing)
                    {
                        candidateId = existing;
                        if (r.ReplacesReturned)
                            await _db.ExecAsync(@"UPDATE dbo.Candidates SET CandidateName=@Name, DOB=@Dob, MobileNumber=@Mobile, Email=@Email, Gender=@Gender, Qualification=@Qual, State=@State, District=@District
                                WHERE Id = @id", core.Append(("@id", (object?)candidateId)).ToArray());
                    }
                    else
                        candidateId = (await _db.QueryAsync(@"INSERT INTO dbo.Candidates (CandidateName, DOB, MobileNumber, Email, Gender, Qualification, State, District, CreatedOn, SourceCandidateId)
                            OUTPUT INSERTED.Id VALUES (@Name, @Dob, @Mobile, @Email, @Gender, @Qual, @State, @District, SYSUTCDATETIME(), @Src)",
                            x => Convert.ToInt32(x.GetValue(0)), core.Append(("@Src", (object?)r.CandidateId!.Trim())).ToArray())).First();

                    var prof = cols.Select((c, i) => ("@p" + i, (object?)r.Get(c.Header))).ToList();
                    prof.Add(("@c", candidateId)); prof.Add(("@a4", r.AadhaarLast4));
                    await _db.ExecAsync(upsertProfile, prof.ToArray());

                    if (r.ReplacesReturned)
                        await _db.ExecAsync("UPDATE dbo.BatchCandidates SET Status = 'Pending', Remarks = NULL WHERE BatchRecordId = @b AND CandidateId = @c", ("@b", b.Id), ("@c", candidateId));
                    else
                        await _db.ExecAsync(@"INSERT INTO dbo.BatchCandidates (BatchRecordId, CandidateId, SourceCandidateId, EnrollmentDate, Status, CourseOrJobRole, TrainingStartDate, TrainingEndDate, CreatedOn)
                            VALUES (@b, @c, @s, SYSUTCDATETIME(), 'Pending', @role, @ts, @te, SYSUTCDATETIME())",
                            ("@b", b.Id), ("@c", candidateId), ("@s", r.CandidateId!.Trim()), ("@role", b.JobRole), ("@ts", b.StartDate?.Date), ("@te", b.EndDate?.Date));
                }
                await PiaCandidateStore.LogAsync(_db, b.Id, "Uploaded by TP", $"{vm.Rows.Count} candidate(s)", User.Identity?.Name);
                await tx.CommitAsync();
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                TempData["ErrorMessage"] = "Nothing was saved. " + (ex.InnerException?.Message ?? ex.Message);
                return RedirectToAction(nameof(Batch), new { id = b.Id });
            }
            try { System.IO.File.Delete(TempFile(token)); } catch { }
            TempData["SuccessMessage"] = $"{vm.Rows.Count} candidate(s) submitted for approval.";
            return RedirectToAction(nameof(Batch), new { id = b.Id });
        }

        // a pending or returned candidate can be taken out of the batch
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Remove(int id, int linkId)
        {
            var b = await MyBatchAsync(id);
            if (b == null) return NotFound();
            var n = await _db.ExecAsync(@"DECLARE @c INT = (SELECT CandidateId FROM dbo.BatchCandidates WHERE Id = @l AND BatchRecordId = @b AND Status IN ('Pending','Returned'));
                IF @c IS NOT NULL
                BEGIN
                    DELETE FROM dbo.BatchCandidates WHERE Id = @l;
                    IF NOT EXISTS (SELECT 1 FROM dbo.BatchCandidates WHERE CandidateId = @c)
                    BEGIN
                        DELETE FROM dbo.CandidateProfiles WHERE CandidateId = @c;
                        DELETE FROM dbo.Candidates WHERE Id = @c;
                    END
                END", ("@l", linkId), ("@b", id));
            if (n > 0) await PiaCandidateStore.LogAsync(_db, id, "Removed by TP", null, User.Identity?.Name);
            TempData[n > 0 ? "SuccessMessage" : "ErrorMessage"] = n > 0 ? "Candidate removed." : "Only pending or returned candidates can be removed.";
            return RedirectToAction(nameof(Batch), new { id });
        }
    }
}
