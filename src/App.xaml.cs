using System.ComponentModel;
using System.Windows;
using WindowsRunAsLauncher.Services;
using WindowsRunAsLauncher.Views;

namespace WindowsRunAsLauncher;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            switch (e.Args)
            {
                case []:
                    using (var editLock = new Mutex(false, @"Local\Clutch.WindowsRunAsLauncher.Editor", out bool first))
                    {
                        if (first) new MainWindow(Library.Load()).ShowDialog();
                        else MessageBox.Show("Windows RunAs Launcher is already open.", "Windows RunAs Launcher");
                    }
                    break;
                case ["--launch", var key] when Guid.TryParseExact(key, "N", out var id):
                    await Launch.StartAsync(Library.Load(), id);
                    break;
                case ["--elevated", var request, var path] when Guid.TryParseExact(request, "N", out var ticket):
                    Elevation.Receive(ticket, path);
                    break;
                default:
                    throw new ArgumentException("Open Windows RunAs Launcher and create a new shortcut for this app.");
            }
            Shutdown();
        }
        catch (Exception ex)
        {
            ShowError(ex);
            Shutdown(1);
        }
    }

    internal static void ShowError(Exception ex)
    {
        if (ex is Win32Exception { NativeErrorCode: 1223 }) return;
        var message = ex switch
        {
            Win32Exception { NativeErrorCode: 740 } => "This app needs administrator access. Edit it and choose your current account or Network only, then turn on administrator approval.",
            Win32Exception { NativeErrorCode: 1326 } => "Windows couldn't sign in. Check the user name and password in Accounts.",
            OperationCanceledException => "The administrator window didn't respond in time. Please try again.",
            System.Security.Cryptography.CryptographicException => "Windows couldn't unlock your saved data. Check that you're using the Windows profile that saved it.",
            _ => ex.Message
        };
        MessageBox.Show(message, "Windows RunAs Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
