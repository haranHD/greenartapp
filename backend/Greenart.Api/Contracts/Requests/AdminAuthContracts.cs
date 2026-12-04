using System.ComponentModel.DataAnnotations;

namespace Greenart.Api.Contracts.Requests;

public sealed class AdminLoginRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;
}

public sealed class AdminSessionUserDto
{
    public Guid Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Role { get; set; } = "Administrator";
}

public sealed class AdminLoginResponse
{
    public string AccessToken { get; set; } = string.Empty;
    public int ExpiresInSeconds { get; set; }
    public AdminSessionUserDto Admin { get; set; } = new();
}
