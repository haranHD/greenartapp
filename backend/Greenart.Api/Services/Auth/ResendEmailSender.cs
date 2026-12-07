using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text.Json;

namespace Greenart.Api.Services.Auth;

public sealed class ResendEmailSender(HttpClient client, IConfiguration configuration, ILogger<ResendEmailSender> logger) : IEmailSender
{
    public async Task<bool> SendOtpEmailAsync(
        string toEmail,
        string fullName,
        string otpCode,
        CancellationToken cancellationToken)
    {
        var apiKey = configuration["RESEND_API_KEY"]?.Trim();
        if (string.IsNullOrWhiteSpace(apiKey) ||
            !MailAddress.TryCreate(configuration["RESEND_FROM_EMAIL"]?.Trim(), out var sender) ||
            sender.Host.Equals("resend.dev", StringComparison.OrdinalIgnoreCase) ||
            sender.Host.EndsWith(".resend.dev", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("Resend OTP delivery requires RESEND_API_KEY and a sender on a verified domain.");
            return false;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails")
            {
                Content = JsonContent.Create(new
                {
                    from = sender.ToString(),
                    to = new[] { toEmail },
                    subject = OtpEmail.Subject,
                    text = OtpEmail.BuildBody(fullName, otpCode)
                })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            using var response = await client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Resend rejected the OTP email request with HTTP {StatusCode}.", (int)response.StatusCode);
                return false;
            }

            var result = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            if (result.ValueKind == JsonValueKind.Object && result.TryGetProperty("id", out var id) &&
                id.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(id.GetString()))
                return true;

            logger.LogWarning("Resend did not return an ID for the OTP email.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Resend OTP email request timed out.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or FormatException or NotSupportedException)
        {
            logger.LogWarning("Resend OTP email request failed ({FailureType}).", ex.GetType().Name);
        }

        return false;
    }
}
