using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MySQLDarkTheme.Engine
{
    /// <summary>
    /// Subclasses FlatTabControl's native msctls_updown32 scroller child window so the &lt; &gt;
    /// tab scroll buttons render in dark mode instead of SystemColors.Control.
    /// </summary>
    internal sealed class FlatTabScrollerDarkHook : NativeWindow
    {
        private const int WM_PAINT = 0x000F;
        private const int WM_ERASEBKGND = 0x0014;
        private const int WM_PRINTCLIENT = 0x0318;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PAINTSTRUCT
        {
            public IntPtr hdc;
            public bool fErase;
            public RECT rcPaint;
            public bool fRestore;
            public bool fIncUpdate;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] rgbReserved;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr BeginPaint(IntPtr hWnd, out PAINTSTRUCT lpPaint);

        [DllImport("user32.dll")]
        private static extern bool EndPaint(IntPtr hWnd, ref PAINTSTRUCT lpPaint);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        private static readonly ConditionalWeakTable<Control, FlatTabScrollerDarkHook> Hooks =
            new ConditionalWeakTable<Control, FlatTabScrollerDarkHook>();

        private static ThemePalette _activePalette;
        private static bool _darkEnabled;
        private static FieldInfo _scrollerField;
        private static bool _scrollerFieldLookedUp;

        private readonly Control _tabControl;

        public static void SetState(ThemePalette palette, bool enabled)
        {
            _activePalette = palette;
            _darkEnabled = enabled;
        }

        public static void AttachToTabControl(Control flatTabControl)
        {
            if (flatTabControl == null || flatTabControl.IsDisposed) return;

            FlatTabScrollerDarkHook hook;
            if (!Hooks.TryGetValue(flatTabControl, out hook))
            {
                try
                {
                    hook = new FlatTabScrollerDarkHook(flatTabControl);
                    Hooks.Add(flatTabControl, hook);
                }
                catch (Exception ex)
                {
                    Logger.Error("FlatTabScrollerDarkHook.AttachToTabControl failed", ex);
                    return;
                }
            }

            hook.TryAssignScroller();
        }

        private FlatTabScrollerDarkHook(Control tabControl)
        {
            _tabControl = tabControl;
            _tabControl.HandleCreated += delegate { TryAssignScroller(); };
            _tabControl.ControlAdded += delegate { TryAssignScroller(); };
            _tabControl.Resize += delegate { TryAssignScroller(); };
            _tabControl.Layout += delegate { TryAssignScroller(); };
            _tabControl.HandleDestroyed += delegate { ReleaseHandle(); };
        }

        public void TryAssignScroller()
        {
            if (_tabControl == null || _tabControl.IsDisposed || !_tabControl.IsHandleCreated) return;
            try
            {
                IntPtr scrollerHwnd = FindScrollerHwnd(_tabControl);
                if (scrollerHwnd == IntPtr.Zero || !IsWindow(scrollerHwnd))
                {
                    if (Handle != IntPtr.Zero)
                    {
                        ReleaseHandle();
                    }
                    return;
                }

                if (Handle != scrollerHwnd)
                {
                    AssignHandle(scrollerHwnd);
                }

                if (_darkEnabled && _activePalette != null)
                {
                    NativeDarkMode.RedrawWindow(scrollerHwnd, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0100);
                }
            }
            catch
            {
            }
        }

        private static IntPtr FindScrollerHwnd(Control flatTabControl)
        {
            IntPtr hwnd = NativeDarkMode.FindWindowEx(flatTabControl.Handle, IntPtr.Zero, "msctls_updown32", null);
            if (hwnd != IntPtr.Zero)
            {
                return hwnd;
            }

            try
            {
                if (!_scrollerFieldLookedUp)
                {
                    _scrollerFieldLookedUp = true;
                    Type t = flatTabControl.GetType();
                    while (t != null)
                    {
                        FieldInfo fi = t.GetField(
                            "scroller",
                            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                        if (fi != null)
                        {
                            _scrollerField = fi;
                            break;
                        }
                        t = t.BaseType;
                    }
                }
                if (_scrollerField != null)
                {
                    NativeWindow nw = _scrollerField.GetValue(flatTabControl) as NativeWindow;
                    if (nw != null && nw.Handle != IntPtr.Zero)
                    {
                        return nw.Handle;
                    }
                }
            }
            catch
            {
            }
            return IntPtr.Zero;
        }

        protected override void WndProc(ref Message m)
        {
            if (_darkEnabled && _activePalette != null && _tabControl != null && !_tabControl.IsDisposed)
            {
                if (m.Msg == WM_ERASEBKGND)
                {
                    m.Result = new IntPtr(1);
                    return;
                }
                if (m.Msg == WM_PAINT)
                {
                    if (PaintDarkScroller(IntPtr.Zero))
                    {
                        m.Result = IntPtr.Zero;
                        return;
                    }
                }
                else if (m.Msg == WM_PRINTCLIENT && m.WParam != IntPtr.Zero)
                {
                    if (PaintDarkScroller(m.WParam))
                    {
                        m.Result = IntPtr.Zero;
                        return;
                    }
                }
            }
            base.WndProc(ref m);
        }

        private bool PaintDarkScroller(IntPtr externalHdc)
        {
            PAINTSTRUCT ps = new PAINTSTRUCT();
            IntPtr hdc = externalHdc != IntPtr.Zero ? externalHdc : BeginPaint(Handle, out ps);
            if (hdc == IntPtr.Zero)
            {
                return false;
            }

            try
            {
                RECT rc;
                GetClientRect(Handle, out rc);
                int w = rc.Right - rc.Left;
                int h = rc.Bottom - rc.Top;
                if (w <= 0 || h <= 0)
                {
                    return true;
                }

                ThemePalette p = _activePalette;
                using (Bitmap bmp = new Bitmap(w, h))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    using (SolidBrush bg = new SolidBrush(p.TabBarBg))
                    {
                        g.FillRectangle(bg, 0, 0, w, h);
                    }
                    using (Pen borderPen = new Pen(p.Border))
                    {
                        g.DrawRectangle(borderPen, 0, 0, w - 1, h - 1);
                        int midX = w / 2;
                        g.DrawLine(borderPen, midX, 1, midX, h - 2);
                    }

                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    int halfW = w / 2;
                    int cy = h / 2;
                    int leftCx = halfW / 2;
                    int rightCx = halfW + (w - halfW) / 2;

                    using (Pen arrowPen = new Pen(p.TextPrimary, 1.5f))
                    {
                        arrowPen.StartCap = LineCap.Round;
                        arrowPen.EndCap = LineCap.Round;
                        g.DrawLines(arrowPen, new Point[]
                        {
                            new Point(leftCx + 2, cy - 3),
                            new Point(leftCx - 2, cy),
                            new Point(leftCx + 2, cy + 3)
                        });
                        g.DrawLines(arrowPen, new Point[]
                        {
                            new Point(rightCx - 2, cy - 3),
                            new Point(rightCx + 2, cy),
                            new Point(rightCx - 2, cy + 3)
                        });
                    }

                    using (Graphics screenG = Graphics.FromHdc(hdc))
                    {
                        screenG.DrawImageUnscaled(bmp, 0, 0);
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                Logger.Error("FlatTabScrollerDarkHook.PaintDarkScroller failed", ex);
                return false;
            }
            finally
            {
                if (externalHdc == IntPtr.Zero)
                {
                    EndPaint(Handle, ref ps);
                }
            }
        }
    }
}
