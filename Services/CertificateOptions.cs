namespace TSSC.Unified.Services
{
    // Bound from appsettings "Certificate" section. Every value has a default, so the section is optional.
    public class CertificateOptions
    {
        // Background picture under wwwroot: logos, signature and faint pattern only.
        // The frame, heading and all text are drawn by CertificatePdf (sharp vector graphics).
        public string TemplateFile { get; set; } = "certificate-templates/csr-certificate-bg.jpg";
        public string? VerifyBaseUrl { get; set; }              // e.g. https://erp.tsscindia.com ; falls back to AbsPath
        public bool TitleCaseNames { get; set; } = true;        // "RAHUL KUMAR" -> "Rahul Kumar"

        public string CompletionText { get; set; } = "has completed the skill course";   // line under the name
        public string SignatoryName { get; set; } = "Akhil Gupta";                               // printed under the signature line
        public string SignatoryTitle { get; set; } = "President, TSSC";
    }
}
