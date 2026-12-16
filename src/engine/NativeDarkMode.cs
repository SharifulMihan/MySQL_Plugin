using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace MySQLDarkTheme.Engine
{
    internal static class NativeDarkMode
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string subIdList);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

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
