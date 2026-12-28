using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using System.Security.Claims;
using TSSC.Unified.Models;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;     // PayUCheckoutViewModel - change this using if yours is in another namespace

namespace TSSC.Unified.Areas.TP.Controllers
{
    // Paid batch: Training Partner pays the assessment fee through PayU (same merchant config as the affiliation fee).
    [Area("TP")]
    [Authorize(Roles = "TrainingPartner")]
    public class TPBatchPaymentController : Controller
    {
        // your existing PayU checkout view (the one InitiatePayment returns); adjust the path if it lives elsewhere
        private const string CheckoutView = "~/Areas/TP/Views/Registration/PayUCheckout.cshtml";

        private readonly AppdbContext _db;
        private readonly BatchPaymentService _pay;
        private readonly PayUService _payu;
        public TPBatchPaymentController(AppdbContext db, BatchPaymentService pay, PayUService payu) { _db = db; _pay = pay; _payu = payu; }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        private async Task<TPRegistration?> MyTpAsync() =>
            await _db.TPRegistrations.AsNoTracking().FirstOrDefaultAsync(t => t.ApplicationUserId == UserId);

        private async Task<bool> OwnsAsync(int batchId, int tpId) =>
            await _db.Batches.AsNoTracking().AnyAsync(b => b.Id == batchId && b.TPId == tpId && b.TemplateType == "Paid");

        [HttpGet]
        public async Task<IActionResult> Index(int id)
        {
            var tp = await MyTpAsync();
            if (tp == null || !await OwnsAsync(id, tp.Id)) return NotFound();
            var vm = await _pay.GetInfoAsync(id);
            return vm == null ? NotFound() : View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Pay(int id)
        {
            var tp = await MyTpAsync();
            if (tp == null || !await OwnsAsync(id, tp.Id)) return NotFound();

            var surl = Url.Action("PayUResponse", "TPBatchPayment", new { area = "TP" }, Request.Scheme)!;
            var (error, parameters) = await _pay.InitiateAsync(id, tp, UserId, surl);
            if (error != null)
            {
                TempData["ErrorMessage"] = error;
                return RedirectToAction(nameof(Index), new { id });
            }
            return View(CheckoutView, new PayUCheckoutViewModel { PaymentUrl = _payu.PaymentUrl, Parameters = parameters! });
        }

        // PayU posts the result here (browser redirect from PayU). The hash is verified, so no login or antiforgery token is needed.
        [HttpPost, AllowAnonymous, IgnoreAntiforgeryToken]
        public async Task<IActionResult> PayUResponse()
        {
            var form = Request.Form.ToDictionary(k => k.Key, v => v.Value.ToString());
            var (batchId, success, message) = await _pay.HandleResponseAsync(form);
            TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
            return batchId == null ? Redirect("/") : RedirectToAction(nameof(Index), new { id = batchId });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CheckStatus(int id)
        {
            var tp = await MyTpAsync();
            if (tp == null || !await OwnsAsync(id, tp.Id)) return NotFound();
            TempData["SuccessMessage"] = await _pay.CheckStatusAsync(id);
            return RedirectToAction(nameof(Index), new { id });
        }
    }
}
