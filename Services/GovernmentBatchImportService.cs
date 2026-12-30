using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using TSSC.Unified.Models;
// using TSSC.Unified.Data;   // namespace of AppdbContext

namespace TSSC.Unified.Services;

public sealed record GovRowIssue(int Row, string BatchId, string Kind, string Column, string Message);

public sealed class GovernmentImportResult
{
    public int TotalRows { get; set; }
    public int Created { get; set; }
    public int Updated { get; set; }
    public List<GovRowIssue> Issues { get; } = new();        // rows that were NOT imported
    public List<string> FileErrors { get; } = new();         // whole file rejected
    public bool FileRejected => FileErrors.Count > 0;
    public int NotImported => Issues.Select(i => i.Row).Distinct().Count();

    // in GovernmentImportResult, add:
    public int? LogId { get; set; }
}

public interface IGovernmentBatchImportService
{
    Task<GovernmentImportResult> ImportAsync(IFormFile file, string adminUserId, CancellationToken ct = default);
}

public class GovernmentBatchImportService : IGovernmentBatchImportService
{
    public const string GovernmentType = "Government";
    private const int MaxRows = 5000;

    // Exact template headers (the import matches them after trimming and removing line breaks)
    public static readonly string[] TemplateHeaders =
    {
        "S.No","Tracker Source","Scheme(PMKVY/NON-PMKVY)","Scheme/Program/Model","Sub Scheme","Batch ID",
        "Job Role - (QP Code)","Batch Type","Batch Size","Batch Start Date","Batch End Date","TP Name","TC Name",
        "State","Enrolled Candidates","Assessment Agency Name (AA ID)","TP Spoc Name","TP Spoc Email Id",
        "TP Spoc Mobile No","Aligned Status\nYes/No","Batch Received Date","Assigned Date","Rate ","Amount",
        "Manager ","Current status","Assessment Status\nYes/No","Actual Assessment Date"
    };

    private static readonly string[] Keys =
    {
        "SNo","TrackerSource","SchemeType","SchemeProgramModel","SubScheme","BatchId","JobRole","BatchType","BatchSize",
        "StartDate","EndDate","TpName","TcName","State","Enrolled","Agency","SpocName","SpocEmail","SpocMobile",
        "Aligned","Received","Assigned","Rate","Amount","Manager","CurrentStatus","Assessed","AssessmentDate"
    };

    private static readonly string[] DateFormats = { "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy" };
    private static readonly Regex QpRegex = new(@"\(\s*([A-Za-z]{2,8})\s*/\s*([A-Za-z]\s*\d{3,5})\s*\)", RegexOptions.Compiled);
    private static readonly Regex AgencyRegex = new(@"^(.*?)\s*\(([^()]*)\)\s*$", RegexOptions.Compiled);
    private static readonly EmailAddressAttribute EmailCheck = new();

    private static readonly Dictionary<string, int> MaxLen = new()
    {
        ["TrackerSource"] = 200,
        ["SchemeType"] = 30,
        ["SchemeProgramModel"] = 200,
        ["SubScheme"] = 200,
        ["BatchId"] = 50,
        ["JobRole"] = 200,
        ["BatchType"] = 100,
        ["TpName"] = 200,
        ["TcName"] = 200,
        ["State"] = 100,
        ["SpocName"] = 200,
        ["SpocEmail"] = 200,
        ["SpocMobile"] = 20,
        ["Manager"] = 200,
        ["CurrentStatus"] = 100,
    };

    private readonly AppdbContext _context;
    public GovernmentBatchImportService(AppdbContext context) => _context = context;

    /// <summary>Single place for the lock rule. Phase 2 (assessment) can extend it.</summary>
    public static bool IsLockedForUpload(Batch b) =>
        b.AssessmentAgencyRefId.HasValue || b.IsAssessmentCompleted == true || b.ActualAssessmentDate.HasValue || b.Status == "Rejected" || b.Status == "Completed";

    private sealed class GovRow
    {
        public int Row; public string BatchId = "";
        public string? TrackerSource, SchemeType, SchemeProgramModel, SubScheme, JobRoleText, BatchType, TpName, TcName,
            State, SpocName, SpocEmail, SpocMobile, Manager, CurrentStatus, AgencyName, AgencyAaId;
        public int? BatchSize, Enrolled;
        public DateTime StartDate, EndDate; public DateTime? Received, Assigned, AssessmentDate;
        public decimal? Rate, Amount; public bool? Aligned, Assessed;
        public List<string> QpCandidates = new();
    }

