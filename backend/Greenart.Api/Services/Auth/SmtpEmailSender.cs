using System.Net;
using System.Net.Mail;

namespace Greenart.Api.Services.Auth;

public interface IEmailSender
{
    Task<bool> SendOtpEmailAsync(string toEmail, string fullName, string otpCode, CancellationToken cancellationToken);
}

public sealed class SmtpEmailSender(ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task<bool> SendOtpEmailAsync(
        string toEmail,
        string fullName,
        string otpCode,
        CancellationToken cancellationToken)
    {
        var host = Environment.GetEnvironmentVariable("SMTP_HOST")?.Trim();
        var portRaw = Environment.GetEnvironmentVariable("SMTP_PORT")?.Trim();
        var sslRaw = Environment.GetEnvironmentVariable("SMTP_ENABLE_SSL")?.Trim();
        var username = Environment.GetEnvironmentVariable("SMTP_USERNAME")?.Trim();
        var password = Environment.GetEnvironmentVariable("SMTP_PASSWORD")?.Trim();
        var fromEmail = Environment.GetEnvironmentVariable("SMTP_FROM_EMAIL")?.Trim();
        var fromName = Environment.GetEnvironmentVariable("SMTP_FROM_NAME")?.Trim() ?? "Greenart Properties";

        if (string.IsNullOrWhiteSpace(host) ||
            string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(password) ||
            string.IsNullOrWhiteSpace(fromEmail))
        {
            return false;
        }

        var port = int.TryParse(portRaw, out var parsedPort) && parsedPort > 0 ? parsedPort : 587;
        var enableSsl = !bool.TryParse(sslRaw, out var parsedSsl) || parsedSsl;

        try
        {
            using var message = new MailMessage
            {
                From = new MailAddress(fromEmail, fromName),
                Subject = "GreenArt Properties — Verification Code",
                Body = $"Hello {fullName},\n\nYour GreenArt verification code is: {otpCode}\n\nThis code expires in 5 minutes.\n\nRegards,\nGreenArt Properties",
                IsBodyHtml = false
            };
            message.To.Add(toEmail);

            using var client = new SmtpClient(host, port)
            {
                EnableSsl = enableSsl,
                Credentials = new NetworkCredential(username, password),
                Timeout = 10000
            };

            cancellationToken.ThrowIfCancellationRequested();
            await client.SendMailAsync(message, cancellationToken);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "SMTP OTP email delivery failed for {Email}.", toEmail);
            return false;
        }
    }
}
