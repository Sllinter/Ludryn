using Ludryn.Services;
using Microsoft.Windows.AppLifecycle;
using Microsoft.UI.Xaml;

namespace Ludryn;

public partial class App : Application
{
    private const string MainInstanceKey = "Ludryn.MainInstance";
    private static Window? _window;
    private AppInstance? _mainInstance;
    private bool _activationPending;
    private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromHours(6) };
    internal static AppUpdateService Updates { get; private set; } = null!;

    public App()
    {
        InitializeComponent();
        UnhandledException += App_UnhandledException;
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        var currentInstance = AppInstance.GetCurrent();
        _mainInstance = AppInstance.FindOrRegisterForKey(MainInstanceKey);

        if (!_mainInstance.IsCurrent)
        {
            LudrynLogger.Log("app", "Redirecting activation to the existing Ludryn instance.");
            await _mainInstance.RedirectActivationToAsync(currentInstance.GetActivatedEventArgs());
            Exit();
            return;
        }

        _mainInstance.Activated += MainInstance_Activated;
        LudrynLogger.Log("app", "Ludryn launched.");
        Updates = CreateUpdateService();
        _window = new MainWindow();
        _window.Activate();
        Updates.CleanPreviousDownloads();
        _updateTimer.Tick += async (_, _) => await Updates.CheckAsync();
        _updateTimer.Start();
        _ = Updates.CheckAsync();

        if (_activationPending)
        {
            _activationPending = false;
            BringMainWindowToFront();
        }
    }

    private static AppUpdateService CreateUpdateService()
    {
        Version version;
        string temp;
        try
        {
            var id = Windows.ApplicationModel.Package.Current.Id.Version;
            version = new Version(id.Major, id.Minor, id.Build, id.Revision);
            temp = Windows.Storage.ApplicationData.Current.TemporaryFolder.Path;
        }
        catch (InvalidOperationException)
        {
            // Unpackaged development builds have no MSIX identity.
            version = typeof(App).Assembly.GetName().Version!;
            temp = Path.GetTempPath();
        }

        var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"Ludryn/{version}");
        return new AppUpdateService(version, new GitHubReleaseClient(http), temp, AppUpdateService.RunInstallerAsync);
    }

    public static MainWindow? MainWindow() => _window as MainWindow;

    private void MainInstance_Activated(object? sender, AppActivationArguments args)
    {
        LudrynLogger.Log("app", $"Activation redirected to the main instance. Kind={args.Kind}");

        if (_window is null)
        {
            _activationPending = true;
            return;
        }

        _window.DispatcherQueue.TryEnqueue(BringMainWindowToFront);
    }

    private static void BringMainWindowToFront()
    {
        if (_window is MainWindow mainWindow)
        {
            mainWindow.BringToFront();
        }
    }

    private static void App_UnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        LudrynLogger.Error("app", $"Unhandled WinUI exception: {e.Message}", e.Exception);
    }

    private static void CurrentDomain_UnhandledException(object sender, System.UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception exception)
        {
            LudrynLogger.Error("app", "Unhandled AppDomain exception.", exception);
        }
        else
        {
            LudrynLogger.Log("app", $"Unhandled AppDomain exception object: {e.ExceptionObject}");
        }
    }

    private static void TaskScheduler_UnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        LudrynLogger.Error("app", "Unobserved task exception.", e.Exception);
        e.SetObserved();
    }
}
