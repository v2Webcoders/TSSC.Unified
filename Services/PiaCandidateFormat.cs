using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Services
{
    // The client's candidate upload format. If the client changes a column, change the list below.
    //   Header  = column name in the Excel file (matched ignoring case, spaces and punctuation)
    //   Db      = column in dbo.CandidateProfiles; null = handled separately (stored in dbo.Candidates / BatchCandidates)
    public record PiaColumn(string Header, string? Db, int Max, bool Required);

    public static class PiaCandidateFormat
    {
        public static readonly PiaColumn[] Columns =
        {
            new("CandidateID", null, 50, true),           new("Salutation", "Salutation", 10, false),
            new("FullName", null, 200, true),             new("Gender", null, 20, true),
            new("DateofBirth", null, 20, true),           new("EmailID", null, 200, false),
            new("MaritalStatus", "MaritalStatus", 30, false), new("FathersName", "FathersName", 150, false),
            new("MothersName", "MothersName", 150, false),    new("Religion", "Religion", 50, false),
            new("Category", "Category", 30, false),           new("Disability", "Disability", 5, false),
            new("TypeofDisability", "TypeOfDisability", 100, false), new("DomicileState", null, 100, true),
            new("DomicileDistrict", null, 100, true),     new("IDType", "IdType", 50, false),
            new("TypeofAlternateID", "AlternateIdType", 50, false), new("AdharReferenceNo", null, 50, false),
            new("IDNo", "IdNo", 50, false),               new("CountryCode", "CountryCode", 5, false),
            new("MobileNo", null, 20, true),              new("EducationLevel", null, 100, true),
            new("PermanentAddressAddress", "PermanentAddress", 500, false), new("PermanentAddressState", "PermanentState", 100, false),
            new("PermanentAddressDistrict", "PermanentDistrict", 100, false), new("PermanentAddressPINCode", "PermanentPinCode", 10, false),
            new("PermanentAddressCity", "PermanentCity", 100, false), new("PermanentAddressTehsil", "PermanentTehsil", 100, false),
            new("PermanentAddressConstituency", "PermanentConstituency", 100, false),
            new("CommunicationSameasPermanentAddress", "CommunicationSameAsPermanent", 5, false),
            new("CommunicationAddressState", "CommunicationState", 100, false), new("CommunicationAddressDistrict", "CommunicationDistrict", 100, false),
            new("CommunicationAddressPINCode", "CommunicationPinCode", 10, false), new("CommunicationAddressCity", "CommunicationCity", 100, false),
            new("CommunicationAddressTehsil", "CommunicationTehsil", 100, false),
            new("CommunicationAddressPermanentConstituency", "CommunicationConstituency", 100, false),
            new("TrainingStatus", "TrainingStatus", 50, false), new("PreviousExperienceSector", "PreviousExperienceSector", 100, false),
            new("Noofmonthsofpreviousexperience", "PreviousExperienceMonths", 10, false), new("Employed", "Employed", 5, false),
            new("EmploymentStatus", "EmploymentStatus", 100, false), new("EmploymentDetails", "EmploymentDetails", 500, false),
            new("HeardAboutUs", "HeardAboutUs", 100, false),
        };

        public const int MaxRows = 1000;
        public static string Norm(string? s) => Regex.Replace((s ?? "").ToLowerInvariant(), "[^a-z0-9]", "");

        public static byte[] Template(string batchCode)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("Sheet1");
            for (int i = 0; i < Columns.Length; i++)
            {
                var c = ws.Cell(2, i + 1); c.Value = Columns[i].Header;
                c.Style.Font.Bold = true; c.Style.Fill.BackgroundColor = XLColor.FromHtml(Columns[i].Required ? "#F8C99B" : "#F4E3D3");
                ws.Column(i + 1).Style.NumberFormat.Format = "@";
                ws.Column(i + 1).Width = 22;
            }
            ws.Cell(1, 1).Value = $"Candidate upload - batch {batchCode}. Enter candidates from row 3. Darker headers are required.";
            ws.SheetView.FreezeRows(2);
            var info = wb.Worksheets.Add("Instructions");
            var lines = new[]
            {
                "One file is for one batch. Keep the header row (row 2) as it is.",
                "Required: " + string.Join(", ", Columns.Where(c => c.Required).Select(c => c.Header)) + ".",
                "DateofBirth: dd/MM/yyyy. Gender: Male / Female / Transgender or Other. MobileNo: 10 digits.",
                "AdharReferenceNo: only the last 4 digits are stored by the portal.",
                "Maximum " + MaxRows + " candidates per file."
            };
            for (int i = 0; i < lines.Length; i++) info.Cell(i + 1, 1).Value = lines[i];
            info.Column(1).Width = 110;
            using var ms = new MemoryStream(); wb.SaveAs(ms);
            return ms.ToArray();
        }

        // Reads the sheet and checks each row on its own. Database checks are done by the controller.
        // The Aadhaar number is reduced to its last 4 digits here, so the full number is never kept.
        public static (List<PiaRowVM> Rows, List<string> FileErrors) Read(Stream stream)
        {
            var rows = new List<PiaRowVM>(); var errors = new List<string>();
            using var wb = new XLWorkbook(stream);
            var ws = wb.Worksheets.First();
            int header = 0;
            for (int h = 1; h <= 5 && header == 0; h++)
                if (ws.Row(h).CellsUsed().Any(c => Norm(c.GetString()) == "candidateid")) header = h;
            if (header == 0) { errors.Add("The header row with 'CandidateID' was not found. Use the downloaded template."); return (rows, errors); }

            var at = new Dictionary<string, int>();
            foreach (var c in ws.Row(header).CellsUsed()) at.TryAdd(Norm(c.GetString()), c.Address.ColumnNumber);
            foreach (var col in Columns.Where(c => c.Required))
                if (!at.ContainsKey(Norm(col.Header))) errors.Add($"Column '{col.Header}' is missing.");
            if (errors.Count > 0) return (rows, errors);

            var last = ws.LastRowUsed()?.RowNumber() ?? header;
            if (last <= header) { errors.Add("The sheet has no candidate rows."); return (rows, errors); }
            if (last - header > MaxRows) { errors.Add($"The sheet has more than {MaxRows} rows."); return (rows, errors); }

            string Cell(int rn, string name)
            {
                if (!at.TryGetValue(Norm(name), out var c)) return "";
                var cell = ws.Cell(rn, c);
                if (cell.IsEmpty()) return "";
                if (cell.DataType == XLDataType.Number) return cell.GetDouble().ToString("0.##########", CultureInfo.InvariantCulture);
                if (cell.DataType == XLDataType.DateTime) return cell.GetDateTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
                return cell.GetString().Trim();
            }

            for (int rn = header + 1; rn <= last; rn++)
            {
                if (Columns.All(c => Cell(rn, c.Header) == "")) continue;
                var r = new PiaRowVM { RowNo = rn };
                foreach (var col in Columns)
                {
                    var v = Cell(rn, col.Header);
                    if (v.Equals("NA", StringComparison.OrdinalIgnoreCase)) v = "";
                    if (col.Header == "AdharReferenceNo")
                    {
                        var digits = Regex.Replace(v, @"\D", "");
                        if (v != "" && digits.Length < 4) r.Errors.Add("AdharReferenceNo must have at least 4 digits.");
                        r.AadhaarLast4 = digits.Length >= 4 ? digits[^4..] : null;
                        continue;
                    }
                    if (v == "") { if (col.Required) r.Errors.Add($"{col.Header} is required."); continue; }
                    if (v.Length > col.Max) r.Errors.Add($"{col.Header} is longer than {col.Max} characters.");
                    r.Values[col.Header] = v;
                }

                // an ID number that looks like an Aadhaar number is also reduced to the last 4 digits
                if (r.Values.TryGetValue("IDNo", out var idno) && Regex.IsMatch(Regex.Replace(idno, @"[\s-]", ""), @"^\d{12}$"))
                    r.Values["IDNo"] = "XXXXXXXX" + Regex.Replace(idno, @"\D", "")[^4..];

                r.CandidateId = r.Get("CandidateID"); r.Name = r.Get("FullName"); r.Email = r.Get("EmailID");

                var g = (r.Get("Gender") ?? "").ToLowerInvariant();
                r.Gender = g switch { "male" or "m" => "Male", "female" or "f" => "Female", "transgender" or "other" or "others" or "third gender" => "Other", _ => null };
                if (g != "" && r.Gender == null) r.Errors.Add($"Gender '{r.Get("Gender")}' is not Male, Female or Other.");

                var dob = r.Get("DateofBirth");
                if (dob != null)
                {
                    if (DateTime.TryParseExact(dob, new[] { "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "yyyy-MM-dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                    {
                        r.DOB = d.Date;
                        var age = DateTime.Today.Year - d.Year - (d.Date > DateTime.Today.AddYears(-(DateTime.Today.Year - d.Year)) ? 1 : 0);
                        if (age < 14) r.Errors.Add($"Date of birth {dob} makes the candidate younger than 14.");
                        else if (age > 70) r.Errors.Add($"Date of birth {dob} makes the candidate older than 70.");
                        else if (age < 18) r.Warnings.Add($"Candidate is under 18 (age {age}).");
                    }
                    else r.Errors.Add($"DateofBirth '{dob}' is not a valid date (use dd/MM/yyyy).");
                }

                var mob = Regex.Replace(r.Get("MobileNo") ?? "", @"\D", "");
                if (mob.Length == 12 && mob.StartsWith("91")) mob = mob[2..];
                r.Mobile = mob;
                if (r.Get("MobileNo") != null && mob.Length != 10) r.Errors.Add("MobileNo must be 10 digits.");

                if (r.Email != null && !Regex.IsMatch(r.Email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) r.Warnings.Add("EmailID looks invalid.");
                foreach (var pin in new[] { "PermanentAddressPINCode", "CommunicationAddressPINCode" })
                    if (r.Get(pin) is string p && !Regex.IsMatch(p, @"^\d{6}$")) r.Errors.Add($"{pin} must be 6 digits.");
                if (string.Equals(r.Get("Disability"), "Yes", StringComparison.OrdinalIgnoreCase) && r.Get("TypeofDisability") == null)
                    r.Warnings.Add("Disability is Yes but TypeofDisability is blank.");

                rows.Add(r);
            }
            if (rows.Count == 0) errors.Add("The sheet has no candidate rows.");
            return (rows, errors);
        }
    }
}
