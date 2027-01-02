using System.Linq.Expressions;
using TSSC.Unified.Models;

namespace TSSC.Unified.Services
{
    // One place that says which batches are ready for assessment work (CSR and Paid) and which can be certified (CSR, Paid, Government).
    // Replaces the Step 12 file. Needs the new Batch property GovAssessmentApprovedOn (see Patches/Batch_property.txt).
    public static class AssessmentRules
    {
        // Scheduling and marks upload (the old CSR/Paid screens):
        //   CSR  - training completed
        //   Paid - Philomena has requested the assessment (she can only do so after Finance verified the payment)
        // Government batches use their own screens (Government Assessment), so they are not listed here.
        public static readonly Expression<Func<Batch, bool>> Ready = b =>
            (b.Status == "Approved" || b.Status == "Completed") &&
            ((b.TemplateType == "CSR" && b.TrainingCompletedOn != null) ||
             (b.TemplateType == "Paid" && b.AssessmentRequestedOn != null));

        // Certificates are issued by the portal for CSR, for Paid batches on the "Portal" route only,
        // and for Government batches once the Assessment Team has approved the agency's results.
        public static readonly Expression<Func<Batch, bool>> Certifiable = b =>
            (b.Status == "Approved" || b.Status == "Completed") &&
            ((b.TrainingCompletedOn != null &&
              (b.TemplateType == "CSR" ||
               (b.TemplateType == "Paid" && b.AssessmentRoute == "Portal" && b.AssessmentRequestedOn != null))) ||
             (b.TemplateType == "Government" && b.GovAssessmentApprovedOn != null));

        private static readonly Func<Batch, bool> ReadyCompiled = Ready.Compile();
        public static bool IsReady(Batch b) => ReadyCompiled(b);
    }
}
