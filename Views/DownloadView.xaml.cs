using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using DicomDownloader.ViewModels;

namespace DicomDownloader.Views;

public partial class DownloadView : UserControl
{
    public DownloadView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is MainViewModel oldVm)
        {
            oldVm.PropertyChanged -= OnVmPropertyChanged;
        }
        if (e.NewValue is MainViewModel newVm)
        {
            newVm.PropertyChanged += OnVmPropertyChanged;
            UpdateLoadingVisibility(newVm);
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsBusy) && sender is MainViewModel vm)
        {
            UpdateLoadingVisibility(vm);
        }
    }

    private void UpdateLoadingVisibility(MainViewModel vm)
    {
        LoadingOverlay.Visibility = vm.IsBusy ? Visibility.Visible : Visibility.Collapsed;
    }
}
