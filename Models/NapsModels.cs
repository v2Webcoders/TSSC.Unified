using System.ComponentModel.DataAnnotations;

namespace TSSC.Unified.Models
{
    // One row per uploaded file, so old uploads are kept
    public class NapsUpload
    {
        public int Id { get; set; }
        [MaxLength(10)] public string FinancialYear { get; set; } = "";
        [MaxLength(260)] public string FileName { get; set; } = "";
        [MaxLength(450)] public string? UploadedBy { get; set; }
        public DateTime UploadedOn { get; set; }

        public List<NapsIndustry> Industries { get; set; } = new();
        public List<NapsTeam> Teams { get; set; } = new();
        public List<NapsContractStatus> Statuses { get; set; } = new();
    }

    // Sheet: Industries
    public class NapsIndustry
    {
        public int Id { get; set; }
        public int NapsUploadId { get; set; }
        public NapsUpload? NapsUpload { get; set; }

        public int? SNo { get; set; }
        public DateTime? JoiningDate { get; set; }
        [MaxLength(250)] public string EstablishmentName { get; set; } = "";
        [MaxLength(20)] public string? CompanyType { get; set; }
        [MaxLength(150)] public string? CompanySPOC { get; set; }
        [MaxLength(50)] public string? ContactNo { get; set; }
        [MaxLength(256)] public string? Email { get; set; }
        [MaxLength(100)] public string? State { get; set; }
        [MaxLength(20)] public string? CompanyStatus { get; set; }
        public int TotalEmployees { get; set; }
        public int ContractsGenerated { get; set; }
        public int Verified { get; set; }
        [MaxLength(200)] public string? JobRole { get; set; }
        [MaxLength(100)] public string? TSSC_BH { get; set; }
        [MaxLength(200)] public string? TPAName { get; set; }
        [MaxLength(20)] public string? ContractType { get; set; }
    }

    // Sheet: Teams
    public class NapsTeam
    {
        public int Id { get; set; }
        public int NapsUploadId { get; set; }
        public NapsUpload? NapsUpload { get; set; }

        [MaxLength(100)] public string BusinessTeam { get; set; } = "";
        public int AnnualTarget { get; set; }
        public int CentralCompanies { get; set; }
        public int StateCompanies { get; set; }
        public int TotalTPAs { get; set; }
        public int ActiveTPAs { get; set; }
        public int Apr { get; set; }
        public int May { get; set; }
        public int Jun { get; set; }
        public int Jul { get; set; }
        public int Aug { get; set; }
        public int Sep { get; set; }
        public int Oct { get; set; }
        public int Nov { get; set; }
        public int Dec { get; set; }
        public int Jan { get; set; }
        public int Feb { get; set; }
        public int Mar { get; set; }
    }

    // Sheet: Status
    public class NapsContractStatus
    {
        public int Id { get; set; }
        public int NapsUploadId { get; set; }
        public NapsUpload? NapsUpload { get; set; }

        [MaxLength(150)] public string ContractStatus { get; set; } = "";
        public int Central { get; set; }
        public int State { get; set; }
    }
}
