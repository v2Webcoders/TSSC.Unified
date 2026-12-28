using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TSSC.Unified.Services;

namespace TSSC.Unified.Controllers
{
    // Public page opened by scanning the QR code on a certificate. No login.
    [AllowAnonymous]
    public class CertificateVerifyController : Controller
    {
        private readonly CertificateService _certs;
        public CertificateVerifyController(CertificateService certs) { _certs = certs; }

        [HttpGet("verify/{token}")]
        public async Task<IActionResult> Index(string token)
        {
            var vm = await _certs.VerifyAsync(token);
            if (!vm.Found) Response.StatusCode = 404;
            return View(vm);
        }
    }
}
