namespace TSSC.Unified.ViewModel
{
    public class PayUCheckoutViewModel
    {
        public string PaymentUrl { get; set; } = "";
        public Dictionary<string, string> Parameters { get; set; } = new();
    }
}
