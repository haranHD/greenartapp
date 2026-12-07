using System.Net;
using System.Net.Mail;

namespace Greenart.Api.Services.Auth;

public interface IEmailSender
{
    Task<bool> SendOtpEmailAsync(string toEmail, string fullName, string otpCode, CancellationToken cancellationToken);
}

internal static class OtpEmail
{
    internal const string Subject = "GreenArt Properties — Verification Code";

    internal static string BuildBody(string fullName, string otpCode) =>
        $"Hello {fullName},\n\nYour GreenArt verification code is: {otpCode}\n\nThis code expires in 5 minutes.\n\nRegards,\nGreenArt Properties";
}

public sealed class SmtpEmailSender(IConfiguration configuration, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task<bool> SendOtpEmailAsync(
        string toEmail,
        string fullName,
        string otpCode,
        CancellationToken cancellationToken)
    {
        var host = configuration["SMTP_HOST"]?.Trim();
        var portRaw = configuration["SMTP_PORT"]?.Trim();
        var sslRaw = configuration["SMTP_ENABLE_SSL"]?.Trim();
        var username = configuration["SMTP_USERNAME"]?.Trim();
        var password = configuration["SMTP_PASSWORD"]?.Trim();
        var fromEmail = configuration["SMTP_FROM_EMAIL"]?.Trim();
        var fromName = configuration["SMTP_FROM_NAME"]?.Trim() ?? "Greenart Properties";

        if (string.IsNullOrWhiteSpace(host) ||
            string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(password) ||
            string.IsNullOrWhiteSpace(fromEmail))
        {
            logger.LogWarning("SMTP OTP delivery requires a host, credentials and sender address.");
            return false;
        }

        var port = int.TryParse(portRaw, out var parsedPort) && parsedPort > 0 ? parsedPort : 587;
        var enableSsl = !bool.TryParse(sslRaw, out var parsedSsl) || parsedSsl;

        try
        {
            using var message = new MailMessage
            {
                From = new MailAddress(fromEmail, fromName),
                Subject = OtpEmail.Subject,
                Body = OtpEmail.BuildBody(fullName, otpCode),
                IsBodyHtml = false
            };
            message.To.Add(toEmail);

            using var client = new SmtpClient(host, port)
            {
                EnableSsl = enableSsl,
                Credentials = new NetworkCredential(username, password)
            };

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(10));
            await client.SendMailAsync(message, deadline.Token);
            return true;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("SMTP OTP email request timed out.");
        }
        catch (SmtpException ex)
        {
            cancellationToken.ThrowIfCancellationRequested();
            logger.LogWarning("SMTP OTP email request failed with status {StatusCode}.", ex.StatusCode);
        }
        catch (FormatException)
        {
            logger.LogWarning("SMTP OTP email request contains an invalid address.");
        }

        return false;
    }
}
