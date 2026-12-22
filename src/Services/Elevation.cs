using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace WindowsRunAsLauncher.Services;

internal static class Elevation
{
    // UAC can switch accounts. Only the original user opens their protected library.
    // Give the approved helper one request, never access to the rest of the library.
    private static string PipeName(Guid id) => $"WindowsRunAsLauncher-{id:N}";

    internal static async Task RequestAsync(LaunchItem app, Account account)
    {
        if (app.Mode != SignIn.NetworkOnly || !app.Elevate || app.AccountId != account.Id)
            throw new InvalidOperationException("Check this app's sign-in settings.");
        var ticket = Guid.NewGuid();
        using var identity = WindowsIdentity.GetCurrent();
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new(identity.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.Read, AccessControlType.Allow));
        using var server = NamedPipeServerStreamAcl.Create(PipeName(ticket), PipeDirection.Out, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 16384, security);
        using var helper = Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
        {
            Verb = "runas", UseShellExecute = true, WorkingDirectory = AppContext.BaseDirectory,
            ArgumentList = { "--elevated", ticket.ToString("N"), app.Path }
        }) ?? throw new InvalidOperationException("Windows couldn't open the administrator prompt.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await server.WaitForConnectionAsync(timeout.Token);
        if (!GetNamedPipeClientProcessId(server.SafePipeHandle, out int pid) || pid != helper.Id || helper.HasExited)
            throw new UnauthorizedAccessException("Couldn't verify the administrator window.");
        using var writer = new BinaryWriter(server, Encoding.UTF8, leaveOpen: true);
        writer.Write(app.Arguments);
        writer.Write(account.Username);
        account.UsePassword(password =>
        {
            writer.Write(password.Length);
            writer.Write(password);
        });
        writer.Flush();
        await helper.WaitForExitAsync();
    }

    internal static void Receive(Guid ticket, string path)
    {
        if (!Launch.IsAdministrator()) throw new UnauthorizedAccessException("Windows administrator approval is required.");
        using var pipe = new NamedPipeClientStream(".", PipeName(ticket), PipeDirection.In,
            PipeOptions.None, TokenImpersonationLevel.Identification);
        pipe.Connect(10000);
        if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out int pid))
            throw new UnauthorizedAccessException("Couldn't identify the launcher.");
        using var sender = Process.GetProcessById(pid);
        using var self = Process.GetCurrentProcess();
        if (sender.SessionId != self.SessionId || !string.Equals(sender.MainModule?.FileName,
            Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("The request didn't come from this launcher.");
        using var reader = new BinaryReader(pipe, Encoding.UTF8, leaveOpen: true);
        var item = new LaunchItem(ticket, "Application", path, reader.ReadString(),
            SignIn.NetworkOnly, ticket, true);
        string user = reader.ReadString();
        int length = reader.ReadInt32();
        if (length is < 4 or > 2562) throw new InvalidDataException("Invalid sign-in.");
        var password = new byte[length];
        try
        {
            pipe.ReadExactly(password);
            Launch.StartAs(item, user, password);
        }
        finally { CryptographicOperations.ZeroMemory(password); }
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out int processId);
    [DllImport("kernel32.dll")]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out int processId);
}
