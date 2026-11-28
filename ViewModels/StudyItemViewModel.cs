using DicomDownloader.Common;
using DicomDownloader.Models;
using System.Diagnostics;

namespace DicomDownloader.ViewModels;

public sealed class StudyItemViewModel : ObservableObject
{
    private static readonly TimeSpan ThrottleInterval = TimeSpan.FromMilliseconds(100);

    private readonly Stopwatch _sw = Stopwatch.StartNew();
    private long _lastRaiseTicks;
    private readonly Action? _onSelectionChanged;
    private bool _isSelected;
    private double _progressPercent;
    private DownloadStatus _status = DownloadStatus.None;
    private string _statusDetail = string.Empty;

    public StudyItemViewModel(StudyEntry study, Action? onSelectionChanged = null)
    {
        Study = study;
        _onSelectionChanged = onSelectionChanged;
    }

    public StudyEntry Study { get; }

    public string PatientName => Study.PatientName;

    public string StudyAlias => Study.StudyAlias;

    public DateTimeOffset? StudyDateTime => Study.StudyDateTime;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                _onSelectionChanged?.Invoke();
            }
        }
    }

    public double ProgressPercent
    {
        get => _progressPercent;
        private set => SetProperty(ref _progressPercent, value);
    }

    public DownloadStatus Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value))
            {
                OnPropertyChanged(nameof(StatusText));
            }
        }
    }

    public string StatusText => Status switch
    {
        DownloadStatus.None => "—",
        DownloadStatus.Queued => "排队中",
        DownloadStatus.Fetching => "获取列表…",
        DownloadStatus.Downloading => "下载中…",
        DownloadStatus.Completed => "已完成",
        DownloadStatus.Failed => string.IsNullOrEmpty(StatusDetail) ? "失败" : $"失败：{StatusDetail}",
        DownloadStatus.Cancelled => "已取消",
        _ => string.Empty,
    };

    public string ImageCountText { get; private set; } = string.Empty;

    public string StatusDetail
    {
        get => _statusDetail;
        set => SetProperty(ref _statusDetail, value);
    }

    public void ApplyProgress(StudyProgress p)
    {
        if (p.TotalImages > 0)
        {
            ProgressPercent = 100.0 * (p.CompletedImages + p.SkippedImages) / p.TotalImages;
            var newText = $"{p.CompletedImages + p.SkippedImages}/{p.TotalImages}";
            if (newText != ImageCountText)
            {
                ImageCountText = newText;
                OnPropertyChanged(nameof(ImageCountText));
            }
        }

        if (p.TotalImages > 0 && p.CompletedImages + p.SkippedImages >= p.TotalImages)
        {
            Status = DownloadStatus.Completed;
        }
        else if (p.Message is not null)
        {
            Status = DownloadStatus.Downloading;
        }

        var now = _sw.ElapsedTicks;
        if (now - _lastRaiseTicks < ThrottleInterval.Ticks)
        {
            return;
        }
        _lastRaiseTicks = now;
        OnPropertyChanged(nameof(StatusText));
    }

    public void ResetForDownload()
    {
        ProgressPercent = 0;
        Status = DownloadStatus.Queued;
        OnPropertyChanged(nameof(StatusText));
    }
}
