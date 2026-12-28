using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TSSC.Unified.Services
{
    // PayU helper that reuses the portal's existing config: PayU:Key, PayU:Salt, PayU:PaymentUrl
    // Optional: PayU:VerifyUrl (defaults to the test or live PayU "verify_payment" endpoint, chosen from PaymentUrl).
    // Register:  builder.Services.AddHttpClient<PayUService>();
    public class PayUService
    {
        private readonly HttpClient _http;
        private readonly IConfiguration _config;
        public PayUService(HttpClient http, IConfiguration config) { _http = http; _config = config; }

        public string Key => _config["PayU:Key"] ?? throw new InvalidOperationException("PayU configuration is missing.");
        private string Salt => _config["PayU:Salt"] ?? throw new InvalidOperationException("PayU configuration is missing.");
        public string PaymentUrl => _config["PayU:PaymentUrl"] ?? throw new InvalidOperationException("PayU configuration is missing.");

        private static string Sha512(string s) => Convert.ToHexString(SHA512.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();

        public static string FormatAmount(decimal a) => a.ToString("0.00", CultureInfo.InvariantCulture);
        public static string NewTxnId() => "TSSC" + Guid.NewGuid().ToString("N")[..20];           // max 25 characters

        // Same hash as the affiliation-fee payment
        public Dictionary<string, string> BuildCheckoutParameters(string txnid, decimal amount, string productInfo,
            string firstName, string email, string phone, string surl, string furl, string udf1)
        {
            var amt = FormatAmount(amount);
            string udf2 = "", udf3 = "", udf4 = "", udf5 = "";
            var hash = Sha512($"{Key}|{txnid}|{amt}|{productInfo}|{firstName}|{email}|" +
                              $"{udf1}|{udf2}|{udf3}|{udf4}|{udf5}||||||{Salt}");
            return new Dictionary<string, string>
            {
                ["key"] = Key, ["txnid"] = txnid, ["amount"] = amt, ["productinfo"] = productInfo,
                ["firstname"] = firstName, ["email"] = email, ["phone"] = phone,
                ["surl"] = surl, ["furl"] = furl,
                ["udf1"] = udf1, ["udf2"] = "", ["udf3"] = "", ["udf4"] = "", ["udf5"] = "",
                ["hash"] = hash
            };
        }

        // PayU response hash: [additionalCharges|]salt|status||||||udf5|udf4|udf3|udf2|udf1|email|firstname|productinfo|amount|txnid|key
        public bool VerifyResponseHash(IDictionary<string, string> f)
        {
            string G(string k) => f.TryGetValue(k, out var v) ? v : "";
            var s = $"{Salt}|{G("status")}||||||{G("udf5")}|{G("udf4")}|{G("udf3")}|{G("udf2")}|{G("udf1")}|{G("email")}|{G("firstname")}|{G("productinfo")}|{G("amount")}|{G("txnid")}|{Key}";
            if (!string.IsNullOrEmpty(G("additionalCharges"))) s = G("additionalCharges") + "|" + s;
            var expected = Sha512(s);
            return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(G("hash").ToLowerInvariant()));
        }

        public record VerifyResult(string Status, string? MihPayId, decimal? Amount);

        // For "Check payment status" when the browser never came back from PayU
        public async Task<VerifyResult?> VerifyPaymentAsync(string txnid)
        {
            var url = _config["PayU:VerifyUrl"] ??
                (PaymentUrl.Contains("test.payu.in", StringComparison.OrdinalIgnoreCase)
                    ? "https://test.payu.in/merchant/postservice.php?form=2"
                    : "https://info.payu.in/merchant/postservice.php?form=2");
            const string command = "verify_payment";
            var form = new Dictionary<string, string>
            {
                ["key"] = Key, ["command"] = command, ["var1"] = txnid,
                ["hash"] = Sha512($"{Key}|{command}|{txnid}|{Salt}")
            };
            using var res = await _http.PostAsync(url, new FormUrlEncodedContent(form));
            if (!res.IsSuccessStatusCode) return null;
            try
            {
                using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
                if (!doc.RootElement.TryGetProperty("transaction_details", out var td) ||
                    td.ValueKind != JsonValueKind.Object || !td.TryGetProperty(txnid, out var t)) return null;
                string S(string n) => t.TryGetProperty(n, out var v) ? (v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ToString()) : "";
                decimal? amt = decimal.TryParse(S("amt"), NumberStyles.Number, CultureInfo.InvariantCulture, out var a) ? a : null;
                return new VerifyResult(S("status"), S("mihpayid"), amt);
            }
            catch { return null; }
        }
    }
}
