using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using TSSC.Unified.Models;
using TSSC.Unified.ViewModel;
using QUIZAPP;

namespace TSSC.Unified.Services
{
    // Register in Program.cs:  builder.Services.AddScoped<CertificateService>();
    public class CertificateService
    {
        private readonly AppdbContext _db;
        private readonly IWebHostEnvironment _env;
        private readonly IConfiguration _config;
        private readonly CertificateOptions _opt;

        public CertificateService(AppdbContext db, IWebHostEnvironment env, IConfiguration config)
        {
            _db = db; _env = env; _config = config;
            _opt = config.GetSection("Certificate").Get<CertificateOptions>() ?? new CertificateOptions();
        }

        private string Root => Path.Combine(_env.ContentRootPath, "App_Data", "certificates");

        // CSR batch with training completed, or Paid batch on the Portal route
        public Task<Batch?> GetBatchAsync(int id) =>
            _db.Batches.AsNoTracking().Where(AssessmentRules.Certifiable).FirstOrDefaultAsync(b => b.Id == id);

        // Candidates whose LATEST assessment result is Pass, with their certificate (if any)
        public async Task<List<CertCandidateRow>> GetRowsAsync(int batchId)
        {
            var results = await _db.BatchAssessmentResults.AsNoTracking().Where(r => r.BatchRecordId == batchId).ToListAsync();
            var passed = results.GroupBy(r => r.CandidateId)
                .Select(g => g.OrderByDescending(x => x.AttemptNo).First())
                .Where(r => r.Result == "Pass").ToDictionary(r => r.CandidateId, r => r.AssessmentDate);
            if (passed.Count == 0) return new();

            var ids = passed.Keys.ToList();
            var cands = await _db.BatchCandidates.AsNoTracking()
                .Where(x => x.BatchRecordId == batchId && x.Status == "Enrolled" && ids.Contains(x.CandidateId))
                .OrderBy(x => x.SourceCandidateId)
                .Select(x => new { x.CandidateId, x.SourceCandidateId, x.Candidate!.CandidateName }).ToListAsync();
            var certs = await _db.BatchCertificates.AsNoTracking().Where(c => c.BatchRecordId == batchId).ToListAsync();

            return cands.Select(c =>
            {
                var cert = certs.FirstOrDefault(x => x.CandidateId == c.CandidateId);
                return new CertCandidateRow
                {
                    CandidateId = c.CandidateId, Key = c.SourceCandidateId ?? "", Name = c.CandidateName,
                    PassDate = passed[c.CandidateId],
                    CertificateId = cert?.Id, CertificateNumber = cert?.CertificateNumber, Status = cert?.Status,
                    HasPdf = cert?.PdfPath != null, GeneratedOn = cert?.GeneratedOn
                };
            }).ToList();
        }

        private string VerifyUrl(string token)
        {
            var baseUrl = (_opt.VerifyBaseUrl ?? _config["AbsPath"] ?? "https://erp.tsscindia.com").TrimEnd('/');
            return $"{baseUrl}/verify/{token}";
        }

        private string PrintName(string name)
        {
            name = Regex.Replace(name.Trim(), @"\s+", " ");
            return _opt.TitleCaseNames ? CultureInfo.CurrentCulture.TextInfo.ToTitleCase(name.ToLowerInvariant()) : name;
        }

