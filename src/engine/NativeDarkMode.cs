using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace MySQLDarkTheme.Engine
{
    internal static class NativeDarkMode
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int LVM_GETHEADER = 0x101F;

        private static readonly object BrushLock = new object();
        private static readonly Dictionary<int, IntPtr> SolidBrushCache = new Dictionary<int, IntPtr>();

        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string subIdList);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

        [DllImport("gdi32.dll")]
        public static extern int SetTextColor(IntPtr hdc, int crColor);

        [DllImport("gdi32.dll")]
        public static extern int SetBkColor(IntPtr hdc, int crColor);

        [DllImport("gdi32.dll")]
        public static extern int SetBkMode(IntPtr hdc, int iBkMode);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateSolidBrush(int crColor);

        [DllImport("gdi32.dll")]
        public static extern int ExcludeClipRect(IntPtr hdc, int nLeftRect, int nTopRect, int nRightRect, int nBottomRect);

        public static int ToColorRef(Color c)
        {
            return c.R | (c.G << 8) | (c.B << 16);
        }

        public static IntPtr GetCachedSolidBrush(Color c)
        {
            int key = c.ToArgb();
            lock (BrushLock)
            {
                IntPtr hBrush;
                if (SolidBrushCache.TryGetValue(key, out hBrush) && hBrush != IntPtr.Zero)
                {
                    return hBrush;
                }
                hBrush = CreateSolidBrush(ToColorRef(c));
                if (hBrush != IntPtr.Zero)
                {
                    SolidBrushCache[key] = hBrush;
                }
                return hBrush;
            }
        }

        public static void SetListViewDark(IntPtr lvHwnd, bool dark)
        {
            if (lvHwnd == IntPtr.Zero)
            {
                return;
            }
            try
            {
                SetWindowTheme(lvHwnd, dark ? "DarkMode_Explorer" : "", null);
                IntPtr hHeader = SendMessage(lvHwnd, LVM_GETHEADER, IntPtr.Zero, IntPtr.Zero);
                if (hHeader != IntPtr.Zero)
                {
                    SetWindowTheme(hHeader, dark ? "DarkMode_ItemsView" : "", null);
                }
            }
            catch
            {
            }
        }

        public static void SetTitleBarDark(IntPtr hwnd, bool dark)
        {
            if (hwnd == IntPtr.Zero)
            {
                return;
            }
            try
            {
                int val = dark ? 1 : 0;
                int hr = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref val, Marshal.SizeOf(typeof(int)));
                if (hr != 0)
                {
                    DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref val, Marshal.SizeOf(typeof(int)));
                }
            }
            catch
            {
            }
        }

        public static void SetScrollbarsDark(IntPtr hwnd, bool dark)
        {
            if (hwnd == IntPtr.Zero)
            {
                return;
            }
            try
            {
                if (dark)
                {
                    SetWindowTheme(hwnd, "DarkMode_Explorer", null);
                }
                else
                {
                    SetWindowTheme(hwnd, "", null);
                }
            }
            catch
            {
            }
        }

        public static List<IntPtr> FindScintillaWindows(IntPtr rootHwnd)
        {
            List<IntPtr> results = new List<IntPtr>();
            if (rootHwnd == IntPtr.Zero)
            {
                return results;
            }
            try
            {
                EnumChildWindows(rootHwnd, delegate(IntPtr child, IntPtr lParam)
                {
                    StringBuilder sb = new StringBuilder(64);
                    int len = GetClassName(child, sb, sb.Capacity);
                    if (len > 0)
                    {
                        string cls = sb.ToString();
                        if (cls.IndexOf("Scintilla", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            results.Add(child);
                        }
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch
            {
            }
            return results;
        }
    }
}
