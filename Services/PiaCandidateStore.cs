using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using QUIZAPP;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Services
{
    // Shared database access for the PIA candidate screens (TP upload and Gov Projects Team approval).
    public static class PiaCandidateStore
    {
        public const string Pending = "Pending", Returned = "Returned", Approved = "Enrolled";   // BatchCandidates.Status

        private const string BatchSql = @"SELECT b.Id, b.ProjectId, b.BatchId, p.ProjectName, j.JobRoleTitle, b.ExternalTPName, b.ExternalTCName, b.State, b.StartDate, b.EndDate,
                ISNULL(b.EnrolledCandidates, 0), b.TPId, t.OrganizationName,
                (SELECT COUNT(*) FROM dbo.BatchCandidates x WHERE x.BatchRecordId = b.Id AND x.Status = 'Pending'),
                (SELECT COUNT(*) FROM dbo.BatchCandidates x WHERE x.BatchRecordId = b.Id AND x.Status = 'Enrolled'),
                (SELECT COUNT(*) FROM dbo.BatchCandidates x WHERE x.BatchRecordId = b.Id AND x.Status = 'Returned')
            FROM dbo.Batches b
            JOIN dbo.GovProjectSetups gs ON gs.ProjectId = b.ProjectId AND gs.Status = 'Ready' AND gs.Mode = 'TrainingAndAssessment'
            LEFT JOIN dbo.AdminProjects p ON p.ProjectId = b.ProjectId
            LEFT JOIN dbo.JobRoles j ON j.Id = b.JobRoleId
            LEFT JOIN dbo.TPRegistrations t ON t.Id = b.TPId
            WHERE b.TemplateType = 'Government'";

        public static Task<List<PiaBatchVM>> BatchesAsync(AppdbContext db, int? tpId = null, int? batchId = null) =>
            db.QueryAsync(BatchSql + " AND (@tp IS NULL OR b.TPId = @tp) AND (@id IS NULL OR b.Id = @id) ORDER BY b.Id DESC",
                r => new PiaBatchVM
                {
                    Id = r.GetInt32(0), ProjectId = r.GetInt32(1), BatchId = r.GetString(2), ProjectName = r.Str(3), JobRole = r.Str(4), TpText = r.Str(5), TC = r.Str(6), State = r.Str(7),
                    StartDate = r.Date(8), EndDate = r.Date(9), Enrolled = Convert.ToInt32(r.GetValue(10)), TpId = r.IsDBNull(11) ? null : Convert.ToInt32(r.GetValue(11)), TpName = r.Str(12),
                    Pending = Convert.ToInt32(r.GetValue(13)), Approved = Convert.ToInt32(r.GetValue(14)), Returned = Convert.ToInt32(r.GetValue(15))
                }, ("@tp", tpId), ("@id", batchId));

        public static async Task<List<PiaCandidateVM>> CandidatesAsync(AppdbContext db, int batchId)
        {
            var cols = PiaCandidateFormat.Columns.Where(c => c.Db != null).ToList();
            var sql = "SELECT bc.Id, c.SourceCandidateId, c.CandidateName, c.Gender, c.DOB, c.MobileNumber, c.Email, c.Qualification, c.State, c.District, bc.Status, bc.Remarks, cp.AadhaarLast4, "
                    + string.Join(", ", cols.Select(c => "cp." + c.Db))     // column names come from the fixed list in PiaCandidateFormat
                    + @" FROM dbo.BatchCandidates bc JOIN dbo.Candidates c ON c.Id = bc.CandidateId LEFT JOIN dbo.CandidateProfiles cp ON cp.CandidateId = c.Id
                         WHERE bc.BatchRecordId = @b ORDER BY c.SourceCandidateId";
            return await db.QueryAsync(sql, r =>
            {
                var vm = new PiaCandidateVM
                {
                    LinkId = r.GetInt32(0), CandidateId = r.Str(1), Name = r.Str(2) ?? "", Gender = r.Str(3), DOB = r.Date(4), Mobile = r.Str(5), Email = r.Str(6),
                    Education = r.Str(7), State = r.Str(8), District = r.Str(9), Status = r.Str(10) ?? "", Note = r.Str(11)
                };
                if (r.Str(12) is string a) vm.Profile["Aadhaar"] = "XXXX XXXX " + a.Trim();
                for (int i = 0; i < cols.Count; i++) if (r.Str(13 + i) is string v && v != "") vm.Profile[cols[i].Header] = v;
                return vm;
            }, ("@b", batchId));
        }

        public static Task LogAsync(AppdbContext db, int batchId, string action, string? note, string? by) =>
            db.ExecAsync("INSERT INTO dbo.GovCandidateLogs (BatchRecordId, Action, Note, ActionBy) VALUES (@b, @a, @n, @u)", ("@b", batchId), ("@a", action), ("@n", note), ("@u", by));

        // ----- small ADO helpers -----
        public static string? Str(this DbDataReader r, int i) => r.IsDBNull(i) ? null : Convert.ToString(r.GetValue(i));
        public static DateTime? Date(this DbDataReader r, int i) => r.IsDBNull(i) ? null : Convert.ToDateTime(r.GetValue(i));

        private static DbCommand Command(AppdbContext db, DbConnection conn, string sql, (string, object?)[] ps)
        {
            var cmd = conn.CreateCommand();
            cmd.CommandText = sql; cmd.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
            foreach (var (n, v) in ps) { var p = cmd.CreateParameter(); p.ParameterName = n; p.Value = v ?? DBNull.Value; cmd.Parameters.Add(p); }
            return cmd;
        }

        public static async Task<List<T>> QueryAsync<T>(this AppdbContext db, string sql, Func<DbDataReader, T> map, params (string, object?)[] ps)
        {
            var conn = db.Database.GetDbConnection();
            bool opened = conn.State != ConnectionState.Open;
            if (opened) await conn.OpenAsync();
            try
            {
                await using var cmd = Command(db, conn, sql, ps);
                var list = new List<T>();
                await using var rd = await cmd.ExecuteReaderAsync();
                while (await rd.ReadAsync()) list.Add(map(rd));
                return list;
            }
            finally { if (opened) await conn.CloseAsync(); }
        }

        public static async Task<int> ExecAsync(this AppdbContext db, string sql, params (string, object?)[] ps)
        {
            var conn = db.Database.GetDbConnection();
            bool opened = conn.State != ConnectionState.Open;
            if (opened) await conn.OpenAsync();
            try { await using var cmd = Command(db, conn, sql, ps); return await cmd.ExecuteNonQueryAsync(); }
            finally { if (opened) await conn.CloseAsync(); }
        }
    }
}
