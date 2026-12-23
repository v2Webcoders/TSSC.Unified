using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using TSSC.Unified.Data;
using TSSC.Unified.Models;
using TSSC.Unified.ViewModel;


namespace TSSC.Unified.Areas.HRMS.Controllers
{
    [Area("HRMS")]
    [Authorize(Roles = "Naps")]
    public class NapsController : Controller
    {
        private readonly AppdbContext _db;
        public NapsController(AppdbContext db) => _db = db;

        //[HttpGet]
        //public async Task<IActionResult> DeleteAll()
        //{
        //    await _db.NapsIndustries.ExecuteDeleteAsync();
        //    await _db.NapsTeams.ExecuteDeleteAsync();
        //    await _db.NapsContractStatuses.ExecuteDeleteAsync();
        //    var deleted = await _db.NapsUploads.ExecuteDeleteAsync();

        //    var con = _db.Database.GetDbConnection();
        //    return Content($"Deleted uploads: {deleted} | Server: {con.DataSource} | Database: {con.Database}");
        //}




        // Current financial year (April to March) and the two before it
        private static List<string> GetYears()
        {
            var today = DateTime.Today;
            var start = today.Month >= 4 ? today.Year : today.Year - 1;
            return Enumerable.Range(0, 3)
                .Select(i => $"{start - i}-{(start - i + 1) % 100:00}").ToList();
        }

        [HttpGet]
        public IActionResult Upload()
        {
            ViewBag.Years = GetYears();
            return View();
        }

