namespace DicomDownloader.Models;

public sealed class ImageDownloadItem
{
    public required string RelativePath { get; init; }

    public required Uri Url { get; init; }
}
