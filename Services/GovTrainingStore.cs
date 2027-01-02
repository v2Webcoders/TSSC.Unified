using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Services
{
    // Shared reads for the PIA training and grievance screens.
    public static class GovTrainingStore
    {
        public static readonly string[] RaisedByOptions = { "Candidate", "Trainer", "Training Partner", "Other" };
        public static readonly string[] GrievanceStatuses = { "Open", "In Progress", "Closed" };

        // shows an import error without depending on the property names of ImportError
        public static string ErrorText(object error) =>
            string.Join(" | ", JsonSerializer.SerializeToElement(error).EnumerateObject()
                .Select(p => p.Value.ToString()).Where(v => v != "" && v != "0"));

        public static async Task<GovTrainingPageVM> PageAsync(AppdbContext db, PiaBatchVM batch)
        {
            var vm = new GovTrainingPageVM { Batch = batch };
            var id = ("@b", (object?)batch.Id);

            await db.QueryAsync(@"SELECT b.TrainerRegistrationId, t.CandidateName, b.TrainingSubmittedOn, b.TrainingCompletedOn, b.TrainingReturnRemarks, b.TrainingCompletionRemarks
                    FROM dbo.Batches b LEFT JOIN dbo.TrainerRegistration t ON t.Id = b.TrainerRegistrationId WHERE b.Id = @b",
                r =>
                {
                    vm.TrainerId = r.IsDBNull(0) ? null : Convert.ToInt32(r.GetValue(0)); vm.TrainerName = r.Str(1);
                    vm.SubmittedOn = r.Date(2); vm.CompletedOn = r.Date(3); vm.ReturnRemarks = r.Str(4); vm.TpRemarks = r.Str(5);
                    return 0;
                }, id);

            vm.Uploads = await db.QueryAsync("SELECT Id, FileName, UploadedOn, UploadedBy, MarkedRows, IsCurrent FROM dbo.BatchAttendanceUploads WHERE BatchRecordId = @b ORDER BY UploadedOn DESC",
                r => new GovAttendanceUploadVM { Id = r.GetInt32(0), FileName = r.Str(1) ?? "", UploadedOn = r.GetDateTime(2), UploadedBy = r.Str(3), Marked = r.IsDBNull(4) ? 0 : r.GetInt32(4), IsCurrent = !r.IsDBNull(5) && r.GetBoolean(5) }, id);

            vm.Candidates = await db.QueryAsync(@"SELECT c.SourceCandidateId, c.CandidateName, COUNT(a.Id),
                        SUM(CASE WHEN a.Status = 'Present' THEN 1 ELSE 0 END), SUM(CASE WHEN a.Status = 'Leave' THEN 1 ELSE 0 END)
                    FROM dbo.BatchCandidates bc JOIN dbo.Candidates c ON c.Id = bc.CandidateId
                    LEFT JOIN dbo.BatchAttendance a ON a.BatchCandidateId = bc.Id AND a.BatchRecordId = bc.BatchRecordId
                    WHERE bc.BatchRecordId = @b AND bc.Status = 'Enrolled'
                    GROUP BY bc.Id, c.SourceCandidateId, c.CandidateName ORDER BY c.SourceCandidateId",
                r => new GovAttendanceRowVM { CandidateId = r.Str(0), Name = r.Str(1) ?? "", Marked = Convert.ToInt32(r.GetValue(2)), Present = r.IsDBNull(3) ? 0 : Convert.ToInt32(r.GetValue(3)), Leave = r.IsDBNull(4) ? 0 : Convert.ToInt32(r.GetValue(4)) }, id);

            if (batch.StartDate.HasValue && batch.EndDate.HasValue)
            {
                var subs = await db.BatchWeeklySubmissions.AsNoTracking().Include(s => s.Media).Where(s => s.BatchRecordId == batch.Id).ToListAsync();
                foreach (var w in WeeklyTrainingHelper.Weeks(batch.StartDate.Value, batch.EndDate.Value))
                    vm.Weeks.Add(new GovWeekVM
                    {
                        WeekNo = w.WeekNo, Start = w.Start, End = w.End, IsOpen = w.IsOpen,
                        Media = subs.Where(s => s.WeekNo == w.WeekNo).SelectMany(s => s.Media).OrderBy(m => m.Id)
                            .Select(m => new GovMediaVM { Id = m.Id, Type = m.MediaType, Name = m.OriginalName, Url = m.Url }).ToList()
                    });
            }
            return vm;
        }

        public static Task<List<GovGrievanceVM>> GrievancesAsync(AppdbContext db, int? tpId) =>
            db.QueryAsync(@"SELECT g.Id, b.BatchId, g.RaisedBy, g.ComplainantName, g.Subject, g.Details, g.Status, g.ActionTaken, g.CreatedOn
                    FROM dbo.GovGrievances g JOIN dbo.Batches b ON b.Id = g.BatchRecordId
                    WHERE (@tp IS NULL OR b.TPId = @tp) ORDER BY g.Id DESC",
                r => new GovGrievanceVM { Id = r.GetInt32(0), BatchCode = r.GetString(1), RaisedBy = r.GetString(2), Name = r.GetString(3), Subject = r.GetString(4), Details = r.GetString(5), Status = r.GetString(6), ActionTaken = r.Str(7), CreatedOn = r.GetDateTime(8) },
                ("@tp", tpId));

        // returns an error message, or null when saved
        public static async Task<string?> AddGrievanceAsync(AppdbContext db, int batchId, string? raisedBy, string? name, string? subject, string? details, string? by)
        {
            name = name?.Trim(); subject = subject?.Trim(); details = details?.Trim();
            if (!RaisedByOptions.Contains(raisedBy) || string.IsNullOrEmpty(name) || string.IsNullOrEmpty(subject) || string.IsNullOrEmpty(details))
                return "Fill all the complaint fields.";
            if (name.Length > 150 || subject.Length > 200 || details.Length > 2000) return "A field is too long.";
            await db.ExecAsync("INSERT INTO dbo.GovGrievances (BatchRecordId, RaisedBy, ComplainantName, Subject, Details, CreatedBy) VALUES (@b, @r, @n, @s, @d, @u)",
                ("@b", batchId), ("@r", raisedBy), ("@n", name), ("@s", subject), ("@d", details), ("@u", by));
            return null;
        }
    }
}
