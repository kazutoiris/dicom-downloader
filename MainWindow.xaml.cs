using DicomDownloader.ViewModels;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace DicomDownloader;

public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _vm = new();
    private bool _webViewInitialized;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;

        ApplicationThemeManager.ApplySystemTheme();

        _vm.GoToLoginRequested += () => ShowPage(PageKind.Login);
        _vm.GoToDownloadRequested += () => ShowPage(PageKind.Download);
    }

    private enum PageKind { Institution, Login, Download }

    private void OnGitHubRequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        _vm.OpenGitHubCommand.Execute(null);
    }

    private void ShowPage(PageKind page)
    {
        InstitutionPageHost.Visibility = page == PageKind.Institution ? Visibility.Visible : Visibility.Collapsed;
        LoginViewHost.Visibility = page == PageKind.Login ? Visibility.Visible : Visibility.Hidden;
        DownloadViewHost.Visibility = page == PageKind.Download ? Visibility.Visible : Visibility.Hidden;

        switch (page)
        {
            case PageKind.Login:
                ReleaseInstitutionPage();
                break;

            case PageKind.Download:
                ReleaseInstitutionPage();
                ReleaseLoginPage();
                break;
        }
    }

    private void ReleaseInstitutionPage()
    {
        if (InstitutionPageHost.Parent is Panel panel)
        {
            panel.Children.Remove(InstitutionPageHost);
        }
    }

    private void ReleaseLoginPage()
    {
        if (!_webViewInitialized)
        {
            return;
        }
        _webViewInitialized = false;
        LoginViewHost.Release();
    }

    private async void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (_webViewInitialized)
        {
            return;
        }

        _webViewInitialized = true;
        try
        {
            await LoginViewHost.InitializeWebViewAsync();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show("WebView2 初始化失败：" + ex.Message, "错误",
                 System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        _vm.OnWindowClosing();
    }
}
