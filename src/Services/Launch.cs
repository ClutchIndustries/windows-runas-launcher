using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace WindowsRunAsLauncher.Services;

internal static class Launch
{
    internal static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    internal static async Task StartAsync(Library library, Guid id)
    {
        var app = library.Find(id);
        app.Validate();
        if (!File.Exists(app.Path)) throw new FileNotFoundException($"Can't find {app.Path}. Edit the app to check its location.");
        if (app.Mode == SignIn.Current)
        {
            using var child = Process.Start(new ProcessStartInfo(app.Path, app.Arguments)
            {
                WorkingDirectory = Path.GetDirectoryName(app.Path)!,
                UseShellExecute = true,
                Verb = app.Elevate ? "runas" : "open"
            });
            return;
        }
        var account = library.Accounts.Single(c => c.Id == app.AccountId);
        if (app.Elevate && !IsAdministrator())
        {
            await Elevation.RequestAsync(app, account);
            return;
        }
        try
        {
            account.UsePassword(password => StartAs(app, account.Username, password));
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 740 &&
            app.Mode == SignIn.NetworkOnly && !IsAdministrator())
        {
            // An executable manifest may require elevation even without the explicit preference.
            await Elevation.RequestAsync(app with { Elevate = true }, account);
        }
    }

    internal static void StartAs(LaunchItem app, string username, byte[] password)
    {
        app.Validate();
        if (app.Mode == SignIn.Current || app.Elevate && !IsAdministrator())
            throw new InvalidOperationException("Windows hasn't approved administrator access.");
        if (password.Length is < 4 or > 2562 || password.Length % 2 != 0 ||
            password[^2] != 0 || password[^1] != 0)
            throw new InvalidDataException("Save the password again in Accounts.");
        var (user, domain) = Account.Split(username);
        const int withProfile = 1, networkOnly = 2, unicodeEnvironment = 0x400;
        bool net = app.Mode == SignIn.NetworkOnly;
        var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>() };
        // Keep the local profile for network-only launches, including the elevated caller's token.
        nint environment = net ? GetEnvironmentStringsW() : 0;
        if (net && environment == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            if (!CreateProcessWithLogonW(user, domain, password, net ? networkOnly : withProfile,
                app.Path, new StringBuilder(app.CommandLine), net ? unicodeEnvironment : 0,
                environment, Path.GetDirectoryName(app.Path)!, ref startup, out var child))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            CloseHandle(child.Thread);
            CloseHandle(child.Process);
        }
        finally { if (environment != 0) FreeEnvironmentStringsW(environment); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public int Size;
        public nint Reserved, Desktop, Title;
        public int X, Y, Width, Height, Columns, Rows, Fill, Flags;
        public short Show, ReservedLength;
        public nint ReservedBytes, Input, Output, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo
    {
        public nint Process, Thread;
        public int ProcessId, ThreadId;
    }

    [DllImport("advapi32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessWithLogonW(string user, string? domain, [In] byte[] password,
        int logonFlags, string applicationName, StringBuilder commandLine, int creationFlags,
        nint environment, string directory, ref StartupInfo startup, out ProcessInfo process);
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern nint GetEnvironmentStringsW();
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool FreeEnvironmentStringsW(nint environment);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);
}
