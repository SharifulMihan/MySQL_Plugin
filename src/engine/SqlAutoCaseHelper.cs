using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace MySQLDarkTheme.Engine
{
    internal sealed class ScintillaAutoCaseHook : NativeWindow
    {
        private const int WM_CHAR = 0x0102;

        private const int SCI_GETLENGTH = 2006;
        private const int SCI_GETCHARAT = 2007;
        private const int SCI_GETCURRENTPOS = 2008;
        private const int SCI_GETANCHOR = 2009;
        private const int SCI_GETSTYLEAT = 2010;
        private const int SCI_GETENDSTYLED = 2028;
        private const int SCI_BEGINUNDOACTION = 2078;
        private const int SCI_ENDUNDOACTION = 2079;
        private const int SCI_SETSEL = 2160;
        private const int SCI_LINEFROMPOSITION = 2166;
        private const int SCI_POSITIONFROMLINE = 2167;
        private const int SCI_SETTARGETSTART = 2190;
        private const int SCI_SETTARGETEND = 2192;
        private const int SCI_REPLACETARGET = 2194;
        private const int SCI_COLOURISE = 4003;

        private static readonly ConditionalWeakTable<Control, ScintillaAutoCaseHook> Hooks =
            new ConditionalWeakTable<Control, ScintillaAutoCaseHook>();

        private static readonly HashSet<string> Keywords = BuildKeywordSet();
        private static bool _enabled = true;

        private readonly Control _control;
        private bool _inReplace;

        public static void SetEnabled(bool enabled)
        {
            _enabled = enabled;
        }

        public static void Attach(Control scControl)
        {
            if (scControl == null || scControl.IsDisposed) return;
            ScintillaAutoCaseHook existing;
            if (Hooks.TryGetValue(scControl, out existing))
            {
                if (scControl.IsHandleCreated && existing.Handle != scControl.Handle)
                {
                    existing.AssignHandle(scControl.Handle);
                }
                return;
            }
            try
            {
                ScintillaAutoCaseHook hook = new ScintillaAutoCaseHook(scControl);
                Hooks.Add(scControl, hook);
            }
            catch (Exception ex)
            {
                Logger.Error("ScintillaAutoCaseHook.Attach failed", ex);
            }
        }

        private ScintillaAutoCaseHook(Control control)
        {
            _control = control;
            _control.HandleCreated += OnHandleCreated;
            _control.HandleDestroyed += OnHandleDestroyed;
            if (_control.IsHandleCreated)
            {
                AssignHandle(_control.Handle);
            }
        }

        private void OnHandleCreated(object sender, EventArgs e)
        {
            if (!_control.IsDisposed && _control.IsHandleCreated)
            {
                AssignHandle(_control.Handle);
            }
        }

        private void OnHandleDestroyed(object sender, EventArgs e)
        {
            ReleaseHandle();
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);

            if (m.Msg == WM_CHAR && _enabled && !_inReplace && !_control.IsDisposed)
            {
                int code = m.WParam.ToInt32();
                if (code > 0 && code <= 127)
                {
                    char ch = (char)code;
                    if (IsDelimiter(ch))
                    {
                        TryUppercaseWordBeforeCaret();
                    }
                }
            }
        }

        private void TryUppercaseWordBeforeCaret()
        {
            _inReplace = true;
            try
            {
                IntPtr hwnd = _control.IsHandleCreated ? _control.Handle : Handle;
                long caretPos = ScintillaThemer.SciCall(_control, hwnd, SCI_GETCURRENTPOS, 0UL, 0);
                if (caretPos <= 1) return;

                long pos = caretPos - 1;
                // Skip back over CR/LF/delimiter just typed
                while (pos > 0)
                {
                    int b = GetByteAt(_control, hwnd, pos);
                    if (b == '\r' || b == '\n' || IsDelimiter((char)b))
                    {
                        pos--;
                    }
                    else
                    {
                        break;
                    }
                }

                long wordEnd = pos + 1;
                long wordStart = wordEnd;
                while (wordStart > 0 && IsWordByte(GetByteAt(_control, hwnd, wordStart - 1)))
                {
                    wordStart--;
                }

                if (wordEnd <= wordStart || (wordEnd - wordStart) > 40) return;

                // Ensure word doesn't start with a digit (e.g. 123abc)
                int firstByte = GetByteAt(_control, hwnd, wordStart);
                if (!IsAsciiLetter(firstByte)) return;

                if (IsExcludedPrefix(_control, hwnd, wordStart)) return;

                string word = ReadAsciiWord(_control, hwnd, wordStart, wordEnd);
                bool isBy = string.Equals(word, "BY", StringComparison.OrdinalIgnoreCase);
                bool isKeyword = HasLowercaseAscii(word) && Keywords.Contains(word);
                if (!isKeyword && !isBy) return;

                // Always colourise from a line boundary <= endStyled so LexMySQL
                // never receives a mid-token initStyle (which causes style bleed).
                ColouriseSafely(_control, hwnd, wordStart, caretPos);

                int style = (int)(ScintillaThemer.SciCall(_control, hwnd, SCI_GETSTYLEAT, (ulong)wordStart, 0) & 0xFF);
                if (IsNonCodeStyle(style)) return;

                long earliestModified = -1;
                if (isKeyword)
                {
                    ReplaceRangeAscii(_control, hwnd, wordStart, wordEnd, word.ToUpperInvariant());
                    earliestModified = wordStart;
                }

                // Handle "order by" -> "ORDER BY" without touching standalone column/table named "order"
                if (isBy)
                {
                    long orderModified = TryUppercasePrecedingOrder(_control, hwnd, wordStart);
                    if (orderModified >= 0 && (earliestModified < 0 || orderModified < earliestModified))
                    {
                        earliestModified = orderModified;
                    }
                }

                if (earliestModified >= 0)
                {
                    ColouriseSafely(_control, hwnd, earliestModified, caretPos);
                    ScintillaThemer.SciCall(_control, hwnd, SCI_SETSEL, (ulong)caretPos, caretPos);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("TryUppercaseWordBeforeCaret failed", ex);
            }
            finally
            {
                _inReplace = false;
            }
        }

        private static long TryUppercasePrecedingOrder(Control sc, IntPtr hwnd, long byStart)
        {
            long p = byStart - 1;
            while (p >= 0)
            {
                int b = GetByteAt(sc, hwnd, p);
                if (b == ' ' || b == '\t' || b == '\r' || b == '\n')
                {
                    p--;
                }
                else
                {
                    break;
                }
            }
            if (p < 4) return -1;
            long orderEnd = p + 1;
            long orderStart = orderEnd;
            while (orderStart > 0 && IsWordByte(GetByteAt(sc, hwnd, orderStart - 1)))
            {
                orderStart--;
            }
            if ((orderEnd - orderStart) != 5) return -1;
            if (IsExcludedPrefix(sc, hwnd, orderStart)) return -1;
            int style = (int)(ScintillaThemer.SciCall(sc, hwnd, SCI_GETSTYLEAT, (ulong)orderStart, 0) & 0xFF);
            if (IsNonCodeStyle(style)) return -1;

            string prev = ReadAsciiWord(sc, hwnd, orderStart, orderEnd);
            if (string.Equals(prev, "order", StringComparison.OrdinalIgnoreCase) && HasLowercaseAscii(prev))
            {
                ReplaceRangeAscii(sc, hwnd, orderStart, orderEnd, "ORDER");
                return orderStart;
            }
            return -1;
        }

        private static void ColouriseSafely(Control sc, IntPtr hwnd, long minPos, long targetEnd)
        {
            long endStyled = ScintillaThemer.SciCall(sc, hwnd, SCI_GETENDSTYLED, 0UL, 0);
            long safePos = minPos;
            if (endStyled >= 0 && endStyled < safePos)
            {
                safePos = endStyled;
            }
            if (safePos < 0) safePos = 0;

            long line = ScintillaThemer.SciCall(sc, hwnd, SCI_LINEFROMPOSITION, (ulong)safePos, 0);
            if (line < 0) line = 0;
            long lineStart = ScintillaThemer.SciCall(sc, hwnd, SCI_POSITIONFROMLINE, (ulong)line, 0);
            if (lineStart < 0) lineStart = 0;

            if (targetEnd < lineStart) targetEnd = lineStart;
            ScintillaThemer.SciCall(sc, hwnd, SCI_COLOURISE, (ulong)lineStart, targetEnd);
        }

        public static int FormatDocumentKeywords(Control sc, IntPtr hwnd)
        {
            if (sc == null && hwnd == IntPtr.Zero) return 0;
            try
            {
                if (sc != null && sc.IsHandleCreated) hwnd = sc.Handle;
                long len = ScintillaThemer.SciCall(sc, hwnd, SCI_GETLENGTH, 0UL, 0);
                if (len <= 0) return 0;

                long anchor = ScintillaThemer.SciCall(sc, hwnd, SCI_GETANCHOR, 0UL, 0);
                long caret = ScintillaThemer.SciCall(sc, hwnd, SCI_GETCURRENTPOS, 0UL, 0);

                ScintillaThemer.SciCall(sc, hwnd, SCI_COLOURISE, 0UL, len);

                int changed = 0;
                bool undoStarted = false;
                long i = 0;
                while (i < len)
                {
                    int b = GetByteAt(sc, hwnd, i);
                    if (!IsWordByte(b))
                    {
                        i++;
                        continue;
                    }
                    long start = i;
                    while (i < len && IsWordByte(GetByteAt(sc, hwnd, i)))
                    {
                        i++;
                    }
                    long end = i;
                    if (!IsAsciiLetter(GetByteAt(sc, hwnd, start))) continue;
                    if ((end - start) > 40) continue;
                    if (IsExcludedPrefix(sc, hwnd, start)) continue;

                    int style = (int)(ScintillaThemer.SciCall(sc, hwnd, SCI_GETSTYLEAT, (ulong)start, 0) & 0xFF);
                    if (IsNonCodeStyle(style)) continue;

                    string word = ReadAsciiWord(sc, hwnd, start, end);
                    if (!HasLowercaseAscii(word)) continue;

                    bool shouldUpper = Keywords.Contains(word);
                    if (!shouldUpper && string.Equals(word, "order", StringComparison.OrdinalIgnoreCase))
                    {
                        // Look ahead for "BY"
                        long k = end;
                        while (k < len)
                        {
                            int wb = GetByteAt(sc, hwnd, k);
                            if (wb == ' ' || wb == '\t' || wb == '\r' || wb == '\n') k++;
                            else break;
                        }
                        if (k + 2 <= len &&
                            (GetByteAt(sc, hwnd, k) == 'b' || GetByteAt(sc, hwnd, k) == 'B') &&
                            (GetByteAt(sc, hwnd, k + 1) == 'y' || GetByteAt(sc, hwnd, k + 1) == 'Y') &&
                            (k + 2 == len || !IsWordByte(GetByteAt(sc, hwnd, k + 2))))
                        {
                            shouldUpper = true;
                        }
                    }

                    if (shouldUpper)
                    {
                        if (!undoStarted)
                        {
                            ScintillaThemer.SciCall(sc, hwnd, SCI_BEGINUNDOACTION, 0UL, 0);
                            undoStarted = true;
                        }
                        ReplaceRangeAscii(sc, hwnd, start, end, word.ToUpperInvariant());
                        changed++;
                    }
                }

                if (undoStarted)
                {
                    ScintillaThemer.SciCall(sc, hwnd, SCI_ENDUNDOACTION, 0UL, 0);
                    ScintillaThemer.SciCall(sc, hwnd, SCI_COLOURISE, 0UL, -1);
                    ScintillaThemer.SciCall(sc, hwnd, SCI_SETSEL, (ulong)anchor, caret);
                }
                return changed;
            }
            catch (Exception ex)
            {
                Logger.Error("FormatDocumentKeywords failed", ex);
                return 0;
            }
        }

        private static bool IsDelimiter(char ch)
        {
            return ch == ' ' || ch == '\t' || ch == '\r' || ch == '\n' ||
                   ch == '(' || ch == ')' || ch == ',' || ch == ';';
        }

        private static bool IsWordByte(int b)
        {
            return (b >= 'a' && b <= 'z') ||
                   (b >= 'A' && b <= 'Z') ||
                   (b >= '0' && b <= '9') ||
                   b == '_';
        }

        private static bool IsAsciiLetter(int b)
        {
            return (b >= 'a' && b <= 'z') || (b >= 'A' && b <= 'Z');
        }

        private static bool IsExcludedPrefix(Control sc, IntPtr hwnd, long wordStart)
        {
            if (wordStart <= 0) return false;
            int prev = GetByteAt(sc, hwnd, wordStart - 1);
            return prev == '.' || prev == '`' || prev == '\'' || prev == '"' || prev == '@' || prev == '$';
        }

        private static bool IsNonCodeStyle(int style)
        {
            // Base & hidden-command (+64) styles for comments, strings, quoted identifiers, variables
            return style == 1 || style == 2 || style == 65 || style == 66 ||
                   style == 3 || style == 4 || style == 5 || style == 67 || style == 68 || style == 69 ||
                   style == 11 || style == 12 || style == 13 || style == 75 || style == 76 || style == 77 ||
                   style == 17 || style == 81;
        }

        private static int GetByteAt(Control sc, IntPtr hwnd, long pos)
        {
            return (int)(ScintillaThemer.SciCall(sc, hwnd, SCI_GETCHARAT, (ulong)pos, 0) & 0xFF);
        }

        private static string ReadAsciiWord(Control sc, IntPtr hwnd, long start, long end)
        {
            int len = (int)(end - start);
            char[] chars = new char[len];
            for (int i = 0; i < len; i++)
            {
                chars[i] = (char)GetByteAt(sc, hwnd, start + i);
            }
            return new string(chars);
        }

        private static bool HasLowercaseAscii(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] >= 'a' && s[i] <= 'z') return true;
            }
            return false;
        }

        private static void ReplaceRangeAscii(Control sc, IntPtr hwnd, long start, long end, string upper)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(upper);
            IntPtr buf = Marshal.AllocHGlobal(bytes.Length + 1);
            try
            {
                Marshal.Copy(bytes, 0, buf, bytes.Length);
                Marshal.WriteByte(buf, bytes.Length, 0);
                ScintillaThemer.SciCall(sc, hwnd, SCI_SETTARGETSTART, (ulong)start, 0);
                ScintillaThemer.SciCall(sc, hwnd, SCI_SETTARGETEND, (ulong)end, 0);
                ScintillaThemer.SciCall(sc, hwnd, SCI_REPLACETARGET, (ulong)bytes.Length, buf.ToInt64());
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }

        private static HashSet<string> BuildKeywordSet()
        {
            // Curated built-in SQL commands, clauses, operators & core SQL types.
            // Common column/table names (mode, city, name, status, type, value, date, time, data, user, etc.)
            // are intentionally omitted so normal identifiers are never modified.
            string[] words = new string[]
            {
                // Statements & DDL / DML / DCL / TCL
                "SELECT", "INSERT", "INTO", "VALUES", "UPDATE", "SET", "DELETE", "FROM", "WHERE",
                "CREATE", "ALTER", "DROP", "TRUNCATE", "RENAME", "REPLACE", "SHOW", "DESCRIBE", "DESC",
                "EXPLAIN", "USE", "CALL", "DO", "GRANT", "REVOKE", "COMMIT", "ROLLBACK", "SAVEPOINT",
                "START", "TRANSACTION", "LOCK", "UNLOCK", "BEGIN", "END", "DECLARE", "DELIMITER",
                "ANALYZE", "OPTIMIZE", "CHECK", "REPAIR", "FLUSH", "RESET", "PURGE", "LOAD",
                "INFILE", "OUTFILE", "PREPARE", "EXECUTE", "DEALLOCATE",

                // Schema & object keywords
                "DATABASE", "DATABASES", "SCHEMA", "SCHEMAS", "TABLE", "TABLES", "VIEW", "INDEX",
                "TRIGGER", "PROCEDURE", "FUNCTION", "EVENT", "COLUMN", "COLUMNS", "ADD", "MODIFY",
                "CHANGE", "CONSTRAINT", "PRIMARY", "FOREIGN", "KEY", "KEYS", "REFERENCES", "UNIQUE",
                "DEFAULT", "AUTO_INCREMENT", "NOT", "NULL", "IF", "EXISTS", "ELSE", "ELSEIF", "THEN",
                "CASE", "WHEN", "AS", "DISTINCT", "ALL", "ANY", "SOME", "IN", "BETWEEN", "LIKE",
                "RLIKE", "REGEXP", "IS", "AND", "OR", "XOR", "UNION", "EXCEPT", "INTERSECT",
                "JOIN", "INNER", "LEFT", "RIGHT", "FULL", "OUTER", "CROSS", "NATURAL", "ON", "USING",
                "GROUP", "BY", "ASC", "HAVING", "LIMIT", "OFFSET", "FETCH", "WITH", "RECURSIVE",
                "OVER", "PARTITION", "WINDOW", "CASCADE", "RESTRICT", "UNSIGNED", "ZEROFILL",
                "CHARACTER", "COLLATE", "ENGINE", "TEMPORARY", "IFNULL", "COALESCE", "CAST",
                "CONVERT", "RETURNS", "RETURN", "DETERMINISTIC", "WHILE", "LOOP", "REPEAT", "UNTIL",
                "LEAVE", "ITERATE", "CURSOR", "HANDLER", "SIGNAL", "RESIGNAL", "TRUE", "FALSE",

                // Core SQL data types
                "INT", "INTEGER", "BIGINT", "SMALLINT", "TINYINT", "MEDIUMINT",
                "DECIMAL", "NUMERIC", "FLOAT", "DOUBLE", "REAL", "BIT", "BOOL", "BOOLEAN",
                "CHAR", "VARCHAR", "NCHAR", "NVARCHAR", "BINARY", "VARBINARY",
                "TINYTEXT", "TEXT", "MEDIUMTEXT", "LONGTEXT",
                "TINYBLOB", "BLOB", "MEDIUMBLOB", "LONGBLOB",
                "ENUM", "DATETIME", "TIMESTAMP", "YEAR"
            };
            return new HashSet<string>(words, StringComparer.OrdinalIgnoreCase);
        }
    }
}
