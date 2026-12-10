namespace Greenart.Api.Models;

public sealed class TitleVaultDocument
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string FileName { get; set; } = "";
    public string DocumentType { get; set; } = "";
    public byte[] Content { get; set; } = [];
    public int FileSizeBytes { get; set; }
    public string FileChecksumSha256 { get; set; } = "";
    public string Status { get; set; } = "Pending";
    public string? SurveyNumber { get; set; }
    public string? Locality { get; set; }
    public string? District { get; set; }
    public string? ReviewNotes { get; set; }
    public Guid? ReviewedById { get; set; }
    public DateTimeOffset SubmittedAt { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
}
