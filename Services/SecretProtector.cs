using System;
using System.Security.Cryptography;
using System.Text;

namespace ScrcpyGui.Services
{
    public static class SecretProtector
    {
        private const string Prefix = "dpapi:v1:";

        public static string Protect(string? value)
        {
            if (string.IsNullOrEmpty(value) || value.StartsWith(Prefix, StringComparison.Ordinal))
            {
                return value ?? string.Empty;
            }

            try
            {
                var protectedBytes = ProtectedData.Protect(
                    Encoding.UTF8.GetBytes(value),
                    null,
                    DataProtectionScope.CurrentUser);
                return Prefix + Convert.ToBase64String(protectedBytes);
            }
            catch
            {
                // Fall back to the original value if DPAPI is unavailable.
                return value;
            }
        }

        public static string Unprotect(string? value)
        {
            if (string.IsNullOrEmpty(value) || !value.StartsWith(Prefix, StringComparison.Ordinal))
            {
                return value ?? string.Empty;
            }

            try
            {
                var protectedBytes = Convert.FromBase64String(value.Substring(Prefix.Length));
                var clearBytes = ProtectedData.Unprotect(
                    protectedBytes,
                    null,
                    DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(clearBytes);
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}
