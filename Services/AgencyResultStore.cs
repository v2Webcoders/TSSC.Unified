using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using TSSC.Unified.Models;

namespace TSSC.Unified.Services
{
    // Shared by the agency upload and the Assessment Team approval.
    // Candidate and attempt rules are the same as on the existing marks upload screen.
    public static class AgencyResultStore
    {
        // Which batches an agency uploads for. To include CSR later:  b.TemplateType == "Paid" || b.TemplateType == "CSR"
        public static readonly Expression<Func<Batch, bool>> AgencyUploads = b => b.TemplateType == "Paid";

        public static string Root(string contentRoot) => Path.Combine(contentRoot, "App_Data", "agency-results");

        public static IQueryable<Batch> Batches(AppdbContext db) =>
            db.Batches.Where(AssessmentRules.Ready).Where(AgencyUploads)
              .Where(b => b.AssessmentAgencyRefId != null && b.AssessmentScheduledDate != null);

        public static async Task<List<(int cid, string key, string name)>> ExpectedAsync(AppdbContext db, int batchId, int attempt)
        {
            var q = db.BatchCandidates.AsNoTracking().Where(x => x.BatchRecordId == batchId && x.SourceCandidateId != null);
            if (attempt == 1) q = q.Where(x => x.Status == "Enrolled");
            else
            {
                var again = db.BatchAssessmentResults
                    .Where(r => r.BatchRecordId == batchId && r.AttemptNo == attempt - 1 && (r.Result == "Fail" || r.Result == "Absent"))
                    .Select(r => r.CandidateId);
                q = q.Where(x => again.Contains(x.CandidateId));
            }
            return (await q.OrderBy(x => x.SourceCandidateId)
                    .Select(x => new { x.CandidateId, x.SourceCandidateId, x.Candidate!.CandidateName }).ToListAsync())
                .Select(x => (x.CandidateId, x.SourceCandidateId!, x.CandidateName)).ToList();
        }

        // 1 when there are no results; next attempt when someone failed or was absent; otherwise null (nothing to upload)
        public static async Task<int?> NextAttemptAsync(AppdbContext db, int batchId)
        {
            var max = await db.BatchAssessmentResults.Where(r => r.BatchRecordId == batchId)
                .Select(r => (int?)r.AttemptNo).MaxAsync() ?? 0;
            if (max == 0) return 1;
            var again = await db.BatchAssessmentResults.AnyAsync(r =>
                r.BatchRecordId == batchId && r.AttemptNo == max && (r.Result == "Fail" || r.Result == "Absent"));
            return again ? max + 1 : null;
        }

        public static (string full, bool ok) Resolve(string root, string rel)
        {
            var r = Path.GetFullPath(root);
            var full = Path.GetFullPath(Path.Combine(r, rel));
            return (full, full.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(full));
        }

        public static string ContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".pdf" => "application/pdf", ".jpg" or ".jpeg" => "image/jpeg", ".png" => "image/png",
            ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", _ => "application/octet-stream"
        };
    }
}
