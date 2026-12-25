using System.Security.Cryptography;
using System.Text;

namespace WPFLLM.Services;

/// <summary>Protect new key values with the current Windows user. Old plaintext fields are read in place.</summary>
internal static class ProfileCredentials
{
    private const string Prefix = "dpapi:v1:";

    public static string Write(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Saving credentials requires Windows.");
        var plain = Encoding.UTF8.GetBytes(value);
        try { return Prefix + Convert.ToBase64String(ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser)); }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    public static string Read(string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return string.Empty;
        if (!stored.StartsWith(Prefix, StringComparison.Ordinal)) return stored;
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Opening credentials requires Windows.");
        var plain = ProtectedData.Unprotect(Convert.FromBase64String(stored[Prefix.Length..]), null, DataProtectionScope.CurrentUser);
        try { return Encoding.UTF8.GetString(plain); }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
}