    public async Task<GovernmentImportResult> ImportAsync(IFormFile file, string adminUserId, CancellationToken ct = default)
    {
        var result = new GovernmentImportResult();
        var parsed = new List<GovRow>();

        // ---------------------------------------------------------------- read + validate
        try
        {
            using var stream = file.OpenReadStream();
            using var wb = new XLWorkbook(stream);
            var ws = wb.Worksheets.First();

            var headerMap = new Dictionary<string, int>();
            var raw = new Dictionary<string, string>();
            var lastCol = ws.Row(1).LastCellUsed()?.Address.ColumnNumber ?? 0;
            for (var c = 1; c <= lastCol; c++)
            {
                var h = ws.Cell(1, c).GetString();
                if (string.IsNullOrWhiteSpace(h)) continue;
                var key = Norm(h);
                raw[key] = h.Replace("\n", " ").Trim();
                if (!headerMap.TryAdd(key, c)) result.FileErrors.Add($"Duplicate column '{raw[key]}'.");
            }
            var known = TemplateHeaders.Select(Norm).ToHashSet();
            foreach (var k in headerMap.Keys.Where(k => !known.Contains(k)))
                result.FileErrors.Add($"Unexpected column '{raw[k]}'. Please download and use the latest Government template.");
            foreach (var h in TemplateHeaders.Skip(1).Where(h => !headerMap.ContainsKey(Norm(h))))
                result.FileErrors.Add($"Required column '{h.Replace("\n", " ").Trim()}' is missing.");
            if (result.FileRejected) return await FinishAsync(result, file, adminUserId, ct);

            int Col(string key) => headerMap[Norm(TemplateHeaders[Array.IndexOf(Keys, key)])];

            var lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (var r = 2; r <= lastRow; r++)
            {
                if (Keys.Where(k => k != "SNo").All(k => ws.Cell(r, Col(k)).IsEmpty())) continue;   // blank row
                if (++result.TotalRows > MaxRows)
                {
                    result.FileErrors.Add($"The file has more than {MaxRows} rows.");
                    return await FinishAsync(result, file, adminUserId, ct);
                }

                var g = new GovRow { Row = r };
                var bad = false;
                void Err(string column, string msg)
                { bad = true; result.Issues.Add(new GovRowIssue(r, g.BatchId, "Error", column, msg)); }

                // text columns
                string? T(string key, string label)
                {
                    var v = ReadText(ws.Cell(r, Col(key)));
                    if (v != null && MaxLen.TryGetValue(key, out var max) && v.Length > max)
                    { Err(label, $"Maximum {max} characters."); return null; }
                    return v;
                }

                g.BatchId = ReadText(ws.Cell(r, Col("BatchId"))) ?? "";
                if (g.BatchId == "") Err("Batch ID", "Required.");
                else if (g.BatchId.Length > 50) Err("Batch ID", "Maximum 50 characters.");
                else if (!seen.Add(g.BatchId)) Err("Batch ID", $"Duplicate Batch ID '{g.BatchId}' in the file.");

                g.TrackerSource = T("TrackerSource", "Tracker Source");
                g.SchemeType = T("SchemeType", "Scheme(PMKVY/NON-PMKVY)");
                g.SchemeProgramModel = T("SchemeProgramModel", "Scheme/Program/Model");
                g.SubScheme = T("SubScheme", "Sub Scheme");
                g.BatchType = T("BatchType", "Batch Type");
                g.TpName = T("TpName", "TP Name");
                g.TcName = T("TcName", "TC Name");
                g.State = T("State", "State");
                g.SpocName = T("SpocName", "TP Spoc Name");
                g.SpocMobile = T("SpocMobile", "TP Spoc Mobile No");
                g.Manager = T("Manager", "Manager");
                g.CurrentStatus = T("CurrentStatus", "Current status");

                g.SpocEmail = T("SpocEmail", "TP Spoc Email Id");
                if (g.SpocEmail != null && !EmailCheck.IsValid(g.SpocEmail)) Err("TP Spoc Email Id", "Invalid email address.");

                // job role
                g.JobRoleText = T("JobRole", "Job Role - (QP Code)");
                if (g.JobRoleText == null) { if (!bad || true) Err("Job Role - (QP Code)", "Required."); }
                else
                {
                    g.QpCandidates = Regex.Matches(g.JobRoleText, @"\(([^()]+)\)")
                        .Select(m => Regex.Replace(m.Groups[1].Value, @"\s+", "").ToUpperInvariant())
                        .ToList();
                    if (g.QpCandidates.Count == 0)
                        Err("Job Role - (QP Code)", "QP code not found in brackets, for example (TEL/Q4202).");
                }

                // agency (missing or NA is allowed)
                var agencyText = ReadText(ws.Cell(r, Col("Agency")));
                if (agencyText != null)
                {
                    var am = AgencyRegex.Match(agencyText);
                    var name = (am.Success ? am.Groups[1].Value : agencyText).Trim();
                    var aaId = am.Success ? am.Groups[2].Value.Trim() : null;
                    if (!IsNa(name)) g.AgencyName = name;
                    if (aaId != null && !IsNa(aaId) && aaId.Length > 0) g.AgencyAaId = aaId.Length > 100 ? aaId[..100] : aaId;
                    if (g.AgencyName != null && g.AgencyName.Length > 200) Err("Assessment Agency Name (AA ID)", "Maximum 200 characters.");
                }

                // numbers
                var (bs, bsBad) = ReadInt(ws.Cell(r, Col("BatchSize"))); if (bsBad) Err("Batch Size", "Must be a whole number."); g.BatchSize = bs;
                var (en, enBad) = ReadInt(ws.Cell(r, Col("Enrolled"))); if (enBad) Err("Enrolled Candidates", "Must be a whole number."); g.Enrolled = en;
                //var (rate, rBad) = ReadDecimal(ws.Cell(r, Col("Rate"))); if (rBad) Err("Rate", "Must be a number."); g.Rate = rate;
                //var (amt, aBad) = ReadDecimal(ws.Cell(r, Col("Amount"))); if (aBad) Err("Amount", "Must be a number."); g.Amount = amt;
                var (rate, rBad) = ReadDecimal(ws.Cell(r, Col("Rate")));
                if (rBad || rate < 0) Err("Rate", "Must be a number, 0 or more."); g.Rate = rate;

                var (amt, aBad) = ReadDecimal(ws.Cell(r, Col("Amount")));
                if (aBad || amt < 0) Err("Amount", "Must be a number, 0 or more."); g.Amount = amt;

                // yes / no
                var (al, alBad) = ReadYesNo(ws.Cell(r, Col("Aligned"))); if (alBad) Err("Aligned Status", "Use Yes or No."); g.Aligned = al;
                var (asd, asBad) = ReadYesNo(ws.Cell(r, Col("Assessed"))); if (asBad) Err("Assessment Status", "Use Yes or No."); g.Assessed = asd;

                // dates
                var (sd, sdBad) = ReadDate(ws.Cell(r, Col("StartDate")));
                var (ed, edBad) = ReadDate(ws.Cell(r, Col("EndDate")));
                if (sdBad) Err("Batch Start Date", "Invalid date. Use dd/MM/yyyy."); else if (sd == null) Err("Batch Start Date", "Required.");
                if (edBad) Err("Batch End Date", "Invalid date. Use dd/MM/yyyy."); else if (ed == null) Err("Batch End Date", "Required.");
                if (sd != null && ed != null)
                {
                    g.StartDate = sd.Value.Date; g.EndDate = ed.Value.Date;
                    if (g.EndDate < g.StartDate) Err("Batch End Date", "End date cannot be earlier than the start date.");
                }
                var (rv, rvBad) = ReadDate(ws.Cell(r, Col("Received"))); if (rvBad) Err("Batch Received Date", "Invalid date. Use dd/MM/yyyy."); g.Received = rv?.Date;
                var (ag, agBad) = ReadDate(ws.Cell(r, Col("Assigned"))); if (agBad) Err("Assigned Date", "Invalid date. Use dd/MM/yyyy."); g.Assigned = ag?.Date;
                var (ad, adBad) = ReadDate(ws.Cell(r, Col("AssessmentDate"))); if (adBad) Err("Actual Assessment Date", "Invalid date. Use dd/MM/yyyy."); g.AssessmentDate = ad?.Date;

                if (!bad) parsed.Add(g);
            }
        }
        catch (Exception)
        {
            result.FileErrors.Add("The Excel file could not be read. Please check its format.");
            return await FinishAsync(result, file, adminUserId, ct);
        }

        if (parsed.Count == 0) return await FinishAsync(result, file, adminUserId, ct);

        // ---------------------------------------------------------------- masters
        var today = DateTime.Today;
        var roles = (await _context.JobRoles.AsNoTracking()
                .Where(j => j.Status == "Approved" && j.IsActive && (j.ValidTo == null || j.ValidTo >= today))
                .Select(j => new { j.Id, j.QPCode, j.ValidFrom }).ToListAsync(ct))
            .GroupBy(j => Regex.Replace(j.QPCode ?? "", @"\s+", "").ToUpperInvariant())
            .ToDictionary(x => x.Key, x => x.OrderByDescending(j => j.ValidFrom).First().Id);

        var agencies = (await _context.AssessmentAgency.AsNoTracking()
                .Where(a => a.IsActive).Select(a => new { a.Id, a.AgencyName }).ToListAsync(ct))
            .GroupBy(a => NormName(a.AgencyName)).ToDictionary(x => x.Key, x => x.First());

        var existing = new Dictionary<string, Batch>(StringComparer.OrdinalIgnoreCase);
        foreach (var chunk in parsed.Select(p => p.BatchId).Chunk(1000))
            foreach (var b in await _context.Batches.Where(b => chunk.Contains(b.BatchId)).ToListAsync(ct))
                existing[b.BatchId] = b;

        // ---------------------------------------------------------------- apply
        var now = DateTime.UtcNow;
        foreach (var g in parsed)
        {
            void Skip(string column, string msg) => result.Issues.Add(new GovRowIssue(g.Row, g.BatchId, "Skipped", column, msg));

            var skip = false;
            int jobRoleId = 0;
            var matchedQp = g.QpCandidates.FirstOrDefault(t => roles.ContainsKey(t));
            if (matchedQp == null)
            {
                Skip("Job Role - (QP Code)",
                    $"No code in brackets ({string.Join(", ", g.QpCandidates)}) was found among approved, active job roles.");
                skip = true;
            }
            else jobRoleId = roles[matchedQp];

            int? agencyRefId = null; string? agencyName = null;
            if (g.AgencyName != null)
            {
                if (agencies.TryGetValue(NormName(g.AgencyName), out var ag)) { agencyRefId = ag.Id; agencyName = ag.AgencyName; }
                else { Skip("Assessment Agency Name (AA ID)", $"Assessment agency '{g.AgencyName}' was not found in the master."); skip = true; }
            }

            existing.TryGetValue(g.BatchId, out var batch);
            if (batch != null && !skip)
            {
                if (!string.Equals(batch.TemplateType, GovernmentType, StringComparison.OrdinalIgnoreCase))
                { Skip("Batch ID", "This Batch ID belongs to a CSR/Paid batch and cannot be updated by the Government upload."); skip = true; }
                else if (IsLockedForUpload(batch))
                { 
                    Skip("Batch ID", "Batch is already allocated or assessed or rejected and cannot be updated by upload. Use Edit."); 
                    skip = true; 
                }
            }
            if (skip) continue;

            var isNew = batch == null;
            if (isNew)
            {
                batch = new Batch
                {
                    BatchId = g.BatchId,
                    TemplateType = GovernmentType,
                    Status = "Approved",
                    ApprovedOn = now,
                    ApprovedByUserId = null,
                    ApprovalRemarks = "Auto-approved",
                    CreatedByUserId = adminUserId,
                    CreatedOn = now
                };
                _context.Batches.Add(batch);
            }
            else { batch!.UpdatedOn = now; batch.UpdatedByUserId = adminUserId; }

            batch!.TrackerSource = g.TrackerSource;
            batch.GovernmentSchemeType = g.SchemeType;
            batch.SchemeProgramModel = g.SchemeProgramModel;
            batch.ExternalSchemeName = g.SchemeProgramModel;
            batch.SubScheme = g.SubScheme;
            batch.JobRoleId = jobRoleId;
            batch.ExternalJobRoleName = g.JobRoleText;
            batch.GovernmentBatchType = g.BatchType;
            batch.BatchSize = g.BatchSize;
            batch.StartDate = g.StartDate;
            batch.EndDate = g.EndDate;
            batch.ExternalTPName = g.TpName;
            batch.ExternalTCName = g.TcName;
            batch.State = g.State;
            batch.EnrolledCandidates = g.Enrolled;
            batch.AssessmentAgencyRefId = agencyRefId;
            batch.AssessmentAgencyName = agencyName;
            batch.AssessmentAgencyId = g.AgencyAaId;
            batch.TPSpocName = g.SpocName;
            batch.TPSpocEmail = g.SpocEmail;
            batch.TPSpocMobile = g.SpocMobile;
            batch.IsAligned = g.Aligned;
            batch.BatchReceivedDate = g.Received;
            batch.AssignedDate = g.Assigned;
            batch.Rate = g.Rate;
            batch.Amount = g.Amount;
            batch.Manager = g.Manager;
            batch.CurrentStatus = g.CurrentStatus;
            batch.IsAssessmentCompleted = g.Assessed;
            batch.ActualAssessmentDate = g.AssessmentDate;

            if (isNew) result.Created++; else result.Updated++;
        }

        try { await _context.SaveChangesAsync(ct); }
        catch (Exception)
        {
            _context.ChangeTracker.Clear();
            result.Created = 0; result.Updated = 0;
            result.FileErrors.Add("The batches could not be saved because of a database error. Nothing was imported.");
        }
        return await FinishAsync(result, file, adminUserId, ct);
    }

