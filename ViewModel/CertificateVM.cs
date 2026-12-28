namespace TSSC.Unified.ViewModel
{
    public class CertBatchItemVM
    {
        public int BatchRecordId { get; set; }
        public string BatchCode { get; set; } = "";
        public string? ProjectName { get; set; }
        public string? TpName { get; set; }
        public int Passed { get; set; }
        public int Issued { get; set; }
        public int Pending => Passed - Issued;
    }

    public class CertCandidateRow
    {
        public int CandidateId { get; set; }
        public string Key { get; set; } = "";              // Candidate ID shown to people (SourceCandidateId)
        public string Name { get; set; } = "";
        public DateTime PassDate { get; set; }
        public int? CertificateId { get; set; }
        public string? CertificateNumber { get; set; }
        public string? Status { get; set; }                // Issued | Revoked | null (not generated)
        public bool HasPdf { get; set; }
        public DateTime? GeneratedOn { get; set; }
    }

    public class CertBatchVM
    {
        public int BatchRecordId { get; set; }
        public string BatchCode { get; set; } = "";
        public string? ProjectName { get; set; }
        public string? TpName { get; set; }
        public string? JobRole { get; set; }
        public bool CanGenerate { get; set; }              // Certification Team only
        public bool CertificateOnly { get; set; }          // Training Partner: show only generated certificates
        public List<CertCandidateRow> Rows { get; set; } = new();
        public int Pending => Rows.Count(r => r.CertificateId == null);
        public int IssuedCount => Rows.Count(r => r.CertificateId != null && r.Status == "Issued");
    }

    public class CertVerifyVM
    {
        public bool Found { get; set; }
        public bool Valid { get; set; }
        public string? Name { get; set; }
        public string? Course { get; set; }
        public string? Number { get; set; }
        public DateTime? Date { get; set; }
    }
}
