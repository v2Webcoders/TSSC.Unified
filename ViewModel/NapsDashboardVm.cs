using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using TSSC.Unified.Models;

namespace TSSC.Unified.ViewModel
{
    public class NapsDashboardVm
    {
        // Used by NapsController to check the Teams sheet headings
        public static readonly string[] MonthNames =
            { "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec", "Jan", "Feb", "Mar" };

        public string EmployeeName { get; set; } = "";
        public List<NapsUploadRow> Uploads { get; set; } = new();   // oldest first, the last one is current
        public NapsReportVm? Report { get; set; }                   // null until the first upload

        // The default encoder escapes < and >, so this is safe inside a script tag
        public static string ToJson(object? value) =>
            JsonSerializer.Serialize(value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }

    public class NapsUploadRow
    {
        public int Id { get; set; }
        public string FinancialYear { get; set; } = "";
        public string FileName { get; set; } = "";
        public string UploadedBy { get; set; } = "";
        public string UploadedOn { get; set; } = "";                // IST
    }

    // One upload, in the shape naps-dashboard.js reads
    public class NapsReportVm
    {
        public int Id { get; set; }
        public List<object?[]> Teams { get; set; } = new();
        public List<object?[]> Statuses { get; set; } = new();
        public List<object?[]> Companies { get; set; } = new();

        public static NapsReportVm From(int id, List<NapsTeam> teams,
            List<NapsContractStatus> statuses, List<NapsIndustry> companies) => new()
            {
                Id = id,
                Teams = teams.Select(t => new object?[]
                {
                t.BusinessTeam, t.AnnualTarget, t.CentralCompanies, t.StateCompanies, t.TotalTPAs, t.ActiveTPAs,
                t.Apr, t.May, t.Jun, t.Jul, t.Aug, t.Sep, t.Oct, t.Nov, t.Dec, t.Jan, t.Feb, t.Mar
                }).ToList(),
                Statuses = statuses.Select(s => new object?[] { s.ContractStatus, s.Central, s.State }).ToList(),
                // Same order as the columns of the Industries sheet
                Companies = companies.Select(c => new object?[]
                {
                c.SNo, c.JoiningDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), c.EstablishmentName,
                c.CompanyType, c.CompanySPOC, c.ContactNo, c.Email, c.State, c.CompanyStatus, c.TotalEmployees,
                c.ContractsGenerated, c.Verified, c.JobRole, c.TSSC_BH, c.TPAName, c.ContractType
                }).ToList()
            };
    }
}
