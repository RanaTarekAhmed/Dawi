using Dawi.Models;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Dawi.Services
{
    public class SmtpEmailSender : IEmailSender
    {
        private readonly EmailSettings _settings;

        public SmtpEmailSender(IOptions<EmailSettings> options)
        {
            _settings = options.Value;
        }

        public async Task SendAsync(string toEmail, string subject, string htmlBody, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(_settings.Smtp.Host))
                throw new InvalidOperationException("Email:Smtp:Host غير مهيأ في appsettings.");
            if (string.IsNullOrWhiteSpace(_settings.From))
                throw new InvalidOperationException("Email:From غير مهيأ في appsettings.");

            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(_settings.FromName, _settings.From));
            message.To.Add(MailboxAddress.Parse(toEmail));
            message.Subject = subject;
            message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

            var socketOptions = !_settings.Smtp.EnableSsl
                ? SecureSocketOptions.None
                : _settings.Smtp.Port == 465
                    ? SecureSocketOptions.SslOnConnect
                    : SecureSocketOptions.StartTls;

            using var client = new SmtpClient();
            client.Timeout = 20000;

            await client.ConnectAsync(_settings.Smtp.Host, _settings.Smtp.Port, socketOptions, cancellationToken);

            if (!string.IsNullOrWhiteSpace(_settings.Smtp.UserName))
                await client.AuthenticateAsync(_settings.Smtp.UserName, _settings.Smtp.Password, cancellationToken);

            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
        }
    }
}
