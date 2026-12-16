using System;
using System.Text.RegularExpressions;

namespace ScrcpyGui.Services
{
    public static class RpaActionSafety
    {
        private static readonly Regex NumericKey = new(@"^\d{1,3}$", RegexOptions.Compiled);
        private static readonly Regex NamedKey = new(@"^KEYCODE_[A-Z0-9_]+$", RegexOptions.Compiled);
        private static readonly Regex BareKey = new(@"^[A-Z][A-Z0-9_]{1,40}$", RegexOptions.Compiled);

        public static bool IsValidKeyEvent(string? value)
        {
            var key = value?.Trim().ToUpperInvariant();
            return !string.IsNullOrEmpty(key) &&
                   (NumericKey.IsMatch(key) || NamedKey.IsMatch(key) || BareKey.IsMatch(key));
        }

        public static string NormalizeKeyEvent(string value)
        {
            var key = value.Trim();
            if (key.Length == 0 || key.All(char.IsDigit))
            {
                return key;
            }

            return key.StartsWith("KEYCODE_", StringComparison.OrdinalIgnoreCase)
                ? key.ToUpperInvariant()
                : "KEYCODE_" + key.ToUpperInvariant();
        }

        // Quotes one argument for the device-side POSIX shell. ADB still passes the
        // argument through /system/bin/sh, so single quotes are the safest boundary.
        public static string QuoteForDeviceShell(string value)
        {
            return "'" + value.Replace("'", "'\\''") + "'";
        }

        public static bool TryPrepareInputText(string? value, out string quoted, out string error)
        {
            quoted = string.Empty;
            error = string.Empty;
            if (string.IsNullOrEmpty(value))
            {
                error = "文本为空";
                return false;
            }

            if (value.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
            {
                error = "文本包含换行或控制字符";
                return false;
            }

            // input text uses %s for a space; keep the existing ADB convention.
            quoted = QuoteForDeviceShell(value.Replace(" ", "%s"));
            return true;
        }

        public static bool TryQuoteUnicodeText(string? value, out string quoted, out string error)
        {
            quoted = string.Empty;
            error = string.Empty;
            if (string.IsNullOrEmpty(value))
            {
                error = "文本为空";
                return false;
            }

            if (value.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
            {
                error = "文本包含换行或控制字符";
                return false;
            }

            quoted = QuoteForDeviceShell(value);
            return true;
        }

        public static bool ContainsNonAscii(string? value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            foreach (var c in value)
            {
                if (c > 127)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
