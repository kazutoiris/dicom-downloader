namespace DicomDownloader.Models;

public enum DownloadStatus
{
    None,
    Queued,
    Fetching,
    Downloading,
    Completed,
    Failed,
    Cancelled,
}

public sealed record StudyProgress(
    int TotalImages,
    int CompletedImages,
    int SkippedImages,
    string? Message = null);
