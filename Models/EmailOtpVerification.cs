namespace TSSC.Unified.Models
{
    public class EmailOtpVerification
    {
        public int Id { get; set; }
        public string Email { get; set; } = string.Empty;
        public string OTP { get; set; } = string.Empty;
        public DateTime ExpiryTime { get; set; }
        public bool IsVerified { get; set; }
        public int Attempts { get; set; }
        public DateTime CreatedDate { get; set; }
    }
}
