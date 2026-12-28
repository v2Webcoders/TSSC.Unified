using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using System.Globalization;
using System.Text.RegularExpressions;
using TSSC.Unified.Models;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Services
{
    public class PaidRegistrationParseResult
    {
        public List<PaidRegistrationRowVM> Rows { get; set; } = new();
        public List<PaidRegistrationError> Errors { get; set; } = new();
    }

    public class PaidRegistrationSaveResult
    {
        public int NewCandidates { get; set; }
        public int Registered { get; set; }      // new registration rows
        public int Resubmitted { get; set; }     // rejected -> registered again
        public int Unchanged { get; set; }       // already registered/approved/assigned
        public List<PaidRegistrationError> Errors { get; set; } = new();
        public bool Success => Errors.Count == 0;
    }

    public interface IPaidRegistrationService
    {
        byte[] GenerateTemplate();
        PaidRegistrationParseResult Parse(Stream stream);
        Task<PaidRegistrationSaveResult> SaveAsync(int projectId, int tpId, string userId,
            List<PaidRegistrationRowVM> rows);
    }

    public class PaidRegistrationService : IPaidRegistrationService
    {
        private const int MaxRows = 5000;

        // Same columns and order as the existing Paid template, without Batch ID.
        private static readonly string[] Headers =
        {
            "Candidate ID*", "Program ID*", "Candidate Name*", "Mobile Number*", "Email*", "Gender*",
            "Date of Birth*", "Qualification*", "State*", "District*", "Enrollment Date",
            "Assessment Status", "Assessment Score", "Certification Status", "Certificate Number",
            "Placement Status", "Employer Name", "Placement Date", "Remarks"
        };

        private static readonly Regex MobileRegex = new(@"^\+?\d{10,15}$", RegexOptions.Compiled);
        private static readonly Regex EmailRegex =
            new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);

        private readonly AppdbContext _db;
        public PaidRegistrationService(AppdbContext db) => _db = db;

        private static string Norm(string? s) =>
            Regex.Replace((s ?? "").Replace("*", ""), @"\s+", "").ToLowerInvariant();

        private static string? Clean(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = s.Trim();
            return s.Equals("NA", StringComparison.OrdinalIgnoreCase) ? null : s;
        }

        // ---------------- Template ----------------
        public byte[] GenerateTemplate()
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("Candidates");
            for (int i = 0; i < Headers.Length; i++)
            {
                var c = ws.Cell(1, i + 1);
                c.Value = Headers[i];
                c.Style.Font.Bold = true;
                c.Style.Fill.BackgroundColor = XLColor.LightGray;
            }
            ws.Cell(2, 1).Value = "CAND-0001";
            ws.Cell(2, 2).Value = "PRG-001";
            ws.Cell(2, 3).Value = "Sample Name";
            ws.Cell(2, 4).SetValue("9876543210");
            ws.Cell(2, 5).Value = "sample@example.com";
            ws.Cell(2, 6).Value = "Male";
            ws.Cell(2, 7).SetValue("15/08/2000");
            ws.Cell(2, 8).Value = "12th Pass";
            ws.Cell(2, 9).Value = "Maharashtra";
            ws.Cell(2, 10).Value = "Pune";
            ws.Column(4).Style.NumberFormat.Format = "@";
            ws.Column(7).Style.NumberFormat.Format = "@";
            ws.Column(11).Style.NumberFormat.Format = "@";
            ws.Column(18).Style.NumberFormat.Format = "@";
            ws.Columns().AdjustToContents();

            var info = wb.Worksheets.Add("Instructions");
            info.Cell(1, 1).Value = "Delete the sample row before upload. Columns marked * are required.";
            info.Cell(2, 1).Value = "Date of Birth format: dd/MM/yyyy. Mobile Number: 10-15 digits. Assessment, certification and placement columns are not used at registration and can stay blank or NA.";
            info.Cell(3, 1).Value = "No batch is needed. TSSC will approve candidates and assign batches.";
            info.Column(1).Width = 80;

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        // ---------------- Parse ----------------
        public PaidRegistrationParseResult Parse(Stream stream)
        {
            var result = new PaidRegistrationParseResult();
            XLWorkbook wb;
            try { wb = new XLWorkbook(stream); }
            catch
            {
                result.Errors.Add(new PaidRegistrationError
                { Row = 0, Column = "File", Message = "The file is not a valid Excel (.xlsx) file." });
                return result;
            }

            using (wb)
            {
                var ws = wb.Worksheets.FirstOrDefault();
                if (ws == null)
                {
                    result.Errors.Add(new PaidRegistrationError
                    { Row = 0, Column = "File", Message = "The workbook has no sheet." });
                    return result;
                }

                var headerRow = ws.Row(1);
                var colMap = new Dictionary<string, int>();
                foreach (var cell in headerRow.CellsUsed())
                    colMap[Norm(cell.GetString())] = cell.Address.ColumnNumber;

                var missing = Headers.Where(h => !colMap.ContainsKey(Norm(h))).ToList();
                if (missing.Any())
                {
                    result.Errors.Add(new PaidRegistrationError
                    {
                        Row = 1,
                        Column = "Header",
                        Message = "Wrong template. Missing columns: " +
                                  string.Join(", ", missing.Select(m => m.Replace("*", ""))) +
                                  ". Download the template again."
                    });
                    return result;
                }

                string Get(IXLRow r, string h) =>
                    r.Cell(colMap[Norm(h)]).GetString().Trim();

                var lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;
                if (lastRow - 1 > MaxRows)
                {
                    result.Errors.Add(new PaidRegistrationError
                    { Row = 0, Column = "File", Message = $"A maximum of {MaxRows} rows is allowed." });
                    return result;
                }

                var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                for (int r = 2; r <= lastRow; r++)
                {
                    var row = ws.Row(r);
                    if (Headers.All(h => string.IsNullOrWhiteSpace(Get(row, h)))) continue;

                    var vm = new PaidRegistrationRowVM { Row = r };
                    void Err(string col, string msg) =>
                        result.Errors.Add(new PaidRegistrationError { Row = r, Column = col, Message = msg });

                    vm.CandidateId = Clean(Get(row, "Candidate ID*"));
                    vm.ProgramId = Clean(Get(row, "Program ID*"));
                    vm.CandidateName = Clean(Get(row, "Candidate Name*"));
                    vm.Mobile = Clean(Get(row, "Mobile Number*"))?.Replace(" ", "");
                    vm.Email = Clean(Get(row, "Email*"))?.ToLowerInvariant();
                    vm.Gender = Clean(Get(row, "Gender*"));
                    vm.Qualification = Clean(Get(row, "Qualification*"));
                    vm.State = Clean(Get(row, "State*"));
                    vm.District = Clean(Get(row, "District*"));
                    vm.Remarks = Clean(Get(row, "Remarks"));

                    void Req(string? v, string col) { if (v == null) Err(col, $"{col} is required."); }
                    Req(vm.CandidateId, "Candidate ID");
                    Req(vm.ProgramId, "Program ID");
                    Req(vm.CandidateName, "Candidate Name");
                    Req(vm.Mobile, "Mobile Number");
                    Req(vm.Email, "Email");
                    Req(vm.Gender, "Gender");
                    Req(vm.Qualification, "Qualification");
                    Req(vm.State, "State");
                    Req(vm.District, "District");

                    if (vm.CandidateId?.Length > 50) Err("Candidate ID", "Maximum 50 characters.");
                    if (vm.ProgramId?.Length > 50) Err("Program ID", "Maximum 50 characters.");
                    if (vm.CandidateName?.Length > 200) Err("Candidate Name", "Maximum 200 characters.");
                    if (vm.Remarks?.Length > 500) Err("Remarks", "Maximum 500 characters.");
                    if (vm.Mobile != null && !MobileRegex.IsMatch(vm.Mobile))
                        Err("Mobile Number", "Mobile Number must be 10 to 15 digits.");
                    if (vm.Email != null && (vm.Email.Length > 200 || !EmailRegex.IsMatch(vm.Email)))
                        Err("Email", "Enter a valid email address.");
                    if (vm.Gender != null && vm.Gender.Length > 20) Err("Gender", "Maximum 20 characters.");

                    // DOB: real Excel date or dd/MM/yyyy text
                    var dobCell = row.Cell(colMap[Norm("Date of Birth*")]);
                    DateTime dob = default;
                    bool dobOk = false;
                    if (dobCell.DataType == XLDataType.DateTime)
                    { dob = dobCell.GetDateTime(); dobOk = true; }
                    else
                    {
                        var t = dobCell.GetString().Trim();
                        dobOk = DateTime.TryParseExact(t, "dd/MM/yyyy", CultureInfo.InvariantCulture,
                            DateTimeStyles.None, out dob);
                    }
                    if (!dobOk) Err("Date of Birth", "Date of Birth is required in dd/MM/yyyy format.");
                    else if (dob.Date >= DateTime.Today) Err("Date of Birth", "Date of Birth must be in the past.");
                    else vm.DOB = dob.Date;

                    if (vm.CandidateId != null)
                    {
                        if (seen.TryGetValue(vm.CandidateId, out var first))
                            Err("Candidate ID", $"Duplicate of row {first} in this file.");
                        else seen[vm.CandidateId] = r;
                    }

                    result.Rows.Add(vm);
                }

                if (result.Rows.Count == 0 && result.Errors.Count == 0)
                    result.Errors.Add(new PaidRegistrationError
                    { Row = 0, Column = "File", Message = "The file has no candidate rows." });
            }
            return result;
        }

        // ---------------- Save (all or nothing) ----------------
        public async Task<PaidRegistrationSaveResult> SaveAsync(int projectId, int tpId, string userId,
            List<PaidRegistrationRowVM> rows)
        {
            var result = new PaidRegistrationSaveResult();
            var now = DateTime.UtcNow;

            await using var tx = await _db.Database.BeginTransactionAsync();

            var keys = rows.Select(r => r.CandidateId!).ToList();

            var candidates = await _db.Candidates
                .Where(c => c.SourceCandidateId != null && keys.Contains(c.SourceCandidateId))
                .ToListAsync();
            var candByKey = candidates.ToDictionary(c => c.SourceCandidateId!, StringComparer.OrdinalIgnoreCase);

            var candIds = candidates.Select(c => c.Id).ToList();
            var regs = await _db.ProjectCandidateRegistrations
                .Where(x => x.AdminProjectId == projectId && candIds.Contains(x.CandidateId))
                .ToListAsync();
            var regByCand = regs.ToDictionary(x => x.CandidateId);

            foreach (var r in rows)
            {
                void Err(string col, string msg) =>
                    result.Errors.Add(new PaidRegistrationError { Row = r.Row, Column = col, Message = msg });

                Candidate? cand;
                if (candByKey.TryGetValue(r.CandidateId!, out cand))
                {
                    // Identity must match the stored candidate
                    if (!string.Equals(cand.CandidateName?.Trim(), r.CandidateName, StringComparison.OrdinalIgnoreCase))
                        Err("Candidate Name", $"Candidate ID {r.CandidateId} already exists with a different name. Ask TSSC to correct name, mobile or date of birth.");
                    if (!string.Equals(cand.MobileNumber?.Trim(), r.Mobile, StringComparison.Ordinal))
                        Err("Mobile Number", $"Candidate ID {r.CandidateId} already exists with a different mobile number.");
                    if (cand.DOB.HasValue && cand.DOB.Value.Date != r.DOB!.Value.Date)
                        Err("Date of Birth", $"Candidate ID {r.CandidateId} already exists with a different date of birth.");
                    if (result.Errors.Any(e => e.Row == r.Row)) continue;
                }
                else
                {
                    cand = new Candidate
                    {
                        SourceCandidateId = r.CandidateId,
                        CandidateName = r.CandidateName!,
                        DOB = r.DOB,
                        MobileNumber = r.Mobile!,
                        Email = r.Email,
                        Gender = r.Gender,
                        Qualification = r.Qualification,
                        State = r.State,
                        District = r.District,
                        CreatedOn = now
                    };
                    _db.Candidates.Add(cand);
                    await _db.SaveChangesAsync();
                    candByKey[r.CandidateId!] = cand;
                    result.NewCandidates++;
                }

                if (regByCand.TryGetValue(cand.Id, out var reg))
                {
                    if (reg.TpId != tpId)
                    {
                        Err("Candidate ID", $"Candidate ID {r.CandidateId} is already registered on this project by another training partner.");
                        continue;
                    }

                    if (reg.Status == "Rejected")
                    {
                        // Corrections allowed on resubmission: contact and profile details.
                        // Name, mobile and date of birth identify the person and were already checked above.
                        cand.Email = r.Email;
                        cand.Gender = r.Gender;
                        cand.Qualification = r.Qualification;
                        cand.State = r.State;
                        cand.District = r.District;

                        reg.Status = "Registered";
                        reg.ProgramId = r.ProgramId;
                        reg.TpRemarks = r.Remarks;
                        reg.RegisteredOn = now;
                        reg.RegisteredByUserId = userId;
                        reg.ReviewedOn = null;
                        reg.ReviewedByUserId = null;
                        reg.ReviewRemarks = null;
                        result.Resubmitted++;
                    }
                    else result.Unchanged++;
                    continue;
                }

                var newReg = new ProjectCandidateRegistration
                {
                    AdminProjectId = projectId,
                    TpId = tpId,
                    CandidateId = cand.Id,
                    SourceCandidateId = r.CandidateId,
                    ProgramId = r.ProgramId,
                    Source = "Registration",
                    Status = "Registered",
                    TpRemarks = r.Remarks,
                    RegisteredOn = now,
                    RegisteredByUserId = userId
                };
                _db.ProjectCandidateRegistrations.Add(newReg);
                regByCand[cand.Id] = newReg;
                result.Registered++;
            }

            if (result.Errors.Count > 0)
            {
                await tx.RollbackAsync();
                _db.ChangeTracker.Clear();
                return result;
            }

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return result;
        }
    }
}
// Program.cs:  builder.Services.AddScoped<IPaidRegistrationService, PaidRegistrationService>();
