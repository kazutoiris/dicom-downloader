using DicomDownloader.Models;
using Microsoft.Web.WebView2.Wpf;
using System.IO;
using System.Net.Http;

namespace DicomDownloader.Institutions;

public abstract class InstitutionClient : IDisposable
{
    private readonly HttpClient _httpClient;
    private bool _disposed;

    protected InstitutionClient()
    {
        _httpClient = new HttpClient();
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
    }

    public abstract string Name { get; }

    public abstract Uri LoginUrl { get; }

    public string Host => LoginUrl.Host;

    public virtual string LoginPrompt =>
        "请在页面中扫码或输入账号登录；登录成功后本窗口将自动进入下载页。";

    protected HttpClient Http => _httpClient;

    public virtual Task InitializeWebViewAsync(WebView2 webView, CancellationToken ct = default)
        => Task.CompletedTask;

    public event EventHandler<LoginCompletedEventArgs>? LoginCompleted;

    protected void RaiseLoginCompleted()
    {
        LoginCompleted?.Invoke(this, LoginCompletedEventArgs.Instance);
    }

    public abstract Task<IReadOnlyList<StudyEntry>> GetStudiesAsync(
        CancellationToken ct = default);

    public abstract Task<IReadOnlyList<ImageDownloadItem>> GetImagesAsync(
        StudyEntry study, CancellationToken ct = default);

    public virtual Task AfterDownloadAsync(StudyEntry study, string rootDir,
        CancellationToken ct = default)
        => Task.CompletedTask;

    public async Task DownloadAsync(StudyEntry study, IReadOnlyList<ImageDownloadItem> images,
        string rootDir, IProgress<StudyProgress>? progress, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var total = images.Count;
        var completed = 0;
        var skipped = 0;

        progress?.Report(new StudyProgress(total, completed, skipped, Message: "开始下载"));

        foreach (var image in images)
        {
            ct.ThrowIfCancellationRequested();

            var filePath = Path.Combine(rootDir, image.RelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);

            if (File.Exists(filePath))
            {
                skipped++;
                progress?.Report(new StudyProgress(total, completed, skipped, "已存在，跳过"));
                continue;
            }

            try
            {
                await DownloadFileAsync(image.Url, filePath, ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (HttpRequestException ex)
            {
                progress?.Report(new StudyProgress(total, completed, skipped,
                    $"下载失败: {ex.Message}"));
                throw;
            }

            completed++;
            progress?.Report(new StudyProgress(total, completed, skipped, null));
        }

        await AfterDownloadAsync(study, rootDir, ct);
    }

    private async Task DownloadFileAsync(Uri url, string destFile, CancellationToken ct)
    {
        using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();

        await using var src = await resp.Content.ReadAsStreamAsync(ct);
        await using var dst = new FileStream(destFile, FileMode.Create, FileAccess.Write,
            FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await src.CopyToAsync(dst, ct);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _httpClient.Dispose();
        GC.SuppressFinalize(this);
    }
}

public sealed class LoginCompletedEventArgs : EventArgs
{
    public static readonly LoginCompletedEventArgs Instance = new();
    private LoginCompletedEventArgs() { }
}
