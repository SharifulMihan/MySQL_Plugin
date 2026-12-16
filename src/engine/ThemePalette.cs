using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace MySQLDarkTheme.Engine
{
    internal sealed class ThemeConfig
    {
        public bool enabled { get; set; }
        public string activeTheme { get; set; }
        public bool boostToolbarIcons { get; set; }
        public bool darkTitleBar { get; set; }
        public bool autoUppercaseSql { get; set; }

        public ThemeConfig()
        {
            enabled = true;
            activeTheme = "obsidian";
            boostToolbarIcons = true;
            darkTitleBar = true;
            autoUppercaseSql = true;
        }
    }

    internal sealed class ThemePalette
    {
        public string Id;
        public string Name;
        public string Author;
        public string Description;

        // Core surfaces
        public Color BgBase;
        public Color BgSurface;
        public Color BgElevated;
        public Color BgHover;
        public Color BgSelected;
        public Color BgInput;
        public Color Border;
        public Color BorderFocused;

        // Text & accents
        public Color TextPrimary;
        public Color TextSecondary;
        public Color TextMuted;
        public Color Accent;
        public Color AccentText;

        // Tabs
        public Color TabBarBg;
        public Color TabActiveBg;
        public Color TabActiveText;
        public Color TabInactiveBg;
        public Color TabInactiveText;
        public Color TabBottomActiveBg;

        // Grid
        public Color GridBg;
        public Color GridAltRowBg;
        public Color GridHeaderBg;
        public Color GridHeaderText;
        public Color GridLine;
        public Color GridSelectionBg;
        public Color GridSelectionText;

        // Scintilla editor
        public Color EditorBg;
        public Color EditorFg;
        public Color EditorGutterBg;
        public Color EditorGutterFg;
        public Color EditorCaret;
        public Color EditorCurrentLine;
        public Color EditorSelection;
        public Color EditorIndentGuide;
        public Color EditorBraceBg;
        public Color EditorBraceFg;
        public Color EditorBraceBadBg;
        public Color EditorFoldMarginBg;
        public Color EditorFoldMarginHi;

        // SQL syntax
        public Color Keyword;
        public Color MajorKeyword;
        public Color Function;
        public Color StringLiteral;
        public Color Number;
        public Color Comment;
        public Color Operator;
        public Color Variable;
        public Color Identifier;
        public Color QuotedIdentifier;
        public Color HiddenCommandBg;

        public string ToHtmlHex(Color c)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }

        public static ThemePalette CreateFallbackObsidian()
        {
            ThemePalette p = new ThemePalette();
            p.Id = "obsidian";
            p.Name = "Obsidian Clean";
            p.Author = "MySQLDarkTheme";
            p.Description = "Neutral dark charcoal surfaces with crisp typography and soft blue accents.";

            p.BgBase = ParseHex("#16181D", Color.FromArgb(22, 24, 29));
            p.BgSurface = ParseHex("#1C1F26", Color.FromArgb(28, 31, 38));
            p.BgElevated = ParseHex("#232731", Color.FromArgb(35, 39, 49));
            p.BgHover = ParseHex("#2C313E", Color.FromArgb(44, 49, 62));
            p.BgSelected = ParseHex("#264F78", Color.FromArgb(38, 79, 120));
            p.BgInput = ParseHex("#13151A", Color.FromArgb(19, 21, 26));
            p.Border = ParseHex("#2D323E", Color.FromArgb(45, 50, 62));
            p.BorderFocused = ParseHex("#4C8DFF", Color.FromArgb(76, 141, 255));

            p.TextPrimary = ParseHex("#E6EAF0", Color.FromArgb(230, 234, 240));
            p.TextSecondary = ParseHex("#B0B9C8", Color.FromArgb(176, 185, 200));
            p.TextMuted = ParseHex("#8892A4", Color.FromArgb(136, 146, 164));
            p.Accent = ParseHex("#4C8DFF", Color.FromArgb(76, 141, 255));
            p.AccentText = Color.White;

            p.TabBarBg = ParseHex("#14161B", p.BgBase);
            p.TabActiveBg = ParseHex("#1E222B", p.BgSurface);
            p.TabActiveText = ParseHex("#F3F6FA", p.TextPrimary);
            p.TabInactiveBg = ParseHex("#16181D", p.BgBase);
            p.TabInactiveText = ParseHex("#ABB5C6", p.TextSecondary);
            p.TabBottomActiveBg = ParseHex("#252A36", p.BgElevated);

            p.GridBg = ParseHex("#191C22", p.BgSurface);
            p.GridAltRowBg = ParseHex("#1E222A", p.BgElevated);
            p.GridHeaderBg = ParseHex("#232731", p.BgElevated);
            p.GridHeaderText = ParseHex("#D1D8E3", p.TextPrimary);
            p.GridLine = ParseHex("#2A2F3B", p.Border);
            p.GridSelectionBg = ParseHex("#264F78", p.BgSelected);
            p.GridSelectionText = Color.White;

            p.EditorBg = ParseHex("#181B21", p.BgBase);
            p.EditorFg = ParseHex("#E2E8F0", p.TextPrimary);
            p.EditorGutterBg = ParseHex("#14171C", p.BgBase);
            p.EditorGutterFg = ParseHex("#5C6678", p.TextMuted);
            p.EditorCaret = ParseHex("#60A5FA", p.Accent);
            p.EditorCurrentLine = ParseHex("#202530", p.BgElevated);
            p.EditorSelection = ParseHex("#264F78", p.BgSelected);
            p.EditorIndentGuide = ParseHex("#2A303C", p.Border);
            p.EditorBraceBg = ParseHex("#334155", p.BgHover);
            p.EditorBraceFg = ParseHex("#93C5FD", p.Accent);
            p.EditorBraceBadBg = ParseHex("#5C2329", Color.DarkRed);
            p.EditorFoldMarginBg = ParseHex("#16191F", p.BgBase);
            p.EditorFoldMarginHi = ParseHex("#1C2028", p.BgSurface);

            p.Keyword = ParseHex("#60A5FA", Color.DeepSkyBlue);
            p.MajorKeyword = ParseHex("#60A5FA", Color.DeepSkyBlue);
            p.Function = ParseHex("#C084FC", Color.MediumPurple);
            p.StringLiteral = ParseHex("#86EFAC", Color.LightGreen);
            p.Number = ParseHex("#FDBA74", Color.SandyBrown);
            p.Comment = ParseHex("#6B788E", Color.SlateGray);
            p.Operator = ParseHex("#94A3B8", Color.LightSlateGray);
            p.Variable = ParseHex("#5EEAD4", Color.Aquamarine);
            p.Identifier = ParseHex("#E2E8F0", p.TextPrimary);
            p.QuotedIdentifier = ParseHex("#FCA5A5", Color.Salmon);
            p.HiddenCommandBg = ParseHex("#242936", p.BgElevated);
            return p;
        }

        public static Color ParseHex(string hex, Color fallback)
        {
            if (string.IsNullOrEmpty(hex))
            {
                return fallback;
            }
            string s = hex.Trim();
            if (s.StartsWith("#"))
            {
                s = s.Substring(1);
            }
            if (s.Length == 6)
            {
                int r, g, b;
                if (int.TryParse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r) &&
                    int.TryParse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g) &&
                    int.TryParse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b))
                {
                    return Color.FromArgb(r, g, b);
                }
            }
            else if (s.Length == 8)
            {
                int a, r, g, b;
                if (int.TryParse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out a) &&
                    int.TryParse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r) &&
                    int.TryParse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g) &&
                    int.TryParse(s.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b))
                {
                    return Color.FromArgb(a, r, g, b);
                }
            }
            return fallback;
        }
    }

    internal static class ThemeRepository
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        public static string GetDefaultBaseDir()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "MySQL", "Workbench", "mysqldarktheme");
        }

        public static string GetThemesDir(string baseDir)
        {
            return Path.Combine(baseDir, "themes");
        }

        public static string GetConfigPath(string baseDir)
        {
            return Path.Combine(baseDir, "config.json");
        }

        public static ThemeConfig LoadConfig(string baseDir)
        {
            string path = GetConfigPath(baseDir);
            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    Dictionary<string, object> raw = Serializer.DeserializeObject(json) as Dictionary<string, object>;
                    ThemeConfig cfg = Serializer.Deserialize<ThemeConfig>(json);
                    if (cfg != null)
                    {
                        if (string.IsNullOrEmpty(cfg.activeTheme))
                        {
                            cfg.activeTheme = "obsidian";
                        }
                        if (raw != null && !raw.ContainsKey("autoUppercaseSql"))
                        {
                            cfg.autoUppercaseSql = true;
                        }
                        return cfg;
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to load config.json", ex);
            }
            ThemeConfig def = new ThemeConfig();
            SaveConfig(baseDir, def);
            return def;
        }

        public static void SaveConfig(string baseDir, ThemeConfig cfg)
        {
            try
            {
                if (!Directory.Exists(baseDir))
                {
                    Directory.CreateDirectory(baseDir);
                }
                string path = GetConfigPath(baseDir);
                string json = Serializer.Serialize(cfg);
                File.WriteAllText(path, FormatJson(json), Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to save config.json", ex);
            }
        }

        public static List<ThemePalette> LoadAllThemes(string baseDir)
        {
            List<ThemePalette> list = new List<ThemePalette>();
            string themesDir = GetThemesDir(baseDir);
            try
            {
                if (Directory.Exists(themesDir))
                {
                    string[] files = Directory.GetFiles(themesDir, "*.json");
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                    foreach (string file in files)
                    {
                        ThemePalette p = LoadThemeFromFile(file);
                        if (p != null)
                        {
                            list.Add(p);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Failed enumerating themes directory", ex);
            }

            if (list.Count == 0)
            {
                list.Add(ThemePalette.CreateFallbackObsidian());
            }
            return list;
        }

        private static ThemePalette LoadThemeFromFile(string filePath)
        {
            try
            {
                string json = File.ReadAllText(filePath, Encoding.UTF8);
                Dictionary<string, object> root = Serializer.DeserializeObject(json) as Dictionary<string, object>;
                if (root == null)
                {
                    return null;
                }

                ThemePalette p = ThemePalette.CreateFallbackObsidian();
                string fileId = Path.GetFileNameWithoutExtension(filePath);
                p.Id = GetString(root, "id", fileId);
                p.Name = GetString(root, "name", p.Id);
                p.Author = GetString(root, "author", "Custom");
                p.Description = GetString(root, "description", "");

                Dictionary<string, object> c = null;
                object colorsObj;
                if (root.TryGetValue("colors", out colorsObj))
                {
                    c = colorsObj as Dictionary<string, object>;
                }
                if (c != null)
                {
                    p.BgBase = GetColor(c, "bgBase", p.BgBase);
                    p.BgSurface = GetColor(c, "bgSurface", p.BgSurface);
                    p.BgElevated = GetColor(c, "bgElevated", p.BgElevated);
                    p.BgHover = GetColor(c, "bgHover", p.BgHover);
                    p.BgSelected = GetColor(c, "bgSelected", p.BgSelected);
                    p.BgInput = GetColor(c, "bgInput", p.BgInput);
                    p.Border = GetColor(c, "border", p.Border);
                    p.BorderFocused = GetColor(c, "borderFocused", p.BorderFocused);

                    p.TextPrimary = GetColor(c, "textPrimary", p.TextPrimary);
                    p.TextSecondary = GetColor(c, "textSecondary", p.TextSecondary);
                    p.TextMuted = GetColor(c, "textMuted", p.TextMuted);
                    p.Accent = GetColor(c, "accent", p.Accent);
                    p.AccentText = GetColor(c, "accentText", p.AccentText);

                    p.TabBarBg = GetColor(c, "tabBarBg", p.TabBarBg);
                    p.TabActiveBg = GetColor(c, "tabActiveBg", p.TabActiveBg);
                    p.TabActiveText = GetColor(c, "tabActiveText", p.TabActiveText);
                    p.TabInactiveBg = GetColor(c, "tabInactiveBg", p.TabInactiveBg);
                    p.TabInactiveText = GetColor(c, "tabInactiveText", p.TabInactiveText);
                    p.TabBottomActiveBg = GetColor(c, "tabBottomActiveBg", p.TabBottomActiveBg);

                    p.GridBg = GetColor(c, "gridBg", p.GridBg);
                    p.GridAltRowBg = GetColor(c, "gridAltRowBg", p.GridAltRowBg);
                    p.GridHeaderBg = GetColor(c, "gridHeaderBg", p.GridHeaderBg);
                    p.GridHeaderText = GetColor(c, "gridHeaderText", p.GridHeaderText);
                    p.GridLine = GetColor(c, "gridLine", p.GridLine);
                    p.GridSelectionBg = GetColor(c, "gridSelectionBg", p.GridSelectionBg);
                    p.GridSelectionText = GetColor(c, "gridSelectionText", p.GridSelectionText);

                    p.EditorBg = GetColor(c, "editorBg", p.EditorBg);
                    p.EditorFg = GetColor(c, "editorFg", p.EditorFg);
                    p.EditorGutterBg = GetColor(c, "editorGutterBg", p.EditorGutterBg);
                    p.EditorGutterFg = GetColor(c, "editorGutterFg", p.EditorGutterFg);
                    p.EditorCaret = GetColor(c, "editorCaret", p.EditorCaret);
                    p.EditorCurrentLine = GetColor(c, "editorCurrentLine", p.EditorCurrentLine);
                    p.EditorSelection = GetColor(c, "editorSelection", p.EditorSelection);
                    p.EditorIndentGuide = GetColor(c, "editorIndentGuide", p.EditorIndentGuide);
                    p.EditorBraceBg = GetColor(c, "editorBraceBg", p.EditorBraceBg);
                    p.EditorBraceFg = GetColor(c, "editorBraceFg", p.EditorBraceFg);
                    p.EditorBraceBadBg = GetColor(c, "editorBraceBadBg", p.EditorBraceBadBg);
                    p.EditorFoldMarginBg = GetColor(c, "editorFoldMarginBg", p.EditorFoldMarginBg);
                    p.EditorFoldMarginHi = GetColor(c, "editorFoldMarginHi", p.EditorFoldMarginHi);

                    p.Keyword = GetColor(c, "keyword", p.Keyword);
                    p.MajorKeyword = GetColor(c, "majorKeyword", p.MajorKeyword);
                    p.Function = GetColor(c, "function", p.Function);
                    p.StringLiteral = GetColor(c, "string", p.StringLiteral);
                    p.Number = GetColor(c, "number", p.Number);
                    p.Comment = GetColor(c, "comment", p.Comment);
                    p.Operator = GetColor(c, "operator", p.Operator);
                    p.Variable = GetColor(c, "variable", p.Variable);
                    p.Identifier = GetColor(c, "identifier", p.Identifier);
                    p.QuotedIdentifier = GetColor(c, "quotedIdentifier", p.QuotedIdentifier);
                    p.HiddenCommandBg = GetColor(c, "hiddenCommandBg", p.HiddenCommandBg);
                }

                return p;
            }
            catch (Exception ex)
            {
                Logger.Error("Failed parsing theme file: " + filePath, ex);
                return null;
            }
        }

        private static string GetString(Dictionary<string, object> dict, string key, string fallback)
        {
            object val;
            if (dict.TryGetValue(key, out val) && val != null)
            {
                string s = val.ToString();
                if (!string.IsNullOrEmpty(s))
                {
                    return s;
                }
            }
            return fallback;
        }

        private static Color GetColor(Dictionary<string, object> dict, string key, Color fallback)
        {
            object val;
            if (dict.TryGetValue(key, out val) && val != null)
            {
                return ThemePalette.ParseHex(val.ToString(), fallback);
            }
            return fallback;
        }

        private static string FormatJson(string raw)
        {
            // Minimal pretty-printer for config.json
            StringBuilder sb = new StringBuilder();
            bool inQuotes = false;
            int indent = 0;
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (ch == '"' && (i == 0 || raw[i - 1] != '\\'))
                {
                    inQuotes = !inQuotes;
                    sb.Append(ch);
                }
                else if (!inQuotes)
                {
                    if (ch == '{')
                    {
                        sb.Append("{\r\n");
                        indent++;
                        sb.Append(' ', indent * 2);
                    }
                    else if (ch == '}')
                    {
                        sb.Append("\r\n");
                        indent = Math.Max(0, indent - 1);
                        sb.Append(' ', indent * 2);
                        sb.Append('}');
                    }
                    else if (ch == ',')
                    {
                        sb.Append(",\r\n");
                        sb.Append(' ', indent * 2);
                    }
                    else if (ch == ':')
                    {
                        sb.Append(": ");
                    }
                    else if (!char.IsWhiteSpace(ch))
                    {
                        sb.Append(ch);
                    }
                }
                else
                {
                    sb.Append(ch);
                }
            }
            return sb.ToString() + "\r\n";
        }
    }
}
