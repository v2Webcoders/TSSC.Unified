using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using TSSC.Unified.Services;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    // Finance Team verifies (or rejects) successful PayU payments of Paid batches.
    [Area("HRMS")]
    [Authorize(Roles = "FinancePaid")]
    public class PaidPaymentsController : Controller
    {
        private readonly BatchPaymentService _pay;
        public PaidPaymentsController(BatchPaymentService pay) { _pay = pay; }

        [HttpGet]
        public async Task<IActionResult> Index(string? scope)
        {
            scope = scope is "verified" or "all" ? scope : "pending";
            ViewData["Scope"] = scope;
            return View(await _pay.GetFinanceItemsAsync(scope));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Decide(int paymentId, bool verify, string? remarks)
        {
            var error = await _pay.DecideAsync(paymentId, verify, User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", remarks);
            if (error != null) TempData["ErrorMessage"] = error;
            else TempData["SuccessMessage"] = verify ? "Payment verified. The batch can now go for assessment request." : "Payment rejected. The Training Partner can pay again.";
            return RedirectToAction(nameof(Index));
        }
    }
}
