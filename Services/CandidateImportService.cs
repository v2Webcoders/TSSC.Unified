using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using TSSC.Unified.Models;
// using TSSC.Unified.Data;   // <- namespace of AppdbContext

namespace TSSC.Unified.Services;

public sealed record ImportError(int Row, string Column, string Message);
public sealed record ParsedCandidateRow(int RowNumber, CandidateExcelRow Data);

public sealed class CandidateParseResult
{
    public List<ParsedCandidateRow> Rows { get; } = new();
    public List<ImportError> Errors { get; } = new();
    public bool Success => Errors.Count == 0 && Rows.Count > 0;
}

public sealed class CandidateSaveResult
{
    public List<ImportError> Errors { get; } = new();
    public int NewCandidates { get; set; }
    public int ReusedCandidates { get; set; }
    public int EnrollmentsAdded { get; set; }
    public int EnrollmentsUpdated { get; set; }
    public int EnrollmentsRemoved { get; set; }
}

public interface ICandidateImportService
{
    /// <summary>Reads and validates the file. Does not touch the database.</summary>
    CandidateParseResult Parse(IFormFile file, string templateType, string expectedBatchId);

    /// <summary>
    /// Writes candidates and enrollments for a batch that already has an Id.
    /// The caller owns the transaction. Returns Errors (and writes nothing) on identity conflicts.
    /// </summary>
    Task<CandidateSaveResult> SaveAsync(Batch batch, string templateType,
        IReadOnlyList<ParsedCandidateRow> rows, bool removeMissing, CancellationToken ct = default);

    /// <summary>Single place for the replace guard (certificates etc. will be added later).</summary>
    Task<(bool Allowed, string? Reason)> CanReplaceCandidatesAsync(int batchRecordId, CancellationToken ct = default);
}

public class CandidateImportService : ICandidateImportService
{
    private const int MaxErrors = 500;
    private static readonly string[] DateFormats = { "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy" };
    private static readonly Regex MobileRegex = new(@"^\+?\d{10,15}$", RegexOptions.Compiled);
    private static readonly EmailAddressAttribute EmailCheck = new();

    private static readonly Dictionary<string, PropertyInfo> RowProps =
        typeof(CandidateExcelRow).GetProperties().ToDictionary(p => p.Name);

    // Max lengths from the database columns
    private static readonly Dictionary<string, int> MaxLen = new()
    {
        [nameof(CandidateExcelRow.CandidateId)] = 50,
        [nameof(CandidateExcelRow.ProgramId)] = 50,
        [nameof(CandidateExcelRow.BatchId)] = 50,
        [nameof(CandidateExcelRow.CandidateName)] = 200,
        [nameof(CandidateExcelRow.MobileNumber)] = 20,
        [nameof(CandidateExcelRow.Email)] = 200,
        [nameof(CandidateExcelRow.Qualification)] = 200,
        [nameof(CandidateExcelRow.State)] = 100,
        [nameof(CandidateExcelRow.District)] = 100,
        [nameof(CandidateExcelRow.EmployerName)] = 200,
        [nameof(CandidateExcelRow.CertificateNumber)] = 100,
        [nameof(CandidateExcelRow.ConsentOrRecordReference)] = 500,
        [nameof(CandidateExcelRow.Remarks)] = 1000,
    };

    private readonly AppdbContext _context;
    public CandidateImportService(AppdbContext context) => _context = context;

