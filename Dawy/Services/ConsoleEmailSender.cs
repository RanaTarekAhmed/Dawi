using Microsoft.Extensions.Logging;

namespace Dawi.Services
{
    /// <summary>
    /// مزود تطوير فقط: يطبع محتوى الرسالة في اللوج بدل إرسالها.
    /// لا يُستخدم في الإنتاج.
    /// </summary>
    public class ConsoleEmailSender : IEmailSender
    {
        private readonly ILogger<ConsoleEmailSender> _logger;

        public ConsoleEmailSender(ILogger<ConsoleEmailSender> logger)
        {
            _logger = logger;
        }

        public Task SendAsync(string toEmail, string subject, string htmlBody, CancellationToken cancellationToken = default)
        {
            _logger.LogWarning(
                "EMAIL (Console provider) -> To: {ToEmail} | Subject: {Subject} | Body: {Body}",
                toEmail, subject, htmlBody);

            return Task.CompletedTask;
        }
    }
}