    // ------------------------------------------------------------------ audit log
    private async Task<GovernmentImportResult> FinishAsync(GovernmentImportResult result, IFormFile file, string userId, CancellationToken ct)
    {
        try
        {
            _context.ChangeTracker.Clear();
            var imported = result.Created + result.Updated;
            var status = result.FileRejected ? "Failed"
                       : result.Issues.Count == 0 ? "Success"
                       : imported > 0 ? "Partial" : "Failed";
            var lines = result.FileErrors.Select(e => "File | " + e)
                .Concat(result.Issues.Select(i => $"Row {i.Row} | {i.BatchId} | {i.Kind} | {i.Column} | {i.Message}"));
            _context.BatchUploadLogs.Add(new BatchUploadLog
            {
                BatchRecordId = null,
                TemplateType = GovernmentType,
                FileName = Path.GetFileName(file.FileName),
                UploadedByUserId = userId,
                TotalRows = result.TotalRows,
                SuccessRows = imported,
                FailedRows = result.NotImported,
                Status = status,
                ErrorReport = string.Join(Environment.NewLine, lines)
            });
            // in FinishAsync, replace the Add/SaveChanges lines with:
            var log = new BatchUploadLog
            {
                BatchRecordId = null,
                TemplateType = GovernmentType,
                FileName = Path.GetFileName(file.FileName),
                UploadedByUserId = userId,
                TotalRows = result.TotalRows,
                SuccessRows = imported,
                FailedRows = result.NotImported,
                Status = status,
                ErrorReport = string.Join(Environment.NewLine, lines)
            };
            _context.BatchUploadLogs.Add(log);
            await _context.SaveChangesAsync(ct);
            result.LogId = log.Id;
        }
        catch { /* never hide the import result because the log failed */ }
        return result;
    }

