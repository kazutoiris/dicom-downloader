using DicomDownloader.Institutions;
using DicomDownloader.ViewModels;
using System.Windows.Controls;

namespace DicomDownloader.Views;

public partial class LoginView : UserControl
{
    private MainViewModel? _vm;
    private InstitutionClient? _client;
    private bool _initialized;

    public LoginView()
    {
        InitializeComponent();
    }

    public async Task InitializeWebViewAsync()
    {
        _vm = DataContext as MainViewModel;
        if (_vm is null)
        {
            return;
        }

        _client = _vm.SelectedInstitution;
        if (_client is null)
        {
            return;
        }

        LoginHintText.Text = _client.LoginPrompt;

        if (_initialized)
        {
            return;
        }

        await Browser.EnsureCoreWebView2Async();
        if (Browser.CoreWebView2 is null)
        {
            return;
        }

        _client.LoginCompleted += OnLoginCompleted;

        await _client.InitializeWebViewAsync(Browser);

        _initialized = true;

        Browser.CoreWebView2.Navigate(_client.LoginUrl.ToString());
    }

    private void OnLoginCompleted(object? sender, EventArgs e)
    {
        _vm?.OnLoggedIn();
    }

    public void Release()
    {
        if (_client is not null)
        {
            _client.LoginCompleted -= OnLoginCompleted;
            _client = null;
        }
        _vm = null;

        var core = Browser.CoreWebView2;
        if (core is not null)
        {
            try
            {
                core.Stop();
                core.Navigate("about:blank");
            }
            catch (ObjectDisposedException)
            {
            }
        }
        Browser.Dispose();
    }
}