    // ------------------------------------------------------------------ PARSE
    public CandidateParseResult Parse(IFormFile file, string templateType, string expectedBatchId)
    {
        var result = new CandidateParseResult();
        var columns = BatchTemplateDefinitions.For(templateType);

        try
        {
            using var stream = file.OpenReadStream();
            using var wb = new XLWorkbook(stream);
            var ws = wb.Worksheets.FirstOrDefault(w =>
                         w.Name.Equals("Candidates", StringComparison.OrdinalIgnoreCase))
                     ?? wb.Worksheets.First();

            // ---- headers (row 1), matched by name, not position
            var headerMap = new Dictionary<string, int>();
            var lastCol = ws.Row(1).LastCellUsed()?.Address.ColumnNumber ?? 0;

            var rawNames = new Dictionary<string, string>();

            for (var c = 1; c <= lastCol; c++)
            {

                var raw = ws.Cell(1, c).GetString();
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var key = Norm(raw);
                rawNames[key] = raw.Replace("*", "").Trim();
                if (!headerMap.TryAdd(key, c))
                    result.Errors.Add(new(1, raw, $"Duplicate column '{raw.Trim()}'."));
                
            }

            var known = columns.Select(c => Norm(c.Header)).ToHashSet();
            foreach (var h in headerMap.Keys.Where(h => !known.Contains(h)))
                result.Errors.Add(new(1, h, $"Unexpected column '{h}'. Please download and use the latest {templateType} template."));
            foreach (var col in columns.Where(c => c.Required && !headerMap.ContainsKey(Norm(c.Header))))
                result.Errors.Add(new(1, col.Header, $"Required column '{col.Header}' is missing."));
            if (result.Errors.Count > 0) return result;

            // ---- data rows
            var lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var dataRows = 0;

            for (var r = 2; r <= lastRow; r++)
            {
                if (result.Errors.Count >= MaxErrors)
                {
                    result.Errors.Add(new(0, "", $"Too many errors. Showing the first {MaxErrors}. Fix them and upload again."));
                    break;
                }

                var present = columns.Where(c => headerMap.ContainsKey(Norm(c.Header)))
                                     .Select(c => ws.Cell(r, headerMap[Norm(c.Header)])).ToList();
                if (present.All(c => c.IsEmpty())) continue;          // skip blank rows

                if (++dataRows > BatchTemplateDefinitions.MaxDataRows)
                {
                    result.Errors.Add(new(r, "", $"The file has more than {BatchTemplateDefinitions.MaxDataRows} candidate rows."));
                    break;
                }

                var row = new CandidateExcelRow();
                var rowErrors = result.Errors.Count;

                foreach (var col in columns)
                {
                    if (!headerMap.TryGetValue(Norm(col.Header), out var colNo)) continue; // optional col absent
                    var cell = ws.Cell(r, colNo);
                    var label = col.Header;

                    switch (col.Kind)
                    {
                        case TemplateColumnKind.Date:
                            {
                                var (date, bad) = ReadDate(cell);
                                if (bad) { result.Errors.Add(new(r, label, "Invalid date. Use dd/MM/yyyy.")); break; }
                                if (date is null && col.Required) { result.Errors.Add(new(r, label, "Required.")); break; }
                                if (col.Key == nameof(CandidateExcelRow.DOB) && date is not null &&
                                    (date.Value.Date >= DateTime.Today || date.Value.Year < 1900))
                                { result.Errors.Add(new(r, label, "Date of birth is not valid.")); break; }
                                RowProps[col.Key].SetValue(row, date);
                                break;
                            }
                        case TemplateColumnKind.Decimal:
                            {
                                var (num, bad) = ReadDecimal(cell);
                                if (bad || (num is not null && (num < 0 || num > 100)))
                                { result.Errors.Add(new(r, label, "Enter a number between 0 and 100.")); break; }
                                if (num is null && col.Required) { result.Errors.Add(new(r, label, "Required.")); break; }
                                RowProps[col.Key].SetValue(row, num is null ? null : Math.Round(num.Value, 2));
                                break;
                            }
                        default:
                            {
                                var text = ReadText(cell);
                                if (text is null)
                                {
                                    if (col.Required) result.Errors.Add(new(r, label, "Required."));
                                    break;
                                }
                                if (MaxLen.TryGetValue(col.Key, out var max) && text.Length > max)
                                { result.Errors.Add(new(r, label, $"Maximum {max} characters.")); break; }

                                if (col.AllowedValues is { Length: > 0 })
                                {
                                    var match = col.AllowedValues.FirstOrDefault(v =>
                                        v.Equals(text, StringComparison.OrdinalIgnoreCase));
                                    if (match is null)
                                    { result.Errors.Add(new(r, label, $"'{text}' is not allowed. Use: {string.Join(", ", col.AllowedValues)}.")); break; }
                                    text = match;                       // canonical casing
                                }

                                if (col.Key == nameof(CandidateExcelRow.MobileNumber))
                                {
                                    text = text.Replace(" ", "").Replace("-", "");
                                    if (!MobileRegex.IsMatch(text))
                                    { result.Errors.Add(new(r, label, "Mobile number must be 10-15 digits.")); break; }
                                }
                                if (col.Key == nameof(CandidateExcelRow.Email) && !EmailCheck.IsValid(text))
                                { result.Errors.Add(new(r, label, "Invalid email address.")); break; }
                                if (col.Key == nameof(CandidateExcelRow.BatchId) &&
                                    !text.Equals(expectedBatchId, StringComparison.OrdinalIgnoreCase))
                                { result.Errors.Add(new(r, label, $"Batch ID '{text}' does not match '{expectedBatchId}'.")); break; }

                                RowProps[col.Key].SetValue(row, text);
                                break;
                            }
                    }
                }

                if (!string.IsNullOrEmpty(row.CandidateId) && !seenIds.Add(row.CandidateId))
                    result.Errors.Add(new(r, "Candidate ID", $"Duplicate Candidate ID '{row.CandidateId}' in the file."));

                if (result.Errors.Count == rowErrors)
                    result.Rows.Add(new ParsedCandidateRow(r, row));
            }

            if (result.Errors.Count == 0 && result.Rows.Count == 0)
                result.Errors.Add(new(0, "", "The file contains no candidate rows."));
        }
        catch (Exception)
        {
            result.Errors.Add(new(0, "", "The Excel file could not be read. Please check its format."));
        }

        return result;
    }