    // ------------------------------------------------------------------ helpers
    private static string Norm(string s) => Regex.Replace(s.Replace("*", ""), @"\s+", " ").Trim().ToLowerInvariant();
    private static string NormName(string s) => Regex.Replace(s ?? "", @"\s+", " ").Trim().ToLowerInvariant();
    private static bool IsNa(string? s) => string.IsNullOrWhiteSpace(s) ||
        s.Trim().Equals("NA", StringComparison.OrdinalIgnoreCase) || s.Trim().Equals("N/A", StringComparison.OrdinalIgnoreCase);

    private static string? ReadText(IXLCell cell)
    {
        if (cell.IsEmpty()) return null;
        var s = cell.DataType switch
        {
            XLDataType.Number => ((decimal)cell.GetDouble()).ToString(CultureInfo.InvariantCulture),
            XLDataType.DateTime => cell.GetDateTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            _ => cell.GetString()
        };
        s = s?.Trim();
        return IsNa(s) ? null : s;
    }

    private static (DateTime? Value, bool Invalid) ReadDate(IXLCell cell)
    {
        if (cell.IsEmpty()) return (null, false);
        if (cell.DataType == XLDataType.DateTime) return (cell.GetDateTime(), false);
        if (cell.DataType == XLDataType.Number)
        { try { return (DateTime.FromOADate(cell.GetDouble()), false); } catch { return (null, true); } }
        var s = cell.GetString().Trim();
        if (IsNa(s)) return (null, false);
        return DateTime.TryParseExact(s, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? (d, false) : (null, true);
    }

    private static (decimal? Value, bool Invalid) ReadDecimal(IXLCell cell)
    {
        if (cell.IsEmpty()) return (null, false);
        if (cell.DataType == XLDataType.Number) return ((decimal)cell.GetDouble(), false);
        var s = cell.GetString().Trim().Replace(",", "");
        if (IsNa(s)) return (null, false);
        return decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) ? (n, false) : (null, true);
    }

    private static (int? Value, bool Invalid) ReadInt(IXLCell cell)
    {
        var (d, bad) = ReadDecimal(cell);
        if (bad) return (null, true);
        if (d == null) return (null, false);
        return d >= 0 && d == Math.Truncate(d.Value) && d <= int.MaxValue ? ((int)d, false) : (null, true);
    }

    private static (bool? Value, bool Invalid) ReadYesNo(IXLCell cell)
    {
        var s = ReadText(cell);
        if (s == null) return (null, false);
        return s.ToLowerInvariant() switch
        {
            "yes" or "y" or "true" or "1" => (true, false),
            "no" or "n" or "false" or "0" => (false, false),
            _ => (null, true)
        };
    }
}