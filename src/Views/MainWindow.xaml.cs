using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WindowsRunAsLauncher.Services;

namespace WindowsRunAsLauncher.Views;

internal partial class MainWindow : Window
{
    private record Tile(LaunchItem Item, ImageSource Icon, string Account, string Mode);
    private Library _library;
    private Tile[] _tiles = [];

    internal MainWindow(Library library)
    {
        _library = library;
        InitializeComponent();
        Refresh();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromHours(6) };
        timer.Tick += async (_, _) => await Updates.CheckAsync();
        Updates.Changed += ShowUpdate;
        Closed += (_, _) =>
        {
            timer.Stop();
            Updates.Changed -= ShowUpdate;
        };
        timer.Start();
        _ = Updates.CheckAsync();
    }

    internal void ShowUpdate()
    {
        var update = Updates.Available;
        UpdateMessage.Text = update == null ? "" : $"Update available · {update.Version}  ";
        UpdateBar.Visibility = update == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private static ImageSource ReadIcon(string path)
    {
        try
        {
            using var icon = System.Drawing.Icon.ExtractIcon(path, 0, 64);
            if (icon != null) return Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or System.ComponentModel.Win32Exception or NotSupportedException) { }
        return Imaging.CreateBitmapSourceFromHIcon(System.Drawing.SystemIcons.Application.Handle,
            Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
    }

    private void Refresh()
    {
        _tiles = _library.Apps.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).Select(a =>
        {
            string account = _library.Accounts.SingleOrDefault(c => c.Id == a.AccountId)?.Name ?? "My Windows account";
            string mode = a.Mode == SignIn.NetworkOnly ? "Network only" :
                a.Mode == SignIn.DifferentUser ? "Run as another user" : "";
            if (a.Elevate) mode = mode.Length == 0 ? "Administrator" : mode + " · Administrator";
            return new Tile(a, ReadIcon(a.Path), account, mode);
        }).ToArray();
        ShowTiles();
    }

    private void Filter(object sender, TextChangedEventArgs e) => ShowTiles();

    private void ShowTiles()
    {
        var visible = _tiles.Where(t => t.Item.Name.Contains(Search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToArray();
        Tiles.ItemsSource = visible;
        Count.Text = visible.Length == 1 ? "1 app" : $"{visible.Length} apps";
        Empty.Visibility = visible.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        bool first = _tiles.Length == 0;
        First.Visibility = first ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = first ? "Bring your apps together" : "No matching apps";
        EmptyHint.Text = first ? "Choose a program and how you want to sign in. Your saved accounts can be used with more than one app." : "Try a different name.";
    }

    private static LaunchItem Selected(object sender) => ((Tile)((Button)sender).DataContext).Item;

    private async void Open(object sender, RoutedEventArgs e)
    {
        var item = Selected(sender);
        IsEnabled = false;
        Status.Text = $"Opening {item.Name}…";
        try
        {
            await Launch.StartAsync(_library, item.Id);
            Status.Text = $"Requested launch of {item.Name}.";
        }
        catch (Exception ex)
        {
            Status.Text = $"{item.Name} didn't open.";
            App.ShowError(ex);
        }
        finally { IsEnabled = true; }
    }

    private void About(object sender, RoutedEventArgs e) =>
        new AboutWindow { Owner = this }.ShowDialog();

    private void Accounts(object sender, RoutedEventArgs e)
    {
        var dialog = new AccountsWindow(_library) { Owner = this };
        dialog.ShowDialog();
        _library = dialog.Library;
        Refresh();
    }

    private void Add(object sender, RoutedEventArgs e) => EditApp(null);
    private void Edit(object sender, RoutedEventArgs e) => EditApp(Selected(sender));

    private void EditApp(LaunchItem? item)
    {
        var editor = new EditWindow(_library, item) { Owner = this };
        editor.ShowDialog();
        _library = editor.Library;
        Search.Clear();
        Refresh();
    }

    private void Shortcut(object sender, RoutedEventArgs e)
    {
        var item = Selected(sender);
        try
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string name = string.Concat(item.Name.Split(Path.GetInvalidFileNameChars())).TrimEnd(' ', '.');
            if (name.Length == 0) name = "Launch app";
            string file = Path.Combine(desktop, name + ".lnk");
            for (int i = 2; File.Exists(file); i++)
                file = Path.Combine(desktop, $"{name} ({i}).lnk");
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
            try
            {
                dynamic link = shell.CreateShortcut(file);
                try
                {
                    link.TargetPath = Environment.ProcessPath!;
                    link.Arguments = $"--launch {item.Id:N}";
                    link.WorkingDirectory = AppContext.BaseDirectory;
                    link.IconLocation = item.Path + ",0";
                    link.Description = item.Name;
                    link.Save();
                }
                finally { Marshal.FinalReleaseComObject(link); }
            }
            finally { Marshal.FinalReleaseComObject(shell); }
            if (!File.Exists(file)) throw new IOException("Windows couldn't create the shortcut.");
            Status.Text = $"Created {Path.GetFileNameWithoutExtension(file)} on your desktop.";
        }
        catch (Exception ex) { App.ShowError(ex); }
    }
}
