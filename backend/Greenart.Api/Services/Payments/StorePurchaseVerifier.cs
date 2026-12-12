using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;

namespace Greenart.Api.Services.Payments;

public sealed record VerifiedStorePurchase(Guid UserId, string State, DateTimeOffset PurchasedAt,
    long? AmountMinor, string? Currency, bool NeedsFinish);

public interface IStorePurchaseVerifier
{
    bool IsConfigured(string provider);
    Task<VerifiedStorePurchase?> VerifyAsync(string provider, string product, string reference, CancellationToken ct);
    Task FinishAsync(string provider, string product, string reference, CancellationToken ct);
}

public sealed partial class StorePurchaseVerifier(IHttpClientFactory clients, IConfiguration config, TimeProvider clock) : IStorePurchaseVerifier
{
    private const string AppId = "group.greenart.mobile";
    private const string GoogleOAuth = "https://oauth2.googleapis.com/token";
    private const string GoogleOrders = $"https://androidpublisher.googleapis.com/androidpublisher/v3/applications/{AppId}";
    private HttpClient Client => clients.CreateClient("StoreBilling");

    public bool IsConfigured(string provider) => (provider switch
    {
        "android" => new[] { "PLAY_BILLING_SERVICE_EMAIL", "PLAY_BILLING_PRIVATE_KEY" },
        "ios" => new[] { "APPLE_BILLING_ISSUER_ID", "APPLE_BILLING_KEY_ID", "APPLE_BILLING_PRIVATE_KEY" },
        _ => Array.Empty<string>()
    }) is { Length: > 0 } keys && keys.All(key => !string.IsNullOrWhiteSpace(config[key]));

    public async Task<VerifiedStorePurchase?> VerifyAsync(string provider, string product, string reference, CancellationToken ct)
    {
        if (!IsConfigured(provider)) throw new InvalidOperationException("Store verification is unavailable.");
        return provider == "android"
            ? await VerifyGoogleAsync(product, reference, ct)
            : await VerifyAppleAsync(product, reference, ct);
    }

    private async Task<VerifiedStorePurchase?> VerifyGoogleAsync(string product, string reference, CancellationToken ct)
    {
        var token = await GoogleAccessTokenAsync(ct);
        using var response = await SendAsync(HttpMethod.Get, GooglePurchaseUrl(product, reference), token, ct);
        if (response.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.BadRequest) return null;
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        var data = document.RootElement;
        if (!Guid.TryParse(String(data, "obfuscatedExternalAccountId"), out var user) ||
            (String(data, "productId") is { } returnedProduct && returnedProduct != product) ||
            (Integer(data, "quantity") ?? 1) != 1 || Integer(data, "purchaseState") is not { } state)
            return null;
        var date = FromMilliseconds(String(data, "purchaseTimeMillis")) ?? clock.GetUtcNow();
        return state switch
        {
            0 => await ReadGoogleOrderAsync(user, date, data, token, ct),
            1 => new(user, "Revoked", date, null, null, false),
            2 => new(user, "Pending", date, null, null, false),
            _ => null
        };
    }

