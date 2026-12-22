using System.Windows;
using System.Windows.Controls;
using WindowsRunAsLauncher.Services;

namespace WindowsRunAsLauncher.Views;

internal partial class AccountsWindow : Window
{
    internal Library Library { get; private set; }
    internal Guid? LastSaved { get; private set; }
    private Account? Current => List.SelectedItem as Account;

    internal AccountsWindow(Library library)
    {
        Library = library;
        InitializeComponent();
        Refresh();
    }

    private void Refresh()
    {
        List.ItemsSource = Library.Accounts.OrderBy(a => a.Name).ToArray();
        List.SelectedIndex = Library.Accounts.Length > 0 ? 0 : -1;
        ShowAccount();
    }

    private void Select(object sender, SelectionChangedEventArgs e) => ShowAccount();
    private void ShowAccount()
    {
        var account = Current;
        Label.Text = account?.Name ?? "";
        User.Text = account?.Username ?? "";
        Password.Clear();
        Heading.Text = account == null ? "New account" : "Edit account";
        PasswordHint.Text = account == null ? "" : "Leave blank to keep the saved password.";
        RemoveButton.Visibility = account == null ? Visibility.Hidden : Visibility.Visible;
    }

    private void New(object sender, RoutedEventArgs e)
    {
        List.SelectedIndex = -1;
        ShowAccount();
        Label.Focus();
    }

    private void Save(object sender, RoutedEventArgs e)
    {
        try
        {
            string name = Label.Text.Trim(), user = User.Text.Trim();
            if (name.Length == 0) throw new ArgumentException("Give this account a name.");
            var old = Current;
            if (Library.Accounts.Any(a => a.Id != old?.Id && name.Equals(a.Name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Choose a different account name.");
            Account.Split(user);
            using var password = Password.SecurePassword;
            var secret = password.Length == 0 && old != null ? old.Secret : Account.Protect(password);
            var account = new Account(old?.Id ?? Guid.NewGuid(), name, user, secret);
            var updated = Library with { Accounts = [.. Library.Accounts.Where(a => a.Id != account.Id), account] };
            updated.Save();
            Library = updated;
            LastSaved = account.Id;
            Password.Clear();
            DialogResult = true;
        }
        catch (Exception ex) { App.ShowError(ex); }
    }

    private void Remove(object sender, RoutedEventArgs e)
    {
        if (Current is not { } account) return;
        var used = Library.Apps.Where(a => a.AccountId == account.Id).Select(a => a.Name).ToArray();
        if (used.Length > 0)
        {
            MessageBox.Show(this, $"Choose a different account for these apps first.\n\n{string.Join(", ", used)}", Title);
            return;
        }
        if (MessageBox.Show(this, $"Remove the saved sign-in for {account.Name}?", Title,
            MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            var updated = Library with { Accounts = Library.Accounts.Where(a => a.Id != account.Id).ToArray() };
            updated.Save();
            Library = updated;
            Refresh();
        }
        catch (Exception ex) { App.ShowError(ex); }
    }
}
