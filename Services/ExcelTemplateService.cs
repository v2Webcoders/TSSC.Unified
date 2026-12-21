using ClosedXML.Excel;

namespace TSSC.Unified.Services;

public enum TemplateColumnKind { Text, Date, Decimal }

/// <summary>
/// Key matches the CandidateExcelRow property that the column fills.
/// Header is stored WITHOUT the asterisk; the template adds "*" for required columns.
/// </summary>
public sealed record TemplateColumn(
    string Header,
    string Key,
    bool Required,
    TemplateColumnKind Kind = TemplateColumnKind.Text,
    string[]? AllowedValues = null);

public static class BatchTemplateDefinitions
{
    public const int MaxDataRows = 5000;
    public const string CsrType = "CSR";
    public const string PaidType = "Paid";

    public static readonly string[] GenderValues =
        { "Female", "Male", "Other", "Prefer not to say" };

    public static readonly string[] AssessmentStatusValues =
        { "Not Started", "Pending", "Passed", "Failed", "Re-assessment" };

    public static readonly string[] CertificationStatusValues =
        { "Not Eligible", "Pending", "Certified", "Not Certified" };

    public static readonly string[] PlacementStatusValues =
        { "Not Assessed", "Not Placed", "Interviewing", "Placed", "Self-employed" };

    public static IReadOnlyList<TemplateColumn> Csr { get; } = new List<TemplateColumn>
    {
        new("Candidate ID",                 nameof(Models.CandidateExcelRow.CandidateId),              true),
        new("Program ID",                   nameof(Models.CandidateExcelRow.ProgramId),                true),
        new("Batch ID",                     nameof(Models.CandidateExcelRow.BatchId),                  true),
        new("Candidate Name",               nameof(Models.CandidateExcelRow.CandidateName),            true),
        new("Mobile Number",                nameof(Models.CandidateExcelRow.MobileNumber),             true),
        new("Email",                        nameof(Models.CandidateExcelRow.Email),                    true),
        new("Gender",                       nameof(Models.CandidateExcelRow.Gender),                   true,  TemplateColumnKind.Text, GenderValues),
        new("Date of Birth",                nameof(Models.CandidateExcelRow.DOB),                      true,  TemplateColumnKind.Date),
        new("Qualification",                nameof(Models.CandidateExcelRow.Qualification),            true),
        new("State",                        nameof(Models.CandidateExcelRow.State),                    true),
        new("District",                     nameof(Models.CandidateExcelRow.District),                 true),
        new("Assessment Status",            nameof(Models.CandidateExcelRow.AssessmentStatus),         true,  TemplateColumnKind.Text, AssessmentStatusValues),
        new("Certification Status",         nameof(Models.CandidateExcelRow.CertificationStatus),      false, TemplateColumnKind.Text, CertificationStatusValues),
        new("Placement Status",             nameof(Models.CandidateExcelRow.PlacementStatus),          false, TemplateColumnKind.Text, PlacementStatusValues),
        new("Employer Name",                nameof(Models.CandidateExcelRow.EmployerName),             false),
        new("Placement Date",               nameof(Models.CandidateExcelRow.PlacementDate),            false, TemplateColumnKind.Date),
        new("Consent or Record Reference",  nameof(Models.CandidateExcelRow.ConsentOrRecordReference), false),
        new("Remarks",                      nameof(Models.CandidateExcelRow.Remarks),                  false),
    };

    public static IReadOnlyList<TemplateColumn> Paid { get; } = new List<TemplateColumn>
    {
        new("Candidate ID",          nameof(Models.CandidateExcelRow.CandidateId),         true),
        new("Program ID",            nameof(Models.CandidateExcelRow.ProgramId),           true),
        new("Batch ID",              nameof(Models.CandidateExcelRow.BatchId),             true),
        new("Candidate Name",        nameof(Models.CandidateExcelRow.CandidateName),       true),
        new("Mobile Number",         nameof(Models.CandidateExcelRow.MobileNumber),        true),
        new("Email",                 nameof(Models.CandidateExcelRow.Email),               true),
        new("Gender",                nameof(Models.CandidateExcelRow.Gender),              true,  TemplateColumnKind.Text, GenderValues),
        new("Date of Birth",         nameof(Models.CandidateExcelRow.DOB),                 true,  TemplateColumnKind.Date),
        new("Qualification",         nameof(Models.CandidateExcelRow.Qualification),       true),
        new("State",                 nameof(Models.CandidateExcelRow.State),               true),
        new("District",              nameof(Models.CandidateExcelRow.District),            true),
        new("Enrollment Date",       nameof(Models.CandidateExcelRow.EnrollmentDate),      false, TemplateColumnKind.Date),
        new("Assessment Status",     nameof(Models.CandidateExcelRow.AssessmentStatus),    true,  TemplateColumnKind.Text, AssessmentStatusValues),
        new("Assessment Score",      nameof(Models.CandidateExcelRow.AssessmentScore),     false, TemplateColumnKind.Decimal),
        new("Certification Status",  nameof(Models.CandidateExcelRow.CertificationStatus), false, TemplateColumnKind.Text, CertificationStatusValues),
        new("Certificate Number",    nameof(Models.CandidateExcelRow.CertificateNumber),   false),
        new("Placement Status",      nameof(Models.CandidateExcelRow.PlacementStatus),     false, TemplateColumnKind.Text, PlacementStatusValues),
        new("Employer Name",         nameof(Models.CandidateExcelRow.EmployerName),        false),
        new("Placement Date",        nameof(Models.CandidateExcelRow.PlacementDate),       false, TemplateColumnKind.Date),
        new("Remarks",               nameof(Models.CandidateExcelRow.Remarks),             false),
    };

