using System.Text.Json.Serialization;
using Greenart.Api.Models;

namespace Greenart.Api.Contracts.Requests;

public sealed class UpdateUserStatusRequest
{
    [JsonConverter(typeof(JsonStringEnumConverter<AccountStatus>))]
    public required AccountStatus AccountStatus { get; set; }
    public string Reason { get; set; } = string.Empty;
}
