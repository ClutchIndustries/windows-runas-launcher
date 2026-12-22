using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using WindowsRunAsLauncher.Services;

namespace WindowsRunAsLauncher.Views;

internal partial class EditWindow : Window
{
    internal Library Library { get; private set; }
    private readonly LaunchItem? _original;
    private SignIn SelectedMode => (SignIn)Mode.SelectedIndex;

    internal EditWindow(Library library, LaunchItem? item)
    {
        Library = library;
        _original = item;
        InitializeComponent();
        Heading.Text = item == null ? "Add an app" : "Edit app";
        RemoveButton.Visibility = item == null ? Visibility.Hidden : Visibility.Visible;
        Label.Text = item?.Name ?? "";
        FilePath.Text = item?.Path ?? "";
        Arguments.Text = item?.Arguments ?? "";
        Mode.SelectedIndex = (int)(item?.Mode ?? SignIn.Current);
        AccountPicker.ItemsSource = Library.Accounts;
        AccountPicker.SelectedValue = item?.AccountId;
        Elevate.IsChecked = item?.Elevate ?? false;
    }

    private void Browse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Choose an application", Filter = "Applications (*.exe)|*.exe" };
        if (dialog.ShowDialog(this) != true) return;
        FilePath.Text = dialog.FileName;
        if (string.IsNullOrWhiteSpace(Label.Text)) Label.Text = Path.GetFileNameWithoutExtension(dialog.FileName);
    }

    private void ModeChanged(object sender, SelectionChangedEventArgs e)
    {
        AccountPanel.Visibility = SelectedMode == SignIn.Current ? Visibility.Collapsed : Visibility.Visible;
        Explanation.Text = SelectedMode switch
        {
            SignIn.NetworkOnly => "Keep your local Windows session. The app uses the saved account when it connects to other computers.",
            SignIn.DifferentUser => "Open the app with the saved user's local permissions and Windows profile.",
            _ => "Open the app as you normally would."
        };
        Elevate.IsEnabled = SelectedMode != SignIn.DifferentUser;
        if (!Elevate.IsEnabled) Elevate.IsChecked = false;
        ElevationHint.Text = SelectedMode switch
        {
            SignIn.NetworkOnly => "For apps that need administrator access, Windows asks for approval first. The launcher then applies the network account.",
            SignIn.DifferentUser => "To request administrator approval, use your current account or Network only.",
            _ => "Turn this on for programs that need to make changes to your computer."
        };
    }

    private void Accounts(object sender, RoutedEventArgs e)
    {
        var selected = AccountPicker.SelectedValue;
        var dialog = new AccountsWindow(Library) { Owner = this };
        dialog.ShowDialog();
        Library = dialog.Library;
        AccountPicker.ItemsSource = Library.Accounts;
        AccountPicker.SelectedValue = dialog.LastSaved ?? selected;
    }

    private void Save(object sender, RoutedEventArgs e)
    {
        try
        {
            var item = new LaunchItem(_original?.Id ?? Guid.NewGuid(), Label.Text.Trim(),
                FilePath.Text.Trim().Trim('"'), Arguments.Text, SelectedMode,
                SelectedMode == SignIn.Current ? null : (Guid?)AccountPicker.SelectedValue, Elevate.IsChecked == true);
            item.Validate();
            if (!File.Exists(item.Path)) throw new ArgumentException("Choose an application that Windows can open.");
            if (Library.Apps.Any(a => a.Id != item.Id && a.Name.Equals(item.Name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Choose a different name for this tile.");
            Commit(Library with { Apps = [.. Library.Apps.Where(a => a.Id != item.Id), item] });
        }
        catch (Exception ex) { App.ShowError(ex); }
    }

    private void Remove(object sender, RoutedEventArgs e)
    {
        if (_original == null || MessageBox.Show(this,
            $"Remove {_original.Name} from the launcher? Its desktop shortcuts will stop working. The program stays installed.",
            Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try { Commit(Library with { Apps = Library.Apps.Where(a => a.Id != _original.Id).ToArray() }); }
        catch (Exception ex) { App.ShowError(ex); }
    }

    private void Commit(Library updated)
    {
        updated.Save();
        Library = updated;
        DialogResult = true;
    }
}
