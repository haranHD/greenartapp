using System.Globalization;
using System.Net;
using System.Text.Json;

namespace Greenart.Api.Services.Payments;

public sealed record VerifiedSubscription(Guid UserId, string Product, string State, DateTimeOffset? StartsAt,
    DateTimeOffset? ExpiresAt, string? OrderReference, bool AutoRenews, bool NeedsAcknowledgement, string? LinkedToken, VerifiedSubscriptionOrder? Order = null);

public sealed record VerifiedSubscriptionOrder(string State, long? AmountMinor, string? Currency);

public interface IPlaySubscriptionVerifier
{
    bool IsConfigured { get; }
    Task<VerifiedSubscription?> VerifyAsync(string product, string purchaseToken, CancellationToken ct);
    Task AcknowledgeAsync(string product, string purchaseToken, CancellationToken ct);
}

public sealed partial class StorePurchaseVerifier : IPlaySubscriptionVerifier
{
    bool IPlaySubscriptionVerifier.IsConfigured => IsConfigured("android");

    async Task<VerifiedSubscription?> IPlaySubscriptionVerifier.VerifyAsync(string product, string purchaseToken, CancellationToken ct)
    {
        var token = await GoogleAccessTokenAsync(ct);
        var url = $"{GoogleOrders}/purchases/subscriptionsv2/tokens/{Uri.EscapeDataString(purchaseToken)}";
        using var response = await SendAsync(HttpMethod.Get, url, token, ct);
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Gone)
            return null;
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var purchase = ParseSubscription(document.RootElement, product, config.GetValue<bool>("PLAY_BILLING_ALLOW_TEST_PURCHASES"));
        if (purchase?.OrderReference is not { Length: > 0 } orderId) return purchase;
        using var orderResponse = await SendAsync(HttpMethod.Get, $"{GoogleOrders}/orders/{Uri.EscapeDataString(orderId)}", token, ct);
        // Entitlement comes from subscriptionsv2 even when optional financial information is unavailable.
        if (!orderResponse.IsSuccessStatusCode) return purchase;
        using var orderDocument = await JsonDocument.ParseAsync(await orderResponse.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var order = ParseSubscriptionOrder(orderDocument.RootElement);
        return order?.State is "REFUNDED" or "CANCELED"
            ? purchase with { Order = order, State = "Revoked", NeedsAcknowledgement = false }
            : purchase with { Order = order };
    }

    internal static VerifiedSubscription? ParseSubscription(JsonElement data, string product, bool allowTest)
    {
        if ((!allowTest && data.TryGetProperty("testPurchase", out _)) ||
            !data.TryGetProperty("externalAccountIdentifiers", out var account) || account.ValueKind != JsonValueKind.Object ||
            !Guid.TryParse(String(account, "obfuscatedExternalAccountId"), out var user) || user == Guid.Empty ||
            !data.TryGetProperty("lineItems", out var items) || items.ValueKind != JsonValueKind.Array)
            return null;

        var state = String(data, "subscriptionState") switch
        {
            "SUBSCRIPTION_STATE_PENDING" => "Pending",
            "SUBSCRIPTION_STATE_ACTIVE" => "Active",
            "SUBSCRIPTION_STATE_IN_GRACE_PERIOD" => "Grace",
            "SUBSCRIPTION_STATE_ON_HOLD" => "Hold",
            "SUBSCRIPTION_STATE_PAUSED" => "Paused",
            "SUBSCRIPTION_STATE_CANCELED" => "Cancelled",
            "SUBSCRIPTION_STATE_EXPIRED" => "Expired",
            "SUBSCRIPTION_STATE_PENDING_PURCHASE_CANCELED" => "Revoked",
            _ => null
        };
        if (state is null) return null;

        var matching = items.EnumerateArray().Where(item => String(item, "productId") == product)
            .OrderByDescending(item => ReadTime(item, "expiryTime")).ToArray();
        if (matching.Length != 1 || !matching[0].TryGetProperty("autoRenewingPlan", out var plan) ||
            plan.ValueKind != JsonValueKind.Object)
            return null;
        var item = matching[0];
        var startsAt = ReadTime(data, "startTime");
        var expiresAt = ReadTime(item, "expiryTime");
        if ((state is "Active" or "Grace" or "Cancelled") && (startsAt is null || expiresAt is null))
            return null;
        var renews = plan.TryGetProperty("autoRenewEnabled", out var renew) && renew.ValueKind == JsonValueKind.True;
        return new(user, product, state, startsAt, expiresAt,
            String(item, "latestSuccessfulOrderId") ?? String(data, "latestOrderId"), renews,
            (state is "Active" or "Grace" or "Cancelled") &&
                String(data, "acknowledgementState") == "ACKNOWLEDGEMENT_STATE_PENDING",
            String(data, "linkedPurchaseToken"));
    }

    internal static VerifiedSubscriptionOrder? ParseSubscriptionOrder(JsonElement order)
    {
        var state = String(order, "state");
        if (state is not ("PROCESSED" or "REFUNDED" or "PARTIALLY_REFUNDED" or "CANCELED")) return null;
        if (!order.TryGetProperty("total", out var total) || total.ValueKind != JsonValueKind.Object ||
            String(total, "currencyCode") is not "INR" ||
            !long.TryParse(String(total, "units") ?? "0", NumberStyles.Integer, CultureInfo.InvariantCulture, out var units) ||
            units is < 0 or > 1_000_000_000)
            return new(state, null, null);
        var nanos = Integer(total, "nanos") ?? 0;
        return nanos is >= 0 and < 1_000_000_000
            ? new(state, units * 100 + nanos / 10_000_000, "INR")
            : new(state, null, null);
    }

    async Task IPlaySubscriptionVerifier.AcknowledgeAsync(string product, string purchaseToken, CancellationToken ct)
    {
        var token = await GoogleAccessTokenAsync(ct);
        var url = $"{GoogleOrders}/purchases/subscriptions/{Uri.EscapeDataString(product)}/tokens/{Uri.EscapeDataString(purchaseToken)}:acknowledge";
        using var client = Client;
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new("Bearer", token);
        request.Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }

    private static DateTimeOffset? ReadTime(JsonElement item, string name) =>
        DateTimeOffset.TryParse(String(item, name), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var value)
            ? value.ToUniversalTime() : null;
}
