namespace Dawi.Services
{
    /// <summary>
    /// يُستخدم عندما يكون SMTP غير مهيأ في بيئة الإنتاج.
    /// الموقع يعمل بشكل طبيعي، لكن أي محاولة لإرسال بريد (كود التحقق)
    /// تُرجع رسالة واضحة بدلًا من إيقاف التطبيق بالكامل عند بدء التشغيل.
    /// </summary>
    public class UnconfiguredEmailSender : IEmailSender
    {
        private readonly ILogger<UnconfiguredEmailSender> _logger;

        public UnconfiguredEmailSender(ILogger<UnconfiguredEmailSender> logger)
        {
            _logger = logger;
        }

        public Task SendAsync(string toEmail, string subject, string htmlBody, CancellationToken cancellationToken = default)
        {
            _logger.LogError("Cannot send email to {Email}: SMTP is not configured.", toEmail);

            throw new InvalidOperationException(
                "خدمة البريد غير مهيأة على السيرفر. أضف Email__Smtp__Host وEmail__Smtp__UserName " +
                "وEmail__Smtp__Password وEmail__From في متغيرات البيئة ثم أعد تشغيل التطبيق.");
        }
    }
}
