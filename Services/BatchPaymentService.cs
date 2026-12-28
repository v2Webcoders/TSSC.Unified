using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using TSSC.Unified.Models;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Services
{
    // Paid batch assessment-fee payment. Register: builder.Services.AddScoped<BatchPaymentService>();
    // Rules: amount = fee per candidate x enrolled candidates, taken from the database (never from the browser).
    //        One full payment per batch (database enforces it). Finance verifies every successful payment.
    public class BatchPaymentService
    {
        private readonly AppdbContext _db;
        private readonly PayUService _payu;
        public BatchPaymentService(AppdbContext db, PayUService payu) { _db = db; _payu = payu; }

        public Task<Batch?> GetPaidBatchAsync(int id) =>
            _db.Batches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id && b.TemplateType == "Paid" && b.Status == "Approved");

        public async Task<BatchPaymentVM?> GetInfoAsync(int batchId)
        {
            var b = await GetPaidBatchAsync(batchId);
            if (b == null) return null;

            var proj = await _db.AdminProjects.AsNoTracking().Where(p => p.ProjectId == b.ProjectId)
                .Select(p => new { p.ProjectName, Cost = (decimal?)p.ProjectCost, Fee = p.AssessmentFeePerCandidate }).FirstOrDefaultAsync();
            var candidates = await _db.BatchCandidates.CountAsync(x => x.BatchRecordId == batchId && x.Status == "Enrolled");
            var pays = await _db.BatchPayments.AsNoTracking().Where(p => p.BatchRecordId == batchId).OrderByDescending(p => p.Id).ToListAsync();

            var vm = new BatchPaymentVM
            {
                BatchRecordId = b.Id, BatchCode = b.BatchId, ProjectName = proj?.ProjectName, ProjectBudget = proj?.Cost,
                FeePerCandidate = proj?.Fee, Candidates = candidates, TrainingCompleted = b.TrainingCompletedOn != null,
                TotalAmount = (proj?.Fee ?? 0) * candidates,
                HasPendingCheck = pays.Any(p => p.Status == "Initiated"),
                Payments = pays.Select(p => new BatchPaymentRowVM
                {
                    Id = p.Id, Amount = p.Amount, CandidateCount = p.CandidateCount, Status = p.Status, TransactionId = p.GatewayOrderId,
                    PaymentId = p.GatewayPaymentId, InitiatedOn = p.InitiatedOn, PaidOn = p.PaidOn, VerifiedOn = p.VerifiedOn,
                    Remarks = p.Status == "Rejected" || p.Status == "Verified" ? p.VerifyRemarks : p.FailureReason
                }).ToList()
            };

            if (pays.Any(p => p.Status == "Verified")) { vm.State = "Verified"; vm.AmountDue = 0; }
            else if (pays.Any(p => p.Status == "Paid")) { vm.State = "AwaitingVerification"; vm.AmountDue = 0; }
            else if (!vm.TrainingCompleted) { vm.State = "NotReady"; vm.BlockReason = "Mark the training as completed first."; vm.AmountDue = vm.TotalAmount; }
            else if (proj?.Fee == null || proj.Fee <= 0) { vm.State = "NotReady"; vm.BlockReason = "The assessment fee for this project is not set yet. Contact the Paid Programs team."; }
            else if (candidates == 0) { vm.State = "NotReady"; vm.BlockReason = "This batch has no enrolled candidates."; }
            else { vm.State = "Due"; vm.AmountDue = vm.TotalAmount; vm.CanPay = true; }
            return vm;
        }

        // ---- Pay Now ----
        public async Task<(string? error, Dictionary<string, string>? parameters)> InitiateAsync(
            int batchId, TPRegistration tp, string userId, string surl)
        {
            var info = await GetInfoAsync(batchId);
            if (info == null || !info.CanPay) return (info?.BlockReason ?? "Payment is not available for this batch.", null);

            var email = tp.Email; var phone = tp.MobileNumber;
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(phone))
                return ("Applicant email or mobile number is missing.", null);
            var firstName = !string.IsNullOrWhiteSpace(tp.SpocName) ? tp.SpocName.Trim() : tp.AuthorizedSignatoryName?.Trim() ?? "Applicant";

            // an earlier attempt that never came back is closed; its late success can still be picked up by "Check payment status"
            var open = await _db.BatchPayments.Where(p => p.BatchRecordId == batchId && p.Status == "Initiated").ToListAsync();
            foreach (var o in open) { o.Status = "Failed"; o.FailureReason = "Not completed (new attempt started)."; }

            var txnid = PayUService.NewTxnId();
            _db.BatchPayments.Add(new BatchPayment
            {
                BatchRecordId = batchId, Amount = info.TotalAmount, FeePerCandidate = info.FeePerCandidate!.Value,
                CandidateCount = info.Candidates, Gateway = "PayU", GatewayOrderId = txnid, Status = "Initiated",
                InitiatedByUserId = userId, InitiatedOn = DateTime.UtcNow
            });
            await _db.SaveChangesAsync();

            var parameters = _payu.BuildCheckoutParameters(txnid, info.TotalAmount, $"TSSC Assessment Fee {info.BatchCode}",
                firstName, email, phone, surl, surl, batchId.ToString());
            return (null, parameters);
        }

        // ---- PayU posts the result back here ----
        public async Task<(int? batchId, bool success, string message)> HandleResponseAsync(IDictionary<string, string> f)
        {
            string G(string k) => f.TryGetValue(k, out var v) ? v : "";
            var txnid = G("txnid");
            var p = string.IsNullOrEmpty(txnid) ? null : await _db.BatchPayments.FirstOrDefaultAsync(x => x.GatewayOrderId == txnid);
            if (p == null) return (null, false, "Unknown payment reference.");
            if (!_payu.VerifyResponseHash(f) || G("key") != _payu.Key) return (p.BatchRecordId, false, "Payment response could not be verified. If money was deducted, use \"Check payment status\".");

            if (G("status").Equals("success", StringComparison.OrdinalIgnoreCase))
            {
                if (G("amount") != PayUService.FormatAmount(p.Amount))
                    return (p.BatchRecordId, false, "Paid amount does not match the amount due. Contact Finance.");
                return await MarkPaidAsync(p, G("mihpayid"));
            }
            if (p.Status == "Initiated")
            {
                p.Status = "Failed";
                p.FailureReason = Trim(string.IsNullOrEmpty(G("error_Message")) ? G("field9") : G("error_Message"));
                await _db.SaveChangesAsync();
            }
            return (p.BatchRecordId, false, "Payment was not successful. You can try again.");
        }

        private async Task<(int? batchId, bool success, string message)> MarkPaidAsync(BatchPayment p, string? mihpayid)
        {
            if (p.Status == "Paid" || p.Status == "Verified") return (p.BatchRecordId, true, "Payment received.");
            p.Status = "Paid"; p.PaidOn = DateTime.UtcNow; p.GatewayPaymentId = string.IsNullOrEmpty(mihpayid) ? null : mihpayid; p.FailureReason = null;
            try { await _db.SaveChangesAsync(); }
            catch (DbUpdateException)        // another payment is already Paid/Verified for this batch
            {
                _db.ChangeTracker.Clear();
                return (p.BatchRecordId, false, "This batch already has a payment. The extra payment will be refunded by Finance.");
            }
            return (p.BatchRecordId, true, "Payment received. Finance will verify it.");
        }

        // ---- "Check payment status" for a payment that never came back ----
        public async Task<string> CheckStatusAsync(int batchId)
        {
            var list = await _db.BatchPayments.Where(p => p.BatchRecordId == batchId && (p.Status == "Initiated" || p.Status == "Failed"))
                .OrderByDescending(p => p.Id).Take(3).ToListAsync();
            if (list.Count == 0) return "No pending payment to check.";
            foreach (var p in list)
            {
                var r = await _payu.VerifyPaymentAsync(p.GatewayOrderId);
                if (r != null && r.Status.Equals("success", StringComparison.OrdinalIgnoreCase) && r.Amount == p.Amount)
                    return (await MarkPaidAsync(p, r.MihPayId)).message;
            }
            return "No successful payment found at PayU for this batch.";
        }

        // ---- Finance ----
        public async Task<List<FinancePaymentItemVM>> GetFinanceItemsAsync(string scope)
        {
            var q = _db.BatchPayments.AsNoTracking().AsQueryable();
            q = scope switch
            {
                "verified" => q.Where(p => p.Status == "Verified"),
                "all" => q.Where(p => p.Status != "Initiated"),
                _ => q.Where(p => p.Status == "Paid")
            };
            return await (from p in q
                          join b in _db.Batches on p.BatchRecordId equals b.Id
                          join t in _db.TPRegistrations on b.TPId equals t.Id into tj from t in tj.DefaultIfEmpty()
                          join pr in _db.AdminProjects on b.ProjectId equals pr.ProjectId into pj from pr in pj.DefaultIfEmpty()
                          orderby p.PaidOn descending, p.Id descending
                          select new FinancePaymentItemVM
                          {
                              PaymentId = p.Id, BatchRecordId = b.Id, BatchCode = b.BatchId, ProjectName = pr != null ? pr.ProjectName : null,
                              TpName = t != null ? t.OrganizationName : null, CandidateCount = p.CandidateCount, FeePerCandidate = p.FeePerCandidate,
                              Amount = p.Amount, Status = p.Status, TransactionId = p.GatewayOrderId, GatewayPaymentId = p.GatewayPaymentId,
                              PaidOn = p.PaidOn, VerifiedOn = p.VerifiedOn, Remarks = p.VerifyRemarks ?? p.FailureReason
                          }).ToListAsync();
        }

        public async Task<string?> DecideAsync(int paymentId, bool verify, string userId, string? remarks)
        {
            var p = await _db.BatchPayments.FirstOrDefaultAsync(x => x.Id == paymentId);
            if (p == null || p.Status != "Paid") return "This payment is not waiting for verification.";
            remarks = string.IsNullOrWhiteSpace(remarks) ? null : Trim(remarks.Trim());
            if (!verify && remarks == null) return "Enter remarks to reject a payment.";
            p.Status = verify ? "Verified" : "Rejected";
            p.VerifiedOn = DateTime.UtcNow; p.VerifiedByUserId = userId; p.VerifyRemarks = remarks;
            await _db.SaveChangesAsync();
            return null;
        }

        private static string Trim(string s) => s.Length > 500 ? s[..500] : s;
    }
}
