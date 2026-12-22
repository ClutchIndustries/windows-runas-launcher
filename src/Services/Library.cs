using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WindowsRunAsLauncher.Services;

internal enum SignIn { Current, DifferentUser, NetworkOnly }

internal record Account(Guid Id, string Name, string Username, byte[] Secret)
{
    public string Display => $"{Name} · {Username}";

    internal static (string User, string? Domain) Split(string username)
    {
        if (string.IsNullOrWhiteSpace(username) || username.Any(char.IsControl))
            throw new ArgumentException("Enter a user name.");
        var parts = username.Split('\\');
        return parts switch
        {
            [var domain, var user] when domain.Length > 0 && user.Length > 0 =>
                (user, domain == "." ? Environment.MachineName : domain),
            [var user] when !user.Contains('@') => (user, Environment.MachineName),
            [var upn] when upn.Split('@') is [{ Length: > 0 }, { Length: > 0 }] => (upn, null),
            _ => throw new ArgumentException(@"Use DOMAIN\user, SERVER\user or user@example.com.")
        };
    }

    internal static byte[] Protect(SecureString password)
    {
        if (password.Length is 0 or > 1280) throw new ArgumentException("Enter a password.");
        var buffer = new byte[(password.Length + 1) * 2];
        var ptr = Marshal.SecureStringToGlobalAllocUnicode(password);
        try
        {
            Marshal.Copy(ptr, buffer, 0, buffer.Length - 2);
            return ProtectedData.Protect(buffer, null, DataProtectionScope.CurrentUser);
        }
        finally
        {
            Marshal.ZeroFreeGlobalAllocUnicode(ptr);
            CryptographicOperations.ZeroMemory(buffer);
        }
    }

    internal void UsePassword(Action<byte[]> action)
    {
        var bytes = ProtectedData.Unprotect(Secret, null, DataProtectionScope.CurrentUser);
        try { action(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
}

internal record LaunchItem(Guid Id, string Name, string Path, string Arguments, SignIn Mode,
    Guid? AccountId, bool Elevate)
{
    internal string CommandLine => Arguments.Length == 0 ? $"\"{Path}\"" : $"\"{Path}\" {Arguments}";

    internal void Validate()
    {
        if (Id == Guid.Empty || string.IsNullOrWhiteSpace(Name) || Name.Any(char.IsControl))
            throw new ArgumentException("Give this app a name.");
        if (string.IsNullOrWhiteSpace(Path) || !System.IO.Path.IsPathFullyQualified(Path) ||
            !Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || Path.Contains('"') ||
            Path.Any(char.IsControl) || Arguments == null || Arguments.Contains('\0'))
            throw new ArgumentException("Choose an application file ending in .exe and check the arguments.");
        if (!Enum.IsDefined(Mode) || (Mode == SignIn.Current) != (AccountId == null))
            throw new ArgumentException("Select an account for this app.");
        if (Mode == SignIn.DifferentUser && Elevate)
            throw new ArgumentException("For administrator access, choose your current account or Network only.");
        if (Mode != SignIn.Current && CommandLine.Length >= 1024)
            throw new ArgumentException("The app path and arguments together are too long for Windows Run As.");
    }
}

internal sealed record Library(Account[] Accounts, LaunchItem[] Apps)
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Clutch Industries", "Windows RunAs Launcher");
    private static readonly string FileName = Path.Combine(Folder, "library.dat");
    private static readonly JsonSerializerOptions Options = new()
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        IgnoreReadOnlyProperties = true,
        Converters = { new JsonStringEnumConverter<SignIn>(allowIntegerValues: false) }
    };

    internal static Library Load()
    {
        if (!File.Exists(FileName)) return new([], []);
        var bytes = ProtectedData.Unprotect(File.ReadAllBytes(FileName), null, DataProtectionScope.CurrentUser);
        try { return Parse(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    internal static Library Parse(byte[] bytes)
    {
        using var doc = JsonDocument.Parse(bytes);
        // Isolate invalid records. Never turn an unknown mode into a different sign-in.
        IEnumerable<T> Read<T>(string key, Action<T> validate) where T : class
        {
            if (!doc.RootElement.TryGetProperty(key, out var array) || array.ValueKind != JsonValueKind.Array)
                yield break;
            foreach (var element in array.EnumerateArray())
            {
                T? item;
                try
                {
                    item = element.Deserialize<T>(Options);
                    if (item == null) continue;
                    validate(item);
                }
                catch (Exception ex) when (ex is JsonException or ArgumentException) { continue; }
                yield return item;
            }
        }
        var accounts = Read<Account>(nameof(Accounts), a =>
        {
            if (a.Id == Guid.Empty || string.IsNullOrWhiteSpace(a.Name) || a.Secret.Length == 0)
                throw new ArgumentException();
            Account.Split(a.Username);
        }).DistinctBy(a => a.Id).ToArray();
        var apps = Read<LaunchItem>(nameof(Apps), a => a.Validate())
            .Where(a => a.AccountId == null || accounts.Any(c => c.Id == a.AccountId))
            .DistinctBy(a => a.Id).ToArray();
        return new(accounts, apps);
    }

    internal void Save()
    {
        Directory.CreateDirectory(Folder);
        var temp = Path.Combine(Folder, Path.GetRandomFileName());
        var data = JsonSerializer.SerializeToUtf8Bytes(this, Options);
        try
        {
            File.WriteAllBytes(temp, ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser));
            File.Move(temp, FileName, true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(data);
            File.Delete(temp);
        }
    }

    internal LaunchItem Find(Guid id) => Apps.SingleOrDefault(a => a.Id == id)
        ?? throw new InvalidOperationException("This app is no longer available. Open Windows RunAs Launcher to check your apps.");
}
