using System;
using System.Collections.Generic;
using System.IO;

namespace SS3D.Systems.Tile.MapImport.Sources
{
    /// <summary>
    /// The <c>icon</c>, <c>icon_state</c> and <c>name</c> each SS13 type declares in its codebase's DM source, so a type
    /// in a map can show its sprite and its in-game name. Reads the layout Paradise and /tg/ use: a type path at column 0, its vars one tab in. A type that
    /// declares neither inherits each from the nearest parent path that does. Read from the SS13 checkout beside the map;
    /// nothing of it is copied into the project.
    /// </summary>
    public sealed class DmTypeIcons
    {
        private readonly Dictionary<string, Declared> _declared = new(StringComparer.Ordinal);

        /// <summary>Type paths that declared an icon or an icon state.</summary>
        public int TypeCount => _declared.Count;

        /// <summary>Reads every .dm file under <paramref name="sourceRoot"/>/code.</summary>
        public static DmTypeIcons Scan(string sourceRoot)
        {
            DmTypeIcons icons = new();
            string code = Path.Combine(sourceRoot, "code");
            if (!Directory.Exists(code))
                return icons;

            foreach (string file in Directory.EnumerateFiles(code, "*.dm", SearchOption.AllDirectories))
                icons.Read(File.ReadLines(file));
            return icons;
        }

        /// <summary>The codebase a map belongs to: the nearest folder above it that holds both code/ and icons/.</summary>
        public static string FindSourceRoot(string mapPath)
        {
            if (string.IsNullOrEmpty(mapPath))
                return null;

            string folder = Path.GetDirectoryName(Path.GetFullPath(mapPath));
            while (!string.IsNullOrEmpty(folder))
            {
                if (Directory.Exists(Path.Combine(folder, "code")) && Directory.Exists(Path.Combine(folder, "icons")))
                    return folder;
                folder = Path.GetDirectoryName(folder);
            }

            return null;
        }

        /// <summary>Reads one DM file's lines. Later files override what earlier ones declared for the same type.</summary>
        public void Read(IEnumerable<string> lines)
        {
            Declared current = null;
            bool inComment = false;
            foreach (string line in lines)
            {
                if (inComment)
                {
                    inComment = line.IndexOf("*/", StringComparison.Ordinal) < 0;
                    continue;
                }

                if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal) || line[0] == '#')
                    continue;

                if (line.StartsWith("/*", StringComparison.Ordinal))
                {
                    inComment = line.IndexOf("*/", 2, StringComparison.Ordinal) < 0;
                    current = null;
                    continue;
                }

                if (line[0] == '/')
                {
                    current = TypeAt(line);
                    continue;
                }

                // Anything else at column 0 (a global proc, a macro call) ends the type's block.
                if (!char.IsWhiteSpace(line[0]))
                {
                    current = null;
                    continue;
                }

                if (current != null && IsOneLevelIn(line))
                    ReadVar(line.Trim(), current);
            }
        }

        /// <summary>The icon file (relative to the codebase, such as icons/obj/doors/airlocks/station/public.dmi) and state.</summary>
        /// <returns>False when nothing on the path up declares an icon.</returns>
        public bool TryResolve(string path, out string icon, out string iconState)
        {
            icon = null;
            iconState = null;
            for (string type = path ?? string.Empty; type.Length > 0; type = Parent(type))
            {
                if (!_declared.TryGetValue(type, out Declared declared))
                    continue;

                icon ??= declared.Icon;
                iconState ??= declared.IconState;
                if (icon != null && iconState != null)
                    break;
            }

            iconState ??= string.Empty;
            return !string.IsNullOrEmpty(icon);
        }

        /// <summary>The in-game name, such as "emergency closet", from the nearest path up that declares one.</summary>
        /// <returns>Empty when none does.</returns>
        public string NameOf(string path)
        {
            for (string type = path ?? string.Empty; type.Length > 0; type = Parent(type))
            {
                if (_declared.TryGetValue(type, out Declared declared) && declared.Name != null)
                    return declared.Name;
            }

            return string.Empty;
        }

        private static string Parent(string path)
        {
            int slash = path.LastIndexOf('/');
            return slash <= 0 ? string.Empty : path.Substring(0, slash);
        }

        // A type definition line; null for a proc, verb or var defined by path.
        private Declared TypeAt(string line)
        {
            int end = 0;
            while (end < line.Length && !char.IsWhiteSpace(line[end]) && line[end] != '(' && line[end] != '{' && line[end] != '=')
                end++;

            if (end < line.Length && line[end] == '(')
                return null;

            string path = line.Substring(0, end).TrimEnd('/');
            if (path.Length == 0 || IsMember(path))
                return null;

            if (!_declared.TryGetValue(path, out Declared declared))
            {
                declared = new Declared();
                _declared[path] = declared;
            }

            return declared;
        }

        private static bool IsMember(string path) =>
            path.Contains("/proc/") || path.Contains("/verb/") || path.Contains("/var/") ||
            path.EndsWith("/proc", StringComparison.Ordinal) || path.EndsWith("/verb", StringComparison.Ordinal);

        // A var of the type itself, not a line inside a proc or a list spread over lines.
        private static bool IsOneLevelIn(string line) =>
            (line[0] == '\t' && (line.Length == 1 || line[1] != '\t')) ||
            (line.StartsWith("    ", StringComparison.Ordinal) && !line.StartsWith("     ", StringComparison.Ordinal));

        private static void ReadVar(string text, Declared declared)
        {
            if (TryValue(text, "icon_state", out string state))
            {
                if (TryLiteral(state, '"', out string literal))
                    declared.IconState = literal;
            }
            else if (TryValue(text, "icon", out string icon) && TryLiteral(icon, '\'', out string literal))
            {
                declared.Icon = literal;
            }
            else if (TryValue(text, "name", out string name) && TryLiteral(name, '"', out string named))
            {
                declared.Name = named.Replace("\\improper ", string.Empty).Replace("\\proper ", string.Empty).Trim();
            }
        }

        private static bool TryValue(string text, string name, out string value)
        {
            value = null;
            if (!text.StartsWith(name, StringComparison.Ordinal))
                return false;

            int at = name.Length;
            while (at < text.Length && text[at] == ' ')
                at++;
            if (at >= text.Length || text[at] != '=' || (at + 1 < text.Length && text[at + 1] == '='))
                return false;

            value = text.Substring(at + 1).Trim();
            return true;
        }

        // A quoted literal, or null (no icon). A macro or an expression is left alone.
        private static bool TryLiteral(string value, char quote, out string literal)
        {
            literal = null;
            if (value.StartsWith("null", StringComparison.Ordinal))
            {
                literal = string.Empty;
                return true;
            }

            if (value.Length < 2 || value[0] != quote)
                return false;

            int close = value.IndexOf(quote, 1);
            if (close < 0)
                return false;

            literal = value.Substring(1, close - 1);
            return true;
        }

        private sealed class Declared
        {
            public string Icon;

            public string IconState;

            public string Name;
        }
    }
}