    // ------------------------------------------------------------------- SAVE
    public async Task<CandidateSaveResult> SaveAsync(Batch batch, string templateType,
        IReadOnlyList<ParsedCandidateRow> rows, bool removeMissing, CancellationToken ct = default)
    {
        var result = new CandidateSaveResult();
        var now = DateTime.UtcNow;

        // 1. Existing candidates, matched ONLY by SourceCandidateId
        var existing = new Dictionary<string, Candidate>(StringComparer.OrdinalIgnoreCase);
        foreach (var chunk in rows.Select(r => r.Data.CandidateId!).Chunk(1000))
        {
            var found = await _context.Candidates
                .Where(c => c.SourceCandidateId != null && chunk.Contains(c.SourceCandidateId))
                .ToListAsync(ct);
            foreach (var c in found) existing[c.SourceCandidateId!] = c;
        }

        // 2. Identity conflicts: same Candidate ID but different name, mobile or DOB
        foreach (var pr in rows)
        {
            var d = pr.Data;
            if (!existing.TryGetValue(d.CandidateId!, out var c)) continue;

            if (!string.Equals(c.CandidateName.Trim(), d.CandidateName.Trim(), StringComparison.OrdinalIgnoreCase))
                result.Errors.Add(new(pr.RowNumber, "Candidate Name",
                    $"Candidate ID '{d.CandidateId}' already exists with a different name."));
            if (!string.Equals(c.MobileNumber.Trim(), d.MobileNumber!.Trim(), StringComparison.Ordinal))
                result.Errors.Add(new(pr.RowNumber, "Mobile Number",
                    $"Candidate ID '{d.CandidateId}' already exists with a different mobile number."));
            if (c.DOB.HasValue && c.DOB.Value.Date != d.DOB!.Value.Date)
                result.Errors.Add(new(pr.RowNumber, "Date of Birth",
                    $"Candidate ID '{d.CandidateId}' already exists with a different date of birth."));
        }
        if (result.Errors.Count > 0) return result;               // nothing written yet

        // 3. Create new candidates / fill blanks on existing ones
        var map = new Dictionary<string, Candidate>(StringComparer.OrdinalIgnoreCase);
        foreach (var pr in rows)
        {
            var d = pr.Data;
            if (existing.TryGetValue(d.CandidateId!, out var c))
            {
                c.Email ??= d.Email;
                c.DOB ??= d.DOB;
                c.Gender ??= d.Gender;
                c.Qualification ??= d.Qualification;
                c.State ??= d.State;
                c.District ??= d.District;
                map[d.CandidateId!] = c;
                result.ReusedCandidates++;
            }
            else
            {
                c = new Candidate
                {
                    SourceCandidateId = d.CandidateId,
                    CandidateName = d.CandidateName.Trim(),
                    MobileNumber = d.MobileNumber!,
                    Email = d.Email,
                    DOB = d.DOB,
                    Gender = d.Gender,
                    Qualification = d.Qualification,
                    State = d.State,
                    District = d.District,
                    CreatedOn = now
                };
                _context.Candidates.Add(c);
                map[d.CandidateId!] = c;
                result.NewCandidates++;
            }
        }
        await _context.SaveChangesAsync(ct);                      // one save: candidate Ids are now set

        // 4. Enrollments (upsert by batch + candidate)
        var jobRoleTitle = await _context.JobRoles.AsNoTracking()
            .Where(j => j.Id == batch.JobRoleId)
            .Select(j => j.JobRoleTitle).FirstOrDefaultAsync(ct);

        var enrollments = await _context.BatchCandidates
            .Where(b => b.BatchRecordId == batch.Id).ToListAsync(ct);
        var byCandidate = enrollments.ToDictionary(e => e.CandidateId);
        var isCsr = templateType.Equals(BatchTemplateDefinitions.CsrType, StringComparison.OrdinalIgnoreCase);

        foreach (var pr in rows)
        {
            var d = pr.Data;
            var cand = map[d.CandidateId!];

            if (!byCandidate.TryGetValue(cand.Id, out var e))
            {
                e = new BatchCandidate
                {
                    BatchRecordId = batch.Id,
                    CandidateId = cand.Id,
                    Status = "Enrolled",
                    EnrollmentDate = d.EnrollmentDate ?? now,
                    CreatedOn = now
                };
                _context.BatchCandidates.Add(e);
                byCandidate[cand.Id] = e;
                result.EnrollmentsAdded++;
            }
            else
            {
                if (d.EnrollmentDate.HasValue) e.EnrollmentDate = d.EnrollmentDate.Value;
                result.EnrollmentsUpdated++;
            }

            // File is the source of truth for these fields
            e.SourceCandidateId = d.CandidateId;
            e.ProgramId = d.ProgramId;
            e.CourseOrJobRole = jobRoleTitle;                      // from the batch, not Excel
            e.AssessmentStatus = d.AssessmentStatus;
            e.AssessmentScore = d.AssessmentScore;
            e.CertificationStatus = d.CertificationStatus;
            e.CertificateNumber = d.CertificateNumber;
            e.PlacementStatus = d.PlacementStatus;
            e.EmployerName = d.EmployerName;
            e.PlacementDate = d.PlacementDate;
            e.ConsentOrRecordReference = isCsr ? d.ConsentOrRecordReference : null;
            e.Remarks = d.Remarks;
            // TrainingStartDate / TrainingEndDate are intentionally left untouched (null)
        }

        // 5. Replace semantics: remove enrollments missing from the new file (never the Candidate rows)
        if (removeMissing)
        {
            var keep = rows.Select(r => map[r.Data.CandidateId!].Id).ToHashSet();
            var remove = enrollments.Where(e => !keep.Contains(e.CandidateId)).ToList();
            _context.BatchCandidates.RemoveRange(remove);
            result.EnrollmentsRemoved = remove.Count;
        }

        await _context.SaveChangesAsync(ct);
        return result;
    }

