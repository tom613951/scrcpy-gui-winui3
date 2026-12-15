using System;
using System.Collections.Generic;
using System.Linq;

namespace ScrcpyGui.Services
{
    public readonly record struct AdbDeviceEntry(string Serial, string Status, string? ListedModel);
    public readonly record struct AdbEndpoint(string Serial, string Status, string? HardwareSerial);

    // Mirrors scrcpy v5.1's adb_parser.c: serials may contain spaces, so parse from the end.
    public static class AdbDeviceParser
    {
        private const string Header = "List of devices attached";
        private const string MdnsConnectSuffix = "._adb-tls-connect._tcp";

        private static readonly HashSet<string> KnownStates = new(StringComparer.Ordinal)
        {
            "device",
            "unauthorized",
            "offline",
            "bootloader",
            "host",
            "recovery",
            "rescue",
            "sideload",
            "authorizing",
            "connecting",
            "detached"
        };

        public static List<AdbDeviceEntry> Parse(string? output)
        {
            var devices = new List<AdbDeviceEntry>();
            if (string.IsNullOrEmpty(output))
            {
                return devices;
            }

            var headerFound = false;
            foreach (var rawLine in output.Split('\n'))
            {
                var line = rawLine.TrimEnd('\r');
                if (!headerFound)
                {
                    if (line.StartsWith(Header, StringComparison.Ordinal))
                    {
                        headerFound = true;
                    }
                    continue;
                }

                var entry = ParseLine(line);
                if (entry.HasValue)
                {
                    devices.Add(entry.Value);
                }
            }

            return devices;
        }

        public static AdbDeviceEntry? ParseLine(string? line)
        {
            if (string.IsNullOrEmpty(line) || line[0] == '*' ||
                line.StartsWith("adb server", StringComparison.Ordinal))
            {
                return null;
            }

            var length = line.Length;
            string? state = null;
            string? model = null;
            var stateStart = 0;

            while (true)
            {
                var end = length;
                while (end > 0 && (line[end - 1] == ' ' || line[end - 1] == '\t'))
                {
                    end--;
                }

                var start = end;
                while (start > 0 && line[start - 1] != ' ' && line[start - 1] != '\t')
                {
                    start--;
                }

                if (start == end)
                {
                    return null;
                }

                var token = line.Substring(start, end - start);
                if (token.StartsWith("model:", StringComparison.Ordinal))
                {
                    model = token.Substring("model:".Length);
                }
                else if (KnownStates.Contains(token))
                {
                    state = token;
                    stateStart = start;
                    break;
                }
                else if (token is "permissions" or "permissions;")
                {
                    // "no permissions" spans two tokens and may be followed by ";".
                    if (start >= 4 &&
                        string.CompareOrdinal(line, start - 3, "no ", 0, 3) == 0 &&
                        (line[start - 4] == ' ' || line[start - 4] == '\t'))
                    {
                        state = "no permissions";
                        stateStart = start - 3;
                        break;
                    }
                }

                length = start;
            }

            var serialEnd = stateStart;
            while (serialEnd > 0 && (line[serialEnd - 1] == ' ' || line[serialEnd - 1] == '\t'))
            {
                serialEnd--;
            }

            if (serialEnd == 0)
            {
                return null;
            }

            return new AdbDeviceEntry(line.Substring(0, serialEnd), state!, model);
        }

        public static bool IsMdnsEndpoint(string? serial)
        {
            return !string.IsNullOrWhiteSpace(serial) &&
                   serial.TrimEnd('.').EndsWith(MdnsConnectSuffix, StringComparison.OrdinalIgnoreCase);
        }

        public static string GetDisplaySerial(string? serial)
        {
            if (string.IsNullOrWhiteSpace(serial))
            {
                return serial ?? string.Empty;
            }

            var value = serial.TrimEnd('.');
            if (!value.EndsWith(MdnsConnectSuffix, StringComparison.OrdinalIgnoreCase))
            {
                return serial;
            }

            var instance = value.Substring(0, value.Length - MdnsConnectSuffix.Length);
            if (!instance.StartsWith("adb-", StringComparison.OrdinalIgnoreCase))
            {
                return instance;
            }

            var hardwareSerial = GetMdnsHardwareSerial(serial);
            return hardwareSerial ?? instance.Substring("adb-".Length);
        }

        public static string? GetMdnsHardwareSerial(string? serial)
        {
            if (!IsMdnsEndpoint(serial))
            {
                return null;
            }

            var value = serial!.TrimEnd('.');
            var instance = value.Substring(0, value.Length - MdnsConnectSuffix.Length);
            if (!instance.StartsWith("adb-", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var rest = instance.Substring("adb-".Length);
            var separator = rest.LastIndexOf('-');
            return separator > 0 ? rest.Substring(0, separator) : null;
        }

        public static bool IsMdnsAliasOf(string mdnsSerial, string hardwareSerial)
        {
            if (!IsMdnsEndpoint(mdnsSerial) || string.IsNullOrWhiteSpace(hardwareSerial))
            {
                return false;
            }

            var parsedHardwareSerial = GetMdnsHardwareSerial(mdnsSerial);
            return parsedHardwareSerial != null &&
                   parsedHardwareSerial.Equals(hardwareSerial.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        // Android 11+ wireless debugging exposes an mDNS alias alongside the explicit IP endpoint.
        // Drop the alias only when the same authorized device already has a directly addressable transport.
        public static HashSet<string> FindRedundantMdnsAliases(IEnumerable<AdbEndpoint> endpoints)
        {
            var list = endpoints.ToList();
            var redundant = new HashSet<string>(StringComparer.Ordinal);
            var usableHardwareSerials = list
                .Where(e => !IsMdnsEndpoint(e.Serial) &&
                            e.Status.Equals("device", StringComparison.OrdinalIgnoreCase) &&
                            !string.IsNullOrWhiteSpace(e.HardwareSerial))
                .Select(e => e.HardwareSerial!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var keptMdnsHardwareSerials = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var endpoint in list)
            {
                if (!IsMdnsEndpoint(endpoint.Serial))
                {
                    continue;
                }

                if (usableHardwareSerials.Any(hw => IsMdnsAliasOf(endpoint.Serial, hw)))
                {
                    redundant.Add(endpoint.Serial);
                    continue;
                }

                // When mDNS is the only transport, keep one authorized entry per physical device.
                var mdnsHardwareSerial = GetMdnsHardwareSerial(endpoint.Serial);
                if (endpoint.Status.Equals("device", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(mdnsHardwareSerial) &&
                    !keptMdnsHardwareSerials.Add(mdnsHardwareSerial))
                {
                    redundant.Add(endpoint.Serial);
                }
            }

            return redundant;
        }
    }
}
