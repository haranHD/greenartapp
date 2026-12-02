using Greenart.Api.Models;

namespace Greenart.Api.Contracts.Requests;

public sealed class UpdateUserStatusRequest
{
    public AccountStatus AccountStatus { get; set; }
    public string Reason { get; set; } = string.Empty;
}