    public async Task<(bool Allowed, string? Reason)> CanReplaceCandidatesAsync(
    int batchRecordId, CancellationToken ct = default)
    {
        if (await _context.BatchAttendanceUploads
                .AnyAsync(x => x.BatchRecordId == batchRecordId, ct))
            return (false, "Attendance has already been uploaded for this batch, so candidates cannot be replaced.");

        if (await _context.BatchWeeklySubmissions
                .AnyAsync(s => s.BatchRecordId == batchRecordId && s.AttendanceFilePath != null, ct))
            return (false, "Weekly attendance has already been submitted for this batch, so candidates cannot be replaced.");

        // extend when certificate/assessment tables exist
        return (true, null);
    }

    // ---------------------------------------------------------------- helpers
    private static string Norm(string s) =>
        Regex.Replace(s.Replace("*", ""), @"\s+", " ").Trim().ToLowerInvariant();

    private static bool IsBlank(string? s) =>
        string.IsNullOrWhiteSpace(s) ||
        s.Trim().Equals("NA", StringComparison.OrdinalIgnoreCase) ||
        s.Trim().Equals("N/A", StringComparison.OrdinalIgnoreCase);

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
        return IsBlank(s) ? null : s;
    }

    private static (DateTime? Value, bool Invalid) ReadDate(IXLCell cell)
    {
        if (cell.IsEmpty()) return (null, false);
        if (cell.DataType == XLDataType.DateTime) return (cell.GetDateTime(), false);
        if (cell.DataType == XLDataType.Number)
        {
            try { return (DateTime.FromOADate(cell.GetDouble()), false); }
            catch { return (null, true); }
        }
        var s = cell.GetString().Trim();
        if (IsBlank(s)) return (null, false);
        return DateTime.TryParseExact(s, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? (d, false) : (null, true);
    }

    private static (decimal? Value, bool Invalid) ReadDecimal(IXLCell cell)
    {
        if (cell.IsEmpty()) return (null, false);
        if (cell.DataType == XLDataType.Number) return ((decimal)cell.GetDouble(), false);
        var s = cell.GetString().Trim();
        if (IsBlank(s)) return (null, false);
        return decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var n)
            ? (n, false) : (null, true);
    }
}