        // candidateIds == null -> every passed candidate that has no certificate yet
        // regenerate == true  -> redraw the PDF for candidates who already have one (same number and QR)
        public async Task<(int done, List<string> failed)> GenerateAsync(int batchId, string userId, IEnumerable<int>? candidateIds, bool regenerate)
        {
            var failed = new List<string>();
            var batch = await GetBatchAsync(batchId);
            if (batch == null) { failed.Add("Batch not found or training not completed."); return (0, failed); }

            var course = await _db.JobRoles.Where(j => j.Id == batch.JobRoleId).Select(j => j.JobRoleTitle).FirstOrDefaultAsync() ?? "";
            var rows = await GetRowsAsync(batchId);
            var target = candidateIds != null ? rows.Where(r => candidateIds.Contains(r.CandidateId)).ToList()
                                              : rows.Where(r => r.CertificateId == null).ToList();
            var webRoot = _env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot");
            var templatePath = Path.Combine(webRoot, _opt.TemplateFile.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(templatePath)) { failed.Add("Certificate template file not found at: " + templatePath); return (0, failed); }

            int done = 0;
            foreach (var r in target)
            {
                string? writtenFull = null;
                try
                {
                    var cert = await _db.BatchCertificates.FirstOrDefaultAsync(c => c.BatchRecordId == batchId && c.CandidateId == r.CandidateId);
                    if (cert != null && (cert.Status != "Issued" || !regenerate)) continue;   // revoked: leave; existing: only when regenerating

                    var isNew = cert == null;
                    if (isNew)
                    {
                        var token = Guid.NewGuid().ToString("N");
                        cert = new BatchCertificate
                        {
                            BatchRecordId = batchId, CandidateId = r.CandidateId, VerificationToken = token,
                            CertificateNumber = "PENDING-" + token, CertificateDate = r.PassDate,
                            CandidateName = PrintName(r.Name), CourseName = course, GeneratedByUserId = userId
                        };
                        _db.BatchCertificates.Add(cert);
                        await _db.SaveChangesAsync();                              // gets the Id
                        cert.CertificateNumber = $"TSSC/{DateTime.Today.Year}/{cert.Id:D6}";
                    }
                    else
                    {
                        cert!.CertificateDate = r.PassDate;
                        cert.CandidateName = PrintName(r.Name);
                        cert.CourseName = course;
                        cert.LastRegeneratedOn = DateTime.UtcNow;
                    }

                    var pdf = CertificatePdf.Create(templatePath, _opt, cert.CandidateName, cert.CourseName,
                        cert.CertificateDate, cert.CertificateNumber, VerifyUrl(cert.VerificationToken));

                    var rel = $"{batchId}/{cert.VerificationToken}.pdf";
                    var full = Path.Combine(Root, rel.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                    await File.WriteAllBytesAsync(full, pdf);
                    writtenFull = full;
                    cert.PdfPath = rel;

                    var bc = await _db.BatchCandidates.FirstOrDefaultAsync(x => x.BatchRecordId == batchId && x.CandidateId == r.CandidateId);
                    if (bc != null) { bc.CertificationStatus = "Certified"; bc.CertificateNumber = cert.CertificateNumber; }

                    await _db.SaveChangesAsync();
                    done++;
                }
                catch
                {
                    failed.Add(r.Key);
                    _db.ChangeTracker.Clear();
                    // remove a half-created certificate row (no PDF was saved for it)
                    var broken = await _db.BatchCertificates.FirstOrDefaultAsync(c => c.BatchRecordId == batchId && c.CandidateId == r.CandidateId && c.PdfPath == null);
                    if (broken != null) { _db.BatchCertificates.Remove(broken); await _db.SaveChangesAsync(); }
                    if (writtenFull != null && File.Exists(writtenFull)) { try { File.Delete(writtenFull); } catch { } }
                }
            }
            return (done, failed);
        }

        private string? ResolvePath(BatchCertificate c)
        {
            if (c.PdfPath == null) return null;
            var root = Path.GetFullPath(Root);
            var full = Path.GetFullPath(Path.Combine(root, c.PdfPath.Replace('/', Path.DirectorySeparatorChar)));
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(full) ? full : null;
        }

        private static string Safe(string s) => Regex.Replace(s, @"[^A-Za-z0-9 _.-]+", "-").Trim('-', ' ');

        public string DownloadName(BatchCertificate c) => Safe($"Certificate_{c.CertificateNumber}_{c.CandidateName}") + ".pdf";

        public async Task<(string fullPath, string fileName)?> GetPdfAsync(int certificateId)
        {
            var c = await _db.BatchCertificates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == certificateId && x.Status == "Issued");
            var path = c == null ? null : ResolvePath(c);
            return path == null ? null : (path, DownloadName(c!));
        }

        public async Task<byte[]?> BuildZipAsync(int batchId)
        {
            var certs = await _db.BatchCertificates.AsNoTracking().Where(c => c.BatchRecordId == batchId && c.Status == "Issued").ToListAsync();
            if (certs.Count == 0) return null;
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                foreach (var c in certs)
                {
                    var path = ResolvePath(c);
                    if (path == null) continue;
                    var entry = zip.CreateEntry(DownloadName(c), CompressionLevel.Fastest);
                    await using var es = entry.Open();
                    await using var fs = File.OpenRead(path);
                    await fs.CopyToAsync(es);
                }
            return ms.ToArray();
        }

        // public verification
        public async Task<CertVerifyVM> VerifyAsync(string token)
        {
            if (!Regex.IsMatch(token ?? "", "^[0-9a-fA-F]{32}$")) return new CertVerifyVM();
            var c = await _db.BatchCertificates.AsNoTracking().FirstOrDefaultAsync(x => x.VerificationToken == token);
            if (c == null) return new CertVerifyVM();
            return new CertVerifyVM { Found = true, Valid = c.Status == "Issued", Name = c.CandidateName, Course = c.CourseName, Number = c.CertificateNumber, Date = c.CertificateDate };
        }
    }
}