    public static IReadOnlyList<TemplateColumn> For(string templateType) =>
        string.Equals(templateType, CsrType, StringComparison.OrdinalIgnoreCase) ? Csr
        : string.Equals(templateType, PaidType, StringComparison.OrdinalIgnoreCase) ? Paid
        : throw new ArgumentException($"Unsupported template type '{templateType}'.", nameof(templateType));
}

public interface IExcelTemplateService
{
    byte[] GenerateBatchCandidateTemplate(string templateType);
    string GetFileName(string templateType);
    byte[] GenerateGovernmentTemplate();

}

public class ExcelTemplateService : IExcelTemplateService
{
    private static readonly string[] TextKeys =
    {
        nameof(Models.CandidateExcelRow.CandidateId),
        nameof(Models.CandidateExcelRow.ProgramId),
        nameof(Models.CandidateExcelRow.BatchId),
        nameof(Models.CandidateExcelRow.MobileNumber),
    };

    public string GetFileName(string templateType) =>
        $"{BatchTemplateDefinitions.For(templateType) /* validates */ .Count switch { _ => templateType.ToUpperInvariant() }}_Candidate_Upload_Template.xlsx";

    public byte[] GenerateBatchCandidateTemplate(string templateType)
    {
        var columns = BatchTemplateDefinitions.For(templateType);
        var lastRow = BatchTemplateDefinitions.MaxDataRows + 1; // row 1 = header

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Candidates");
        ws.Style.Font.FontName = "Arial";
        ws.Style.Font.FontSize = 10;

        for (var i = 0; i < columns.Count; i++)
        {
            var col = columns[i];
            var colNo = i + 1;

            // Header: required columns carry "*" and a darker fill
            var header = ws.Cell(1, colNo);
            header.Value = col.Required ? $"{col.Header}*" : col.Header;
            header.Style.Font.Bold = true;
            header.Style.Font.FontColor = XLColor.White;
            header.Style.Fill.BackgroundColor = col.Required
                ? XLColor.FromHtml("#1F4E79")
                : XLColor.FromHtml("#5B9BD5");
            header.Style.Alignment.WrapText = true;
            header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

            var dataRange = ws.Range(2, colNo, lastRow, colNo);

            // Cell formats (applied to the data area only)
            if (col.Kind == TemplateColumnKind.Date)
                dataRange.Style.NumberFormat.Format = "dd/MM/yyyy";
            else if (TextKeys.Contains(col.Key))
                dataRange.Style.NumberFormat.Format = "@"; // keeps leading zeros (mobile, IDs)

            // Dropdowns
            if (col.AllowedValues is { Length: > 0 })
            {
                var dv = dataRange.CreateDataValidation();
                dv.List(string.Join(",", col.AllowedValues), true);
                dv.IgnoreBlanks = true;
                dv.ShowErrorMessage = true;
                dv.ErrorTitle = "Invalid value";
                dv.ErrorMessage = $"Select one of: {string.Join(", ", col.AllowedValues)}";
            }

            // Score: 0 - 100
            if (col.Kind == TemplateColumnKind.Decimal)
            {
                var dv = dataRange.CreateDataValidation();
                dv.Decimal.Between(0, 100);
                dv.IgnoreBlanks = true;
                dv.ShowErrorMessage = true;
                dv.ErrorTitle = "Invalid score";
                dv.ErrorMessage = "Enter a number between 0 and 100.";
            }

            ws.Column(colNo).Width = Math.Max(16, header.GetString().Length + 4);
        }

        ws.Row(1).Height = 30;
        ws.SheetView.FreezeRows(1);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public byte[] GenerateGovernmentTemplate()
    {
        var headers = GovernmentBatchImportService.TemplateHeaders;
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Sheet1");
        ws.Style.Font.FontName = "Arial"; ws.Style.Font.FontSize = 10;
        var last = BatchTemplateDefinitions.MaxDataRows + 1;

        for (var i = 0; i < headers.Length; i++)
        {
            var c = ws.Cell(1, i + 1);
            c.Value = headers[i];
            c.Style.Font.Bold = true; c.Style.Font.FontColor = XLColor.White;
            c.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F4E79");
            c.Style.Alignment.WrapText = true; c.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            ws.Column(i + 1).Width = 20;
        }
        foreach (var col in new[] { 10, 11, 21, 22, 28 })
            ws.Range(2, col, last, col).Style.NumberFormat.Format = "dd/MM/yyyy";
        ws.Range(2, 19, last, 19).Style.NumberFormat.Format = "@";       // mobile numbers
        foreach (var col in new[] { 20, 27 })
        {
            var dv = ws.Range(2, col, last, col).CreateDataValidation();
            dv.List("Yes,No", true); dv.IgnoreBlanks = true;
        }
        ws.Row(1).Height = 42; ws.SheetView.FreezeRows(1);

        using var ms = new MemoryStream(); wb.SaveAs(ms); return ms.ToArray();
    }
}