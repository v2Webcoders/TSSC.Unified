using System.Linq.Expressions;
using TSSC.Unified.Models;

namespace TSSC.Unified.Services
{
    // One place that says which batches are ready for assessment work (CSR and Paid).
    public static class AssessmentRules
    {
        // Scheduling and marks upload:
        //   CSR  - training completed
        //   Paid - Philomena has requested the assessment (she can only do so after Finance verified the payment)
        public static readonly Expression<Func<Batch, bool>> Ready = b =>
            (b.Status == "Approved" || b.Status == "Completed") &&
            ((b.TemplateType == "CSR" && b.TrainingCompletedOn != null) ||
             (b.TemplateType == "Paid" && b.AssessmentRequestedOn != null));

        // Certificates are issued by the portal for CSR, and for Paid batches on the "Portal" route only
        // (SIDH-route candidates see their results on SIDH).
        public static readonly Expression<Func<Batch, bool>> Certifiable = b =>
            (b.Status == "Approved" || b.Status == "Completed") && b.TrainingCompletedOn != null &&
            (b.TemplateType == "CSR" ||
             (b.TemplateType == "Paid" && b.AssessmentRoute == "Portal" && b.AssessmentRequestedOn != null));

        private static readonly Func<Batch, bool> ReadyCompiled = Ready.Compile();
        public static bool IsReady(Batch b) => ReadyCompiled(b);
    }
}
