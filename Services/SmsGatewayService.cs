namespace TSSC.Unified.Services
{
    public class SmsGatewayService
    {
        private readonly HttpClient _httpClient;
        private readonly IConfiguration _configuration;

        public SmsGatewayService(
            HttpClient httpClient,
            IConfiguration configuration)
        {
            _httpClient = httpClient;
            _configuration = configuration;
        }

        public async Task SendSmsAsync(
            string mobileNumber,
            string message)
        {
            var url = _configuration["SmsGateway:Url"];

            var username = _configuration["SmsGateway:Username"];
            var password = _configuration["SmsGateway:Password"];
            var senderId = _configuration["SmsGateway:SenderId"];
            var dltContentId = _configuration["SmsGateway:DltContentId"];

            if (string.IsNullOrWhiteSpace(url) ||
                string.IsNullOrWhiteSpace(username) ||
                string.IsNullOrWhiteSpace(password) ||
                string.IsNullOrWhiteSpace(senderId) ||
                string.IsNullOrWhiteSpace(dltContentId))
            {
                throw new InvalidOperationException(
                    "SMS Gateway configuration is missing.");
            }

            var parameters = new Dictionary<string, string>
            {
                ["username"] = username,
                ["password"] = password,
                ["unicode"] = "false",
                ["from"] = senderId,
                ["to"] = mobileNumber,
                ["text"] = message,
                ["dltContentId"] = dltContentId
            };

            var entityId =
                _configuration["SmsGateway:DltPrincipalEntityId"];

            if (!string.IsNullOrWhiteSpace(entityId))
            {
                parameters["dltPrincipalEntityId"] = entityId;
            }

            using var content = new FormUrlEncodedContent(parameters);

            var response = await _httpClient.PostAsync(url, content);

            var responseBody =
                await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(
                    $"SMS sending failed: {responseBody}");
            }
        }
    }
}
