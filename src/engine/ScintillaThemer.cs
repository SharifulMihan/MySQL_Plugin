using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace MySQLDarkTheme.Engine
{
    internal static class ScintillaThemer
    {
        private const int SCI_GETLENGTH = 2006;
        private const int SCI_MARKERSETFORE = 2041;
        private const int SCI_MARKERSETBACK = 2042;
        private const int SCI_STYLESETFORE = 2051;
        private const int SCI_STYLESETBACK = 2052;
        private const int SCI_STYLESETBOLD = 2053;
        private const int SCI_SETSELFORE = 2067;
        private const int SCI_SETSELBACK = 2068;
        private const int SCI_SETCARETFORE = 2069;
        private const int SCI_SETWHITESPACEFORE = 2084;
        private const int SCI_SETWHITESPACEBACK = 2085;
        private const int SCI_SETCARETLINEVISIBLE = 2096;
        private const int SCI_SETCARETLINEBACK = 2098;
        private const int SCI_SETFOLDMARGINCOLOUR = 2290;
        private const int SCI_SETFOLDMARGINHICOLOUR = 2291;
        private const int SCI_STYLEGETFORE = 2481;
        private const int SCI_STYLEGETBACK = 2482;
        private const int SCI_GETLEXER = 4002;
        private const int SCI_COLOURISE = 4003;

        private const int STYLE_DEFAULT = 32;
        private const int STYLE_LINENUMBER = 33;
        private const int STYLE_BRACELIGHT = 34;
        private const int STYLE_BRACEBAD = 35;
        private const int STYLE_INDENTGUIDE = 37;
        private const int STYLE_CALLTIP = 38;

        // MySQL Lexer Style IDs (from Workbench data/code_editor.xml)
        private const int SCE_MYSQL_DEFAULT = 0;
        private const int SCE_MYSQL_COMMENT = 1;
        private const int SCE_MYSQL_COMMENTLINE = 2;
        private const int SCE_MYSQL_VARIABLE = 3;
        private const int SCE_MYSQL_SYSTEMVARIABLE = 4;
        private const int SCE_MYSQL_KNOWNSYSTEMVARIABLE = 5;
        private const int SCE_MYSQL_NUMBER = 6;
        private const int SCE_MYSQL_MAJORKEYWORD = 7;
        private const int SCE_MYSQL_KEYWORD = 8;
        private const int SCE_MYSQL_DATABASEOBJECT = 9;
        private const int SCE_MYSQL_PROCEDUREKEYWORD = 10;
        private const int SCE_MYSQL_STRING = 11;
        private const int SCE_MYSQL_SQSTRING = 12;
        private const int SCE_MYSQL_DQSTRING = 13;
        private const int SCE_MYSQL_OPERATOR = 14;
        private const int SCE_MYSQL_FUNCTION = 15;
        private const int SCE_MYSQL_IDENTIFIER = 16;
        private const int SCE_MYSQL_QUOTEDIDENTIFIER = 17;
        private const int SCE_MYSQL_USER1 = 18;
        private const int SCE_MYSQL_USER2 = 19;
        private const int SCE_MYSQL_USER3 = 20;
        private const int SCE_MYSQL_HIDDENCOMMAND = 21;
        private const int SCE_MYSQL_PLACEHOLDER = 22;

        // Fold markers 25..31
        private const int SC_MARKNUM_FOLDEREND = 25;
        private const int SC_MARKNUM_FOLDEROPEN = 31;

        private static Type _cachedScintillaType;
        private static MethodInfo _cachedDirectCall;

        public static int ToBgr(Color c)
        {
            return c.R | (c.G << 8) | (c.B << 16);
        }

        internal static long SciCall(Control scControl, IntPtr hwnd, int msg, ulong wParam, long lParam)
        {
            if (scControl != null && !scControl.IsDisposed)
            {
                try
                {
                    Type t = scControl.GetType();
                    if (_cachedScintillaType != t)
                    {
                        _cachedScintillaType = t;
                        _cachedDirectCall = t.GetMethod(
                            "direct_call",
                            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    }
                    if (_cachedDirectCall != null)
                    {
                        object res = _cachedDirectCall.Invoke(scControl, new object[] { (uint)msg, wParam, lParam });
                        if (res is long)
                        {
                            return (long)res;
                        }
                        if (res != null)
                        {
                            return Convert.ToInt64(res);
                        }
                    }
                }
                catch
                {
                }
            }

            if (hwnd != IntPtr.Zero)
            {
                try
                {
                    return NativeDarkMode.SendMessage(
                        hwnd,
                        msg,
                        new IntPtr(unchecked((long)wParam)),
                        new IntPtr(lParam)).ToInt64();
                }
                catch
                {
                }
            }
            return -1;
        }

        public static int GetDefaultBackColorBgr(IntPtr hwnd)
        {
            return GetDefaultBackColorBgr(null, hwnd);
        }

        public static int GetDefaultBackColorBgr(Control scControl, IntPtr hwnd)
        {
            if (scControl == null && hwnd == IntPtr.Zero)
            {
                return -1;
            }
            try
            {
                return (int)SciCall(scControl, hwnd, SCI_STYLEGETBACK, (ulong)SCE_MYSQL_DEFAULT, 0);
            }
            catch
            {
                return -1;
            }
        }

        public static int GetDefaultForeColorBgr(IntPtr hwnd)
        {
            return GetDefaultForeColorBgr(null, hwnd);
        }

        public static int GetDefaultForeColorBgr(Control scControl, IntPtr hwnd)
        {
            if (scControl == null && hwnd == IntPtr.Zero)
            {
                return -1;
            }
            try
            {
                return (int)SciCall(scControl, hwnd, SCI_STYLEGETFORE, (ulong)SCE_MYSQL_DEFAULT, 0);
            }
            catch
            {
                return -1;
            }
        }

        public static void ApplyDark(IntPtr hwnd, ThemePalette p)
        {
            ApplyDark(null, hwnd, p);
        }

        public static void ApplyDark(Control scControl, IntPtr hwnd, ThemePalette p)
        {
            if ((scControl == null && hwnd == IntPtr.Zero) || p == null)
            {
                return;
            }

            try
            {
                if (scControl != null)
                {
                    scControl.BackColor = p.EditorBg;
                    scControl.ForeColor = p.EditorFg;
                    if (scControl.IsHandleCreated)
                    {
                        hwnd = scControl.Handle;
                    }
                }

                if (hwnd != IntPtr.Zero)
                {
                    NativeDarkMode.SetScrollbarsDark(hwnd, true);
                }

                // Base editor styles (preserve user font family & size!)
                SetStyle(scControl, hwnd, STYLE_DEFAULT, p.EditorFg, p.EditorBg, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_DEFAULT, p.EditorFg, p.EditorBg, null);

                // Gutter, line numbers, indent guides, calltips, braces
                SetStyle(scControl, hwnd, STYLE_LINENUMBER, p.EditorGutterFg, p.EditorGutterBg, null);
                SetStyle(scControl, hwnd, STYLE_INDENTGUIDE, p.EditorIndentGuide, p.EditorBg, null);
                SetStyle(scControl, hwnd, STYLE_CALLTIP, p.TextPrimary, p.BgElevated, null);
                SetStyle(scControl, hwnd, STYLE_BRACELIGHT, p.EditorBraceFg, p.EditorBraceBg, true);
                SetStyle(scControl, hwnd, STYLE_BRACEBAD, Color.FromArgb(254, 202, 202), p.EditorBraceBadBg, true);
                SetStyle(scControl, hwnd, 36, p.EditorFg, p.EditorBg, null); // STYLE_CONTROLCHAR

                // Caret, caret line, selection, whitespace, fold margin
                SciCall(scControl, hwnd, SCI_SETCARETFORE, (ulong)ToBgr(p.EditorCaret), 0);
                SciCall(scControl, hwnd, SCI_SETCARETLINEVISIBLE, 1UL, 0);
                SciCall(scControl, hwnd, SCI_SETCARETLINEBACK, (ulong)ToBgr(p.EditorCurrentLine), 0);
                SciCall(scControl, hwnd, SCI_SETSELBACK, 1UL, ToBgr(p.EditorSelection));
                SciCall(scControl, hwnd, SCI_SETSELFORE, 0UL, 0);
                SciCall(scControl, hwnd, SCI_SETWHITESPACEFORE, 1UL, ToBgr(p.EditorIndentGuide));
                SciCall(scControl, hwnd, SCI_SETWHITESPACEBACK, 1UL, ToBgr(p.EditorBg));
                SciCall(scControl, hwnd, SCI_SETFOLDMARGINCOLOUR, 1UL, ToBgr(p.EditorFoldMarginBg));
                SciCall(scControl, hwnd, SCI_SETFOLDMARGINHICOLOUR, 1UL, ToBgr(p.EditorFoldMarginHi));

                for (int m = SC_MARKNUM_FOLDEREND; m <= SC_MARKNUM_FOLDEROPEN; m++)
                {
                    SciCall(scControl, hwnd, SCI_MARKERSETFORE, (ulong)m, ToBgr(p.EditorGutterBg));
                    SciCall(scControl, hwnd, SCI_MARKERSETBACK, (ulong)m, ToBgr(p.TextMuted));
                }

                // MySQL Lexer tokens
                SetStyle(scControl, hwnd, SCE_MYSQL_COMMENT, p.Comment, p.EditorBg, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_COMMENTLINE, p.Comment, p.EditorBg, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_VARIABLE, p.Variable, p.EditorBg, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_SYSTEMVARIABLE, p.Variable, p.EditorBg, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_KNOWNSYSTEMVARIABLE, p.Variable, p.EditorBg, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_NUMBER, p.Number, p.EditorBg, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_MAJORKEYWORD, p.MajorKeyword, p.EditorBg, true);
                SetStyle(scControl, hwnd, SCE_MYSQL_KEYWORD, p.Keyword, p.EditorBg, true);
                SetStyle(scControl, hwnd, SCE_MYSQL_DATABASEOBJECT, p.Function, p.EditorBg, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_PROCEDUREKEYWORD, p.Function, p.EditorBg, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_STRING, p.StringLiteral, p.EditorBg, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_SQSTRING, p.StringLiteral, p.EditorBg, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_DQSTRING, p.StringLiteral, p.EditorBg, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_OPERATOR, p.Operator, p.EditorBg, true);
                SetStyle(scControl, hwnd, SCE_MYSQL_FUNCTION, p.Function, p.EditorBg, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_IDENTIFIER, p.Identifier, p.EditorBg, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_QUOTEDIDENTIFIER, p.QuotedIdentifier, p.EditorBg, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_USER1, p.Accent, p.EditorBg, true);
                SetStyle(scControl, hwnd, SCE_MYSQL_USER2, p.Keyword, p.EditorBg, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_USER3, p.Operator, p.EditorBg, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_HIDDENCOMMAND, p.TextSecondary, p.HiddenCommandBg, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_PLACEHOLDER, p.AccentText, p.Accent, true);
                SetStyle(scControl, hwnd, 23, p.EditorFg, p.EditorBg, null);
                SetStyle(scControl, hwnd, 24, p.EditorFg, p.EditorBg, null);

                // Hidden command sub-styles (offset +64 in LexMySQL)
                SetStyle(scControl, hwnd, 64, p.EditorFg, p.HiddenCommandBg, null);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_COMMENT, p.Comment, p.HiddenCommandBg, null);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_COMMENTLINE, p.Comment, p.HiddenCommandBg, null);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_VARIABLE, p.Variable, p.HiddenCommandBg, null);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_SYSTEMVARIABLE, p.Variable, p.HiddenCommandBg, null);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_KNOWNSYSTEMVARIABLE, p.Variable, p.HiddenCommandBg, null);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_NUMBER, p.Number, p.HiddenCommandBg, null);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_MAJORKEYWORD, p.MajorKeyword, p.HiddenCommandBg, true);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_KEYWORD, p.Keyword, p.HiddenCommandBg, true);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_DATABASEOBJECT, p.Function, p.HiddenCommandBg, null);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_PROCEDUREKEYWORD, p.Function, p.HiddenCommandBg, null);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_STRING, p.StringLiteral, p.HiddenCommandBg, null);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_SQSTRING, p.StringLiteral, p.HiddenCommandBg, null);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_DQSTRING, p.StringLiteral, p.HiddenCommandBg, null);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_OPERATOR, p.Operator, p.HiddenCommandBg, true);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_FUNCTION, p.Function, p.HiddenCommandBg, null);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_IDENTIFIER, p.Identifier, p.HiddenCommandBg, null);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_QUOTEDIDENTIFIER, p.QuotedIdentifier, p.HiddenCommandBg, null);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_USER1, p.Accent, p.HiddenCommandBg, true);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_USER2, p.Keyword, p.HiddenCommandBg, null);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_USER3, p.Operator, p.HiddenCommandBg, null);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_HIDDENCOMMAND, p.TextSecondary, p.HiddenCommandBg, null);
                SetStyle(scControl, hwnd, 64 + SCE_MYSQL_PLACEHOLDER, p.AccentText, p.Accent, true);
                SetStyle(scControl, hwnd, 87, p.EditorFg, p.HiddenCommandBg, null);

                RelexIfSupported(scControl, hwnd);

                if (scControl != null && !scControl.IsDisposed)
                {
                    scControl.Invalidate(true);
                }
                if (hwnd != IntPtr.Zero)
                {
                    NativeDarkMode.RedrawWindow(hwnd, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0100);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("ScintillaThemer.ApplyDark failed", ex);
            }
        }

        public static void ApplyLightDefaults(IntPtr hwnd)
        {
            ApplyLightDefaults(null, hwnd);
        }

        public static void ApplyLightDefaults(Control scControl, IntPtr hwnd)
        {
            if (scControl == null && hwnd == IntPtr.Zero)
            {
                return;
            }
            try
            {
                if (scControl != null && scControl.IsHandleCreated)
                {
                    hwnd = scControl.Handle;
                    scControl.BackColor = Color.White;
                    scControl.ForeColor = Color.Black;
                }
                if (hwnd != IntPtr.Zero)
                {
                    NativeDarkMode.SetScrollbarsDark(hwnd, false);
                }

                Color white = Color.White;
                Color hidden = Color.FromArgb(0xF0, 0xF0, 0xF0);
                Color gutter = Color.FromArgb(0xF0, 0xF0, 0xF0);
                Color gutterFg = Color.FromArgb(0x80, 0x80, 0x80);

                SetStyle(scControl, hwnd, STYLE_DEFAULT, Color.Black, white, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_DEFAULT, Color.FromArgb(0x28, 0x44, 0x44), white, null);
                SetStyle(scControl, hwnd, STYLE_LINENUMBER, gutterFg, gutter, null);
                SetStyle(scControl, hwnd, STYLE_INDENTGUIDE, Color.FromArgb(0xC0, 0xC0, 0xC0), white, null);
                SetStyle(scControl, hwnd, STYLE_CALLTIP, Color.Black, SystemColors.Info, null);
                SetStyle(scControl, hwnd, STYLE_BRACELIGHT, Color.Black, Color.FromArgb(0xFF, 0xEE, 0x55), null);
                SetStyle(scControl, hwnd, STYLE_BRACEBAD, Color.Black, Color.FromArgb(0xFF, 0x78, 0x55), null);
                SetStyle(scControl, hwnd, 36, Color.Black, white, null);

                SciCall(scControl, hwnd, SCI_SETCARETFORE, (ulong)ToBgr(Color.Black), 0);
                SciCall(scControl, hwnd, SCI_SETCARETLINEBACK, (ulong)ToBgr(Color.FromArgb(0xF5, 0xF7, 0xFA)), 0);
                SciCall(scControl, hwnd, SCI_SETSELBACK, 1UL, ToBgr(Color.FromArgb(0xCC, 0xE2, 0xFF)));
                SciCall(scControl, hwnd, SCI_SETWHITESPACEBACK, 1UL, ToBgr(white));
                SciCall(scControl, hwnd, SCI_SETFOLDMARGINCOLOUR, 1UL, ToBgr(gutter));
                SciCall(scControl, hwnd, SCI_SETFOLDMARGINHICOLOUR, 1UL, ToBgr(white));

                for (int m = SC_MARKNUM_FOLDEREND; m <= SC_MARKNUM_FOLDEROPEN; m++)
                {
                    SciCall(scControl, hwnd, SCI_MARKERSETFORE, (ulong)m, ToBgr(white));
                    SciCall(scControl, hwnd, SCI_MARKERSETBACK, (ulong)m, ToBgr(Color.Gray));
                }

                SetStyle(scControl, hwnd, SCE_MYSQL_COMMENT, Color.FromArgb(0x09, 0x87, 0xCB), white, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_COMMENTLINE, Color.FromArgb(0x09, 0x87, 0xCB), white, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_VARIABLE, Color.FromArgb(0x63, 0xBF, 0x8D), white, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_SYSTEMVARIABLE, Color.FromArgb(0x45, 0xAA, 0x73), white, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_KNOWNSYSTEMVARIABLE, Color.FromArgb(0x45, 0xAA, 0x73), white, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_NUMBER, Color.FromArgb(0xCC, 0x6C, 0x00), white, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_MAJORKEYWORD, Color.FromArgb(0x00, 0x7F, 0xBF), white, true);
                SetStyle(scControl, hwnd, SCE_MYSQL_KEYWORD, Color.FromArgb(0x00, 0x7F, 0xBF), white, true);
                SetStyle(scControl, hwnd, SCE_MYSQL_PROCEDUREKEYWORD, Color.FromArgb(0x7D, 0x7D, 0x63), white, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_SQSTRING, Color.FromArgb(0xDD, 0x7A, 0x00), white, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_DQSTRING, Color.FromArgb(0xDD, 0x7A, 0x00), white, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_OPERATOR, Color.Black, white, true);
                SetStyle(scControl, hwnd, SCE_MYSQL_FUNCTION, Color.FromArgb(0x7D, 0x7D, 0x63), white, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_IDENTIFIER, Color.Black, white, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_QUOTEDIDENTIFIER, Color.FromArgb(0x99, 0x3A, 0x3E), white, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_USER1, Color.FromArgb(0x00, 0x7F, 0x00), white, true);
                SetStyle(scControl, hwnd, SCE_MYSQL_HIDDENCOMMAND, Color.FromArgb(0x28, 0x44, 0x44), hidden, null);
                SetStyle(scControl, hwnd, SCE_MYSQL_PLACEHOLDER, Color.White, Color.FromArgb(0xA0, 0xA0, 0xA0), true);
                SetStyle(scControl, hwnd, 23, Color.Black, white, null);
                SetStyle(scControl, hwnd, 24, Color.Black, white, null);

                for (int s = 64; s <= 87; s++)
                {
                    SciCall(scControl, hwnd, SCI_STYLESETBACK, (ulong)s, ToBgr(hidden));
                }

                RelexIfSupported(scControl, hwnd);

                if (scControl != null && !scControl.IsDisposed)
                {
                    scControl.Invalidate(true);
                }
                if (hwnd != IntPtr.Zero)
                {
                    NativeDarkMode.RedrawWindow(hwnd, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0100);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("ScintillaThemer.ApplyLightDefaults failed", ex);
            }
        }

        private static void RelexIfSupported(Control scControl, IntPtr hwnd)
        {
            long lexer = SciCall(scControl, hwnd, SCI_GETLEXER, 0UL, 0);
            if (lexer > 1)
            {
                long len = SciCall(scControl, hwnd, SCI_GETLENGTH, 0UL, 0);
                if (len > 0)
                {
                    SciCall(scControl, hwnd, SCI_COLOURISE, 0UL, -1);
                }
            }
        }

        private static void SetStyle(Control scControl, IntPtr hwnd, int styleId, Color fore, Color back, bool? bold)
        {
            SciCall(scControl, hwnd, SCI_STYLESETFORE, (ulong)styleId, ToBgr(fore));
            SciCall(scControl, hwnd, SCI_STYLESETBACK, (ulong)styleId, ToBgr(back));
            if (bold.HasValue)
            {
                SciCall(scControl, hwnd, SCI_STYLESETBOLD, (ulong)styleId, bold.Value ? 1 : 0);
            }
        }
    }
}
