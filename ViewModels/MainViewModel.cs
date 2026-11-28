using DicomDownloader.Common;
using DicomDownloader.Institutions;
using DicomDownloader.Models;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace DicomDownloader.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private InstitutionClient? _selectedInstitution;
    private string _downloadRootDir = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
    private bool _isBusy;
    private CancellationTokenSource? _cts;
    private string _institutionFilter = string.Empty;

    public MainViewModel()
    {
        Institutions = new ObservableCollection<InstitutionClient>(InstitutionRegistry.CreateAll());

        LoadStudiesCommand = new AsyncRelayCommand(LoadStudiesAsync, () => !IsBusy);
        BrowseFolderCommand = new RelayCommand(BrowseFolder);
        StartDownloadCommand = new AsyncRelayCommand(StartDownloadAsync, () => !IsBusy && HasSelection);
        GoLoginCommand = new RelayCommand(GoLogin, () => SelectedInstitution is not null);
        OpenGitHubCommand = new RelayCommand(OpenGitHub);

        SelectedInstitution = Institutions.FirstOrDefault();

        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(IsBusy))
            {
                LoadStudiesCommand.RaiseCanExecuteChanged();
                StartDownloadCommand.RaiseCanExecuteChanged();
            }
        };
    }

    public ObservableCollection<InstitutionClient> Institutions { get; }

    public string InstitutionFilter
    {
        get => _institutionFilter;
        set
        {
            if (SetProperty(ref _institutionFilter, value))
            {
                OnPropertyChanged(nameof(FilteredInstitutions));
            }
        }
    }

    public IReadOnlyList<InstitutionClient> FilteredInstitutions
    {
        get
        {
            var kw = InstitutionFilter.Trim();
            if (kw.Length == 0)
            {
                return Institutions.ToList();
            }
            return Institutions
                .Where(i => i.Name.Contains(kw, StringComparison.OrdinalIgnoreCase)
                         || i.Host.Contains(kw, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
    }

    public RelayCommand GoLoginCommand { get; }

    public RelayCommand OpenGitHubCommand { get; }

    private static void OpenGitHub()
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://github.com/kazutoiris/dicom-downloader") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"打开 GitHub 失败：{ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public InstitutionClient? SelectedInstitution
    {
        get => _selectedInstitution;
        set
        {
            if (SetProperty(ref _selectedInstitution, value))
            {
                Studies.Clear();
                GoLoginCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string DownloadRootDir
    {
        get => _downloadRootDir;
        set => SetProperty(ref _downloadRootDir, value);
    }

    public ObservableCollection<StudyItemViewModel> Studies { get; } = [];

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    public AsyncRelayCommand LoadStudiesCommand { get; }
    public RelayCommand BrowseFolderCommand { get; }
    public AsyncRelayCommand StartDownloadCommand { get; }

    public bool? AllSelected
    {
        get => Studies.Count > 0 && Studies.All(s => s.IsSelected) ? true
             : Studies.Any(s => s.IsSelected) ? null
             : false;
        set
        {
            if (value is null)
            {
                return;
            }
            foreach (var item in Studies)
            {
                item.IsSelected = value.Value;
            }
        }
    }

    private void OnStudySelectionChanged()
    {
        OnPropertyChanged(nameof(AllSelected));
        OnPropertyChanged(nameof(HasSelection));
        StartDownloadCommand.RaiseCanExecuteChanged();
    }

    public bool HasSelection => Studies.Any(s => s.IsSelected);

    private async Task LoadStudiesAsync()
    {
        var client = SelectedInstitution;
        if (client is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var entries = await client.GetStudiesAsync();

            Studies.Clear();
            foreach (var e in entries.OrderByDescending(s => s.StudyDateTime))
            {
                Studies.Add(new StudyItemViewModel(e, OnStudySelectionChanged));
            }

            OnPropertyChanged(nameof(Studies));
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(AllSelected));
            StartDownloadCommand.RaiseCanExecuteChanged();
        }
        catch
        {
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void BrowseFolder()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "选择下载目录",
            InitialDirectory = Directory.Exists(DownloadRootDir) ? DownloadRootDir : Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
        };
        if (dlg.ShowDialog() == true)
        {
            DownloadRootDir = dlg.FolderName;
        }
    }

    private async Task StartDownloadAsync()
    {
        var client = SelectedInstitution;
        if (client is null || Studies.Count == 0)
        {
            return;
        }

        var selected = Studies.Where(s => s.IsSelected).ToList();
        if (selected.Count == 0)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        foreach (var item in selected)
        {
            item.ResetForDownload();
        }

        var root = DownloadRootDir;

        foreach (var item in selected)
        {
            try
            {
                item.Status = DownloadStatus.Fetching;

                var images = await client.GetImagesAsync(item.Study, ct);

                var itemProgress = (IProgress<StudyProgress>)new Progress<StudyProgress>(item.ApplyProgress);

                await client.DownloadAsync(item.Study, images, root, itemProgress, ct);

                item.Status = DownloadStatus.Completed;
            }
            catch (OperationCanceledException)
            {
                item.Status = DownloadStatus.Cancelled;
                break;
            }
            catch (Exception ex)
            {
                item.Status = DownloadStatus.Failed;
                item.StatusDetail = ex.Message;
            }
        }

        _cts.Dispose();
        _cts = null;
    }

    public void OnWindowClosing()
    {
        _cts?.Cancel();
    }

    public event Action? GoToLoginRequested;

    public event Action? GoToDownloadRequested;

    private void GoLogin()
    {
        if (SelectedInstitution is null)
        {
            return;
        }
        GoToLoginRequested?.Invoke();
    }

    public void OnLoggedIn()
    {
        GoToDownloadRequested?.Invoke();
        LoadStudiesCommand.Execute(null);
    }
}
