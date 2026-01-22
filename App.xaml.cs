using System.Configuration;
using System.Data;
using System.IO;
using System.Windows;

namespace ImageOcrSearch;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        Logger.Initialize();

        DispatcherUnhandledException += (_, args) =>
        {
            Logger.LogException("UI thread unhandled exception", args.Exception);
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
            {
                Logger.LogException("AppDomain unhandled exception", ex);
            }
            else
            {
                Logger.Log("AppDomain unhandled exception (non-Exception).");
            }
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Logger.LogException("Unobserved task exception", args.Exception);
            args.SetObserved();
        };

        Logger.Log("App started.");
        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Logger.Log("App exit.");
        base.OnExit(e);
    }
}