        [HttpPost, ValidateAntiForgeryToken]
        [RequestSizeLimit(10_000_000)]
        public async Task<IActionResult> Upload(IFormFile? file, string? financialYear)
        {
            var years = GetYears();
            ViewBag.Years = years;

            if (financialYear == null || !years.Contains(financialYear))
                return Fail("Please choose a financial year.");
            if (file == null || file.Length == 0 ||
                !Path.GetExtension(file.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
                return Fail("Please choose an .xlsx file.");

            var errors = new List<string>();
            var fileName = Path.GetFileName(file.FileName);
            var upload = new NapsUpload
            {
                FinancialYear = financialYear,
                FileName = fileName.Length > 260 ? fileName[..260] : fileName,
                UploadedBy = User.FindFirst(ClaimTypes.NameIdentifier)?.Value,
                UploadedOn = DateTime.UtcNow
            };

            try
            {
                using var stream = file.OpenReadStream();
                using var book = new XLWorkbook(stream);

                foreach (var r in NapsSheet.Read(book, "Industries", IndustryHeaders, errors))
                    upload.Industries.Add(new NapsIndustry
                    {
                        SNo = r.OptionalNumber("SNo"),
                        JoiningDate = r.Date("JoiningDate"),
                        EstablishmentName = r.Text("EstablishmentName", 250, required: true),
                        CompanyType = r.Choice("CompanyType", "New", "Existing"),
                        CompanySPOC = r.Text("CompanySPOC", 150),
                        ContactNo = r.Text("ContactNo", 50),
                        Email = r.Text("Email", 256),
                        State = r.Text("State", 100),
                        CompanyStatus = r.Choice("CompanyStatus", "Unique", "Existing"),
                        TotalEmployees = r.Number("TotalEmployees"),
                        ContractsGenerated = r.Number("ContractsGenerated"),
                        Verified = r.Number("Verified"),
                        JobRole = r.Text("JobRole", 200),
                        TSSC_BH = r.Text("TSSC_BH", 100),
                        TPAName = r.Text("TPAName", 200),
                        ContractType = r.Choice("ContractType", "Central", "State")
                    });

                foreach (var r in NapsSheet.Read(book, "Teams", TeamHeaders, errors))
                    upload.Teams.Add(new NapsTeam
                    {
                        BusinessTeam = r.Text("BusinessTeam", 100, required: true),
                        AnnualTarget = r.Number("AnnualTarget"),
                        CentralCompanies = r.Number("CentralCompanies"),
                        StateCompanies = r.Number("StateCompanies"),
                        TotalTPAs = r.Number("TotalTPAs"),
                        ActiveTPAs = r.Number("ActiveTPAs"),
                        Apr = r.Number("Apr"),
                        May = r.Number("May"),
                        Jun = r.Number("Jun"),
                        Jul = r.Number("Jul"),
                        Aug = r.Number("Aug"),
                        Sep = r.Number("Sep"),
                        Oct = r.Number("Oct"),
                        Nov = r.Number("Nov"),
                        Dec = r.Number("Dec"),
                        Jan = r.Number("Jan"),
                        Feb = r.Number("Feb"),
                        Mar = r.Number("Mar")
                    });

                foreach (var r in NapsSheet.Read(book, "Status", StatusHeaders, errors))
                    upload.Statuses.Add(new NapsContractStatus
                    {
                        ContractStatus = r.Text("ContractStatus", 150, required: true),
                        Central = r.Number("Central"),
                        State = r.Number("State")
                    });
            }
            catch (Exception)
            {
                return Fail("The Excel file could not be read.");
            }

            AddRepeats(errors, "Teams", upload.Teams.Select(x => x.BusinessTeam));
            AddRepeats(errors, "Status", upload.Statuses.Select(x => x.ContractStatus));
            if (errors.Count == 0 && upload.Industries.Count + upload.Teams.Count + upload.Statuses.Count == 0)
                errors.Add("No data rows were found.");

            if (errors.Count > 0)
                return Fail(errors.ToArray());

            // Saves everything or nothing. Earlier uploads stay in the tables.
            _db.NapsUploads.Add(upload);
            await _db.SaveChangesAsync();

            TempData["Message"] = $"{financialYear}: saved {upload.Industries.Count} companies, " +
                                  $"{upload.Teams.Count} team members and {upload.Statuses.Count} statuses.";
            return RedirectToAction("NapsDashboard", "Home", new { area = "HRMS", financialYear });
        }

        private IActionResult Fail(params string[] errors)
        {
            foreach (var e in errors.Take(20)) ModelState.AddModelError("", e);
            if (errors.Length > 20) ModelState.AddModelError("", $"...and {errors.Length - 20} more errors.");
            return View("Upload");
        }

        private static void AddRepeats(List<string> errors, string sheet, IEnumerable<string> names) =>
            errors.AddRange(names.Where(x => x != "")
                .GroupBy(x => x, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)
                .Select(g => $"{sheet}: \"{g.Key}\" appears more than once."));

        private static readonly string[] IndustryHeaders =
        {
            "SNo", "JoiningDate", "EstablishmentName", "CompanyType", "CompanySPOC", "ContactNo", "Email", "State",
            "CompanyStatus", "TotalEmployees", "ContractsGenerated", "Verified", "JobRole", "TSSC_BH", "TPAName", "ContractType"
        };
        private static readonly string[] TeamHeaders =
            new[] { "BusinessTeam", "AnnualTarget", "CentralCompanies", "StateCompanies", "TotalTPAs", "ActiveTPAs" }
                .Concat(NapsDashboardVm.MonthNames).ToArray();
        private static readonly string[] StatusHeaders = { "ContractStatus", "Central", "State" };
    }

    // Reads one row of a sheet and collects any errors found in it
    public class NapsSheet
    {
        private readonly IXLRow _row;
        private readonly Dictionary<string, int> _col;
        private readonly List<string> _errors;

        private NapsSheet(IXLRow row, Dictionary<string, int> col, List<string> errors)
            => (_row, _col, _errors) = (row, col, errors);

        public static List<NapsSheet> Read(XLWorkbook book, string sheet, string[] headers, List<string> errors)
        {
            var result = new List<NapsSheet>();
            if (!book.TryGetWorksheet(sheet, out var ws))
            {
                errors.Add($"The sheet \"{sheet}\" is missing.");
                return result;
            }

            var col = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in ws.Row(1).CellsUsed())
                col.TryAdd(c.CachedValue.ToString().Trim(), c.Address.ColumnNumber);

            var missing = headers.Where(h => !col.ContainsKey(h)).ToList();
            if (missing.Count > 0)
            {
                errors.Add($"{sheet}: missing columns: {string.Join(", ", missing)}");
                return result;
            }

            // Skip rows that are empty or hold only a serial number
            foreach (var row in ws.RowsUsed().Where(r => r.RowNumber() > 1))
            {
                var r = new NapsSheet(row, col, errors);
                if (headers.Any(h => h != "SNo" && r.Raw(h) != "")) result.Add(r);
            }
            return result;
        }

        private XLCellValue Value(string h) => _row.Cell(_col[h]).CachedValue;
        private string Raw(string h) => Value(h).ToString(CultureInfo.InvariantCulture).Trim();
        private void Error(string h, string problem) =>
            _errors.Add($"{_row.Worksheet.Name} row {_row.RowNumber()}: {h} {problem}.");

        public string Text(string h, int max, bool required = false)
        {
            var s = Raw(h);
            if (required && s == "") Error(h, "is required");
            if (s.Length > max) Error(h, $"is longer than {max} characters");
            return s;
        }

        public string Choice(string h, params string[] allowed)
        {
            var s = Raw(h);
            if (s == "") return "";
            var match = allowed.FirstOrDefault(a => a.Equals(s, StringComparison.OrdinalIgnoreCase));
            if (match == null) Error(h, "must be " + string.Join(" or ", allowed));
            return match ?? "";
        }

        public int Number(string h) => OptionalNumber(h) ?? 0;   // a blank cell counts as 0

        public int? OptionalNumber(string h)
        {
            var s = Raw(h);
            if (s == "") return null;
            if (decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) &&
                d >= 0 && d <= int.MaxValue && d == Math.Truncate(d))
                return (int)d;
            Error(h, "must be a whole number, 0 or more");
            return null;
        }

        public DateTime? Date(string h)
        {
            var v = Value(h);
            if (v.IsDateTime) return v.GetDateTime().Date;
            var s = Raw(h);
            if (s == "") return null;
            string[] formats = { "d-MMM-yyyy", "d-M-yyyy", "d/M/yyyy", "d.M.yyyy", "yyyy-M-d" };
            if (DateTime.TryParseExact(s, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                return d;
            Error(h, "must be a date such as 01-Dec-2026");
            return null;
        }
      
    }
}