    private async Task<VerifiedStorePurchase?> ReadGoogleOrderAsync(Guid user, DateTimeOffset date, JsonElement purchase,
        string token, CancellationToken ct)
    {
        var orderId = String(purchase, "orderId");
        if (orderId is null) return new(user, "Pending", date, null, null, false);
        using var response = await SendAsync(HttpMethod.Get, $"{GoogleOrders}/orders/{Uri.EscapeDataString(orderId)}", token, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return new(user, "Pending", date, null, null, false);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        var order = document.RootElement;
        var state = String(order, "state");
        if (state is "REFUNDED" or "PARTIALLY_REFUNDED" or "CANCELED")
            return new(user, state == "CANCELED" ? "Revoked" : "Refunded", date, null, null, false);
        if (state != "PROCESSED") return new(user, "Pending", date, null, null, false);
        if (!order.TryGetProperty("total", out var total) || !long.TryParse(String(total, "units") ?? "0", out var units))
            return new(user, "Pending", date, null, null, false);
        var amount = checked(units * 100 + (Integer(total, "nanos") ?? 0) / 10_000_000);
        return new(user, "Verified", date, amount, String(total, "currencyCode"), Integer(purchase, "consumptionState") != 1);
    }

    private async Task<VerifiedStorePurchase?> VerifyAppleAsync(string product, string reference, CancellationToken ct)
    {
        if (reference.Length is < 1 or > 30 || reference.Any(value => value is < '0' or > '9')) return null;
        var sandbox = config.GetValue<bool>("APPLE_BILLING_SANDBOX");
        var host = sandbox ? "api.storekit-sandbox.apple.com" : "api.storekit.apple.com";
        using var key = ECDsa.Create();
        key.ImportFromPem(config["APPLE_BILLING_PRIVATE_KEY"]!.Replace("\\n", "\n"));
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        var token = Sign(new { alg = "ES256", kid = config["APPLE_BILLING_KEY_ID"], typ = "JWT" },
            new { iss = config["APPLE_BILLING_ISSUER_ID"], iat = now, exp = now + 300, aud = "appstoreconnect-v1", bid = AppId },
            input => key.SignData(input, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        using var response = await SendAsync(HttpMethod.Get, $"https://{host}/inApps/v1/transactions/{reference}", token, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        // This JWS was retrieved directly from Apple's authenticated transaction endpoint over TLS.
        // The service accepts a transaction ID and never trusts a JWS provided by the client.
        var segments = String(document.RootElement, "signedTransactionInfo")?.Split('.');
        if (segments is not { Length: 3 }) return null;
        using var payload = JsonDocument.Parse(Base64UrlEncoder.DecodeBytes(segments[1]));
        var data = payload.RootElement;
        if (String(data, "bundleId") != AppId || String(data, "productId") != product ||
            String(data, "transactionId") != reference || String(data, "type") != "Consumable" ||
            String(data, "environment") != (sandbox ? "Sandbox" : "Production") ||
            Integer(data, "quantity") != 1 || !Guid.TryParse(String(data, "appAccountToken"), out var user) ||
            Integer(data, "purchaseDate") is not { } timestamp)
            return null;
        var state = Integer(data, "revocationDate") is null ? "Verified" : "Refunded";
        return new(user, state, DateTimeOffset.FromUnixTimeMilliseconds(timestamp),
            Integer(data, "price") / 10, String(data, "currency"), false);
    }

    public async Task FinishAsync(string provider, string product, string reference, CancellationToken ct)
    {
        if (provider != "android") return;
        var token = await GoogleAccessTokenAsync(ct);
        using var response = await SendAsync(HttpMethod.Post, GooglePurchaseUrl(product, reference) + ":consume", token, ct);
        response.EnsureSuccessStatusCode();
    }

    private async Task<string> GoogleAccessTokenAsync(CancellationToken ct)
    {
        using var key = RSA.Create();
        key.ImportFromPem(config["PLAY_BILLING_PRIVATE_KEY"]!.Replace("\\n", "\n"));
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        var assertion = Sign(new { alg = "RS256", typ = "JWT" }, new
        {
            iss = config["PLAY_BILLING_SERVICE_EMAIL"], scope = "https://www.googleapis.com/auth/androidpublisher",
            aud = GoogleOAuth, iat = now, exp = now + 300
        }, input => key.SignData(input, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer", ["assertion"] = assertion
        });
        using var client = Client;
        using var response = await client.PostAsync(GoogleOAuth, content, ct);
        response.EnsureSuccessStatusCode();
        using var result = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        return String(result.RootElement, "access_token") ?? throw new HttpRequestException("Store authorization unavailable.");
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string token, CancellationToken ct)
    {
        using var client = Client;
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request, ct);
    }

    private static string GooglePurchaseUrl(string product, string reference) =>
        $"{GoogleOrders}/purchases/products/{Uri.EscapeDataString(product)}/tokens/{Uri.EscapeDataString(reference)}";

    private static string Sign(object header, object payload, Func<byte[], byte[]> sign)
    {
        var input = Base64UrlEncoder.Encode(JsonSerializer.SerializeToUtf8Bytes(header)) + "." +
            Base64UrlEncoder.Encode(JsonSerializer.SerializeToUtf8Bytes(payload));
        return input + "." + Base64UrlEncoder.Encode(sign(System.Text.Encoding.UTF8.GetBytes(input)));
    }

    private static string? String(JsonElement value, string name) =>
        value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.String ? item.GetString() : null;

    private static long? Integer(JsonElement value, string name) =>
        value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.Number && item.TryGetInt64(out var number) ? number : null;

    private static DateTimeOffset? FromMilliseconds(string? value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var timestamp)
            ? DateTimeOffset.FromUnixTimeMilliseconds(timestamp) : null;
}
