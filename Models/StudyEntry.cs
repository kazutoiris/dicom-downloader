namespace DicomDownloader.Models;

public sealed class StudyEntry
{
    public required string Id { get; init; }
    public required string StudyName { get; init; }

    public string PatientName { get; init; } = string.Empty;

    public string StudyAlias { get; init; } = string.Empty;

    public DateTimeOffset? StudyDateTime { get; init; }
}
