using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ScrcpyGui.Services
{
    public sealed class AdbUiNode
    {
        public int Index { get; init; }
        public string Text { get; init; } = string.Empty;
        public string Description { get; init; } = string.Empty;
        public string ClassName { get; init; } = string.Empty;
        public string ResourceId { get; init; } = string.Empty;
        public int Left { get; init; }
        public int Top { get; init; }
        public int Right { get; init; }
        public int Bottom { get; init; }
        public bool Clickable { get; init; }
        public bool Editable { get; init; }
        public bool Scrollable { get; init; }
        public bool Checkable { get; init; }
        public bool Checked { get; init; }
        public bool Enabled { get; init; }

        public int CenterX => (Left + Right) / 2;
        public int CenterY => (Top + Bottom) / 2;
        public int Width => Math.Max(0, Right - Left);
        public int Height => Math.Max(0, Bottom - Top);
    }

    public sealed class AdbUiSnapshot
    {
        private const int MaxPromptNodes = 120;
        private const int MaxTextLength = 80;

        public IReadOnlyList<AdbUiNode> Nodes { get; init; } = Array.Empty<AdbUiNode>();
        public int Width { get; init; }
        public int Height { get; init; }

        public string ToPromptText()
        {
            var builder = new StringBuilder();
            builder.AppendLine($"Screen size: {Width}x{Height}. UI elements are listed by index.");
            var promptNodes = Nodes
                .Where(node => node.Clickable || node.Editable || node.Scrollable)
                .Concat(Nodes.Where(node => !node.Clickable && !node.Editable && !node.Scrollable))
                .Take(MaxPromptNodes);

            foreach (var node in promptNodes)
            {
                var flags = new List<string>();
                if (node.Clickable) flags.Add("clickable");
                if (node.Editable) flags.Add("editable");
                if (node.Scrollable) flags.Add("scrollable");
                if (node.Checkable) flags.Add(node.Checked ? "checkable,checked" : "checkable,unchecked");
                if (!node.Enabled) flags.Add("disabled");

                builder.Append('[').Append(node.Index).Append("] ");
                if (node.Text.Length > 0)
                {
                    builder.Append("text=\"").Append(EscapePromptValue(node.Text)).Append("\" ");
                }
                if (node.Description.Length > 0)
                {
                    builder.Append("desc=\"").Append(EscapePromptValue(node.Description)).Append("\" ");
                }
                builder.Append("class=").Append(node.ClassName).Append(' ');
                if (node.ResourceId.Length > 0)
                {
                    builder.Append("id=").Append(EscapePromptValue(node.ResourceId)).Append(' ');
                }
                builder.Append("bounds=(").Append(node.Left).Append(',').Append(node.Top)
                    .Append(")-(").Append(node.Right).Append(',').Append(node.Bottom).Append(')');
                if (flags.Count > 0)
                {
                    builder.Append(" ").Append(string.Join(",", flags));
                }
                builder.AppendLine();
            }

            if (Nodes.Count > MaxPromptNodes)
            {
                builder.AppendLine($"[{Nodes.Count - MaxPromptNodes} more elements omitted]");
            }
            return builder.ToString();
        }

        public AdbUiNode? FindByIndex(int index) => Nodes.FirstOrDefault(node => node.Index == index);

        public AdbUiNode? FindByText(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            var target = value.Trim();
            return Nodes.FirstOrDefault(node => node.Enabled && node.Clickable && node.Text.Equals(target, StringComparison.OrdinalIgnoreCase))
                ?? Nodes.FirstOrDefault(node => node.Enabled && node.Clickable && node.Description.Equals(target, StringComparison.OrdinalIgnoreCase))
                ?? Nodes.FirstOrDefault(node => node.Text.Equals(target, StringComparison.OrdinalIgnoreCase))
                ?? Nodes.FirstOrDefault(node => node.Description.Equals(target, StringComparison.OrdinalIgnoreCase))
                ?? Nodes.FirstOrDefault(node => node.Enabled && node.Clickable && node.Text.Contains(target, StringComparison.OrdinalIgnoreCase))
                ?? Nodes.FirstOrDefault(node => node.Enabled && node.Clickable && node.Description.Contains(target, StringComparison.OrdinalIgnoreCase))
                ?? Nodes.FirstOrDefault(node => node.Text.Contains(target, StringComparison.OrdinalIgnoreCase))
                ?? Nodes.FirstOrDefault(node => node.Description.Contains(target, StringComparison.OrdinalIgnoreCase));
        }

        private static string EscapePromptValue(string value)
        {
            var singleLine = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
            var truncated = singleLine.Length <= MaxTextLength ? singleLine : singleLine[..MaxTextLength] + "…";
            return truncated
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;");
        }
    }

    public static class AdbUiParser
    {
        private static readonly Regex BoundsRegex = new(@"\[(-?\d+),(-?\d+)\]\[(-?\d+),(-?\d+)\]", RegexOptions.Compiled);

        public static AdbUiSnapshot? Parse(string? xml)
        {
            if (string.IsNullOrWhiteSpace(xml))
            {
                return null;
            }

            try
            {
                var document = XDocument.Parse(xml);
                var root = document.Root;
                if (root == null)
                {
                    return null;
                }

                var nodes = new List<AdbUiNode>();
                var maxRight = 0;
                var maxBottom = 0;
                var rootNode = root.Descendants("node").FirstOrDefault();
                var rootBounds = BoundsRegex.Match(rootNode?.Attribute("bounds")?.Value ?? string.Empty);
                if (rootBounds.Success &&
                    int.TryParse(rootBounds.Groups[3].Value, out var rootRight) &&
                    int.TryParse(rootBounds.Groups[4].Value, out var rootBottom))
                {
                    maxRight = Math.Max(0, rootRight);
                    maxBottom = Math.Max(0, rootBottom);
                }

                foreach (var element in root.Descendants("node"))
                {
                    var bounds = BoundsRegex.Match(element.Attribute("bounds")?.Value ?? string.Empty);
                    if (!bounds.Success)
                    {
                        continue;
                    }

                    if (!int.TryParse(bounds.Groups[1].Value, out var left) ||
                        !int.TryParse(bounds.Groups[2].Value, out var top) ||
                        !int.TryParse(bounds.Groups[3].Value, out var right) ||
                        !int.TryParse(bounds.Groups[4].Value, out var bottom))
                    {
                        continue;
                    }
                    if (right <= left || bottom <= top)
                    {
                        continue;
                    }

                    var text = element.Attribute("text")?.Value ?? string.Empty;
                    var description = element.Attribute("content-desc")?.Value ?? string.Empty;
                    var clickable = IsTrue(element, "clickable");
                    var editable = IsTrue(element, "editable") ||
                                   (element.Attribute("class")?.Value?.Contains("EditText", StringComparison.OrdinalIgnoreCase) ?? false);
                    var scrollable = IsTrue(element, "scrollable");
                    var checkable = IsTrue(element, "checkable");
                    var checkedState = IsTrue(element, "checked");
                    var enabled = !string.Equals(element.Attribute("enabled")?.Value, "false", StringComparison.OrdinalIgnoreCase);

                    if (!clickable && !editable && !scrollable &&
                        string.IsNullOrWhiteSpace(text) && string.IsNullOrWhiteSpace(description))
                    {
                        continue;
                    }

                    if (element.Attribute("visible-to-user")?.Value == "false")
                    {
                        continue;
                    }

                    maxRight = Math.Max(maxRight, right);
                    maxBottom = Math.Max(maxBottom, bottom);

                    nodes.Add(new AdbUiNode
                    {
                        Index = nodes.Count,
                        Text = text,
                        Description = description,
                        ClassName = element.Attribute("class")?.Value ?? string.Empty,
                        ResourceId = element.Attribute("resource-id")?.Value ?? string.Empty,
                        Left = left,
                        Top = top,
                        Right = right,
                        Bottom = bottom,
                        Clickable = clickable,
                        Editable = editable,
                        Scrollable = scrollable,
                        Checkable = checkable,
                        Checked = checkedState,
                        Enabled = enabled
                    });
                }

                return new AdbUiSnapshot
                {
                    Nodes = nodes,
                    Width = maxRight,
                    Height = maxBottom
                };
            }
            catch
            {
                return null;
            }
        }

        private static bool IsTrue(XElement element, string attribute)
        {
            return string.Equals(element.Attribute(attribute)?.Value, "true", StringComparison.OrdinalIgnoreCase);
        }
    }
}
