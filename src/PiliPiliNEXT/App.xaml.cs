using Microsoft.UI.Xaml;

namespace PiliPiliNEXT;

public partial class App : Application
{
    internal static int UiUnhandledCount;
    private MainWindow? _window;
    private Mutex? _instance;
    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            Interlocked.Increment(ref UiUnhandledCount);
            Directory.CreateDirectory(Services.AppStore.Root);
            // Do not log exception messages or HTTP URLs, which can contain session data.
            File.AppendAllText(Path.Combine(Services.AppStore.Root, "crash.log"), $"{DateTimeOffset.Now:o} {e.Exception.GetType().FullName}\n{e.Exception.StackTrace}\n");
        };
    }
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _instance = new Mutex(true, "Local\\PiliPiliNEXT.Desktop", out var primary);
        if (!primary) { Exit(); return; }
        _window = new MainWindow();
        _window.Closed += (_, _) => { _instance?.ReleaseMutex(); _instance?.Dispose(); };
        _window.Activate();
    }
}
