using System.IO;
using System.Reflection;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using PulseDL.App.Bridge;
using PulseDL.Core.Services;

namespace PulseDL.App;

public partial class MainWindow : Window
{
    private const string VirtualOrigin = "https://pulsedl.local/";

    private readonly SettingsService _settingsService;
    private readonly EngineManager _engineManager;
    private readonly YtDlpService _ytDlpService;
    private readonly DownloadManager _downloadManager;
    private readonly WebBridge _bridge;

    public MainWindow()
    {
        InitializeComponent();

        _settingsService = new SettingsService();
        var settings = _settingsService.Load();

        _engineManager = new EngineManager();
        _ytDlpService = new YtDlpService();
        _downloadManager = new DownloadManager(_engineManager, _ytDlpService, settings.MaxConcurrentDownloads);
        _bridge = new WebBridge(
            Dispatcher,
            () => WebView.CoreWebView2,
            this,
            _settingsService,
            _engineManager,
            _ytDlpService,
            _downloadManager);

        Loaded += OnWindowLoaded;
        Closing += OnWindowClosing;
    }

    private async void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PulseDL",
                "WebView2");
            Directory.CreateDirectory(userDataFolder);

            var env = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
            await WebView.EnsureCoreWebView2Async(env);

            var core = WebView.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
#if !DEBUG
            core.Settings.AreDevToolsEnabled = false;
#endif

            core.AddWebResourceRequestedFilter(VirtualOrigin + "*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += OnWebResourceRequested;
            core.WebMessageReceived += (_, args) => _bridge.HandleMessage(args.WebMessageAsJson);

            core.Navigate(VirtualOrigin + "index.html");
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Failed to initialize WebView2 runtime:\n{ex.Message}\n\nPlease ensure Microsoft Edge WebView2 Runtime is installed.",
                "PulseDL Startup Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (!e.Request.Uri.StartsWith(VirtualOrigin, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var relativePath = e.Request.Uri[VirtualOrigin.Length..];
        var queryIdx = relativePath.IndexOf('?');
        if (queryIdx >= 0)
        {
            relativePath = relativePath[..queryIdx];
        }

        if (string.IsNullOrWhiteSpace(relativePath))
        {
            relativePath = "index.html";
        }

        var resourceName = "PulseDL.App.wwwroot." + relativePath.Replace('/', '.').Replace('\\', '.');
        var assembly = Assembly.GetExecutingAssembly();
        var stream = assembly.GetManifestResourceStream(resourceName);

        if (stream is null)
        {
            e.Response = WebView.CoreWebView2.Environment.CreateWebResourceResponse(
                Stream.Null,
                404,
                "Not Found",
                "Content-Type: text/plain");
            return;
        }

        var contentType = GetContentType(relativePath);
        e.Response = WebView.CoreWebView2.Environment.CreateWebResourceResponse(
            stream,
            200,
            "OK",
            $"Content-Type: {contentType}; charset=utf-8");
    }

    private static string GetContentType(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".html" => "text/html",
            ".css" => "text/css",
            ".js" => "application/javascript",
            ".svg" => "image/svg+xml",
            ".png" => "image/png",
            ".json" => "application/json",
            _ => "application/octet-stream"
        };
    }

    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _bridge.Dispose();
        _downloadManager.Dispose();
    }
}
