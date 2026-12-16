using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MySQLDarkTheme.Engine
{
    internal sealed class HeaderPanelDarkHook : NativeWindow
    {
        private const int WM_PAINT = 0x000F;
        private const int WM_ERASEBKGND = 0x0014;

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

        private static readonly ConditionalWeakTable<Control, HeaderPanelDarkHook> Hooks =
            new ConditionalWeakTable<Control, HeaderPanelDarkHook>();

        private static ThemePalette _activePalette;
        private static bool _darkEnabled;

        private readonly Control _control;
        private PropertyInfo _headerPaddingProp;
        private bool _headerPaddingLookedUp;

        public static void SetState(ThemePalette palette, bool enabled)
        {
            _activePalette = palette;
            _darkEnabled = enabled;
        }

        public static void Attach(Control c)
        {
            if (c == null || c.IsDisposed) return;
            HeaderPanelDarkHook existing;
            if (Hooks.TryGetValue(c, out existing))
            {
                if (c.IsHandleCreated && existing.Handle != c.Handle)
                {
                    existing.AssignHandle(c.Handle);
                }
                return;
            }
            try
            {
                HeaderPanelDarkHook hook = new HeaderPanelDarkHook(c);
                Hooks.Add(c, hook);
            }
            catch (Exception ex)
            {
                Logger.Error("HeaderPanelDarkHook.Attach failed", ex);
            }
        }

        private HeaderPanelDarkHook(Control control)
        {
            _control = control;
            _control.HandleCreated += OnControlHandleCreated;
            _control.HandleDestroyed += OnControlHandleDestroyed;
            if (_control.IsHandleCreated)
            {
                AssignHandle(_control.Handle);
            }
        }

        private void OnControlHandleCreated(object sender, EventArgs e)
        {
            if (!_control.IsDisposed && _control.IsHandleCreated)
            {
                AssignHandle(_control.Handle);
            }
        }

        private void OnControlHandleDestroyed(object sender, EventArgs e)
        {
            ReleaseHandle();
        }

        protected override void WndProc(ref Message m)
        {
            if (_darkEnabled && _activePalette != null && !_control.IsDisposed)
            {
                if (m.Msg == WM_ERASEBKGND)
                {
                    m.Result = new IntPtr(1);
                    return;
                }
                if (m.Msg == WM_PAINT)
                {
                    if (PaintDarkHeaderPanel())
                    {
                        m.Result = IntPtr.Zero;
                        return;
                    }
                }
            }
            base.WndProc(ref m);
        }

        private bool PaintDarkHeaderPanel()
        {
            PAINTSTRUCT ps;
            IntPtr hdc = BeginPaint(Handle, out ps);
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
                int headerH = Math.Max(0, Math.Min(h, _control.Padding.Top));
                bool hasText = !string.IsNullOrEmpty(_control.Text);
                bool focused = _control.ContainsFocus;

                using (Graphics g = Graphics.FromHdc(hdc))
                {
                    if (headerH > 0)
                    {
                        Color headerFill = focused
                            ? p.BgHover
                            : (hasText ? p.BgElevated : p.BgSurface);

                        using (SolidBrush hb = new SolidBrush(headerFill))
                        {
                            g.FillRectangle(hb, 0, 0, w, headerH);
                        }

                        using (Pen borderPen = new Pen(p.Border))
                        {
                            g.DrawLine(borderPen, 0, headerH - 1, w - 1, headerH - 1);
                        }

                        if (hasText)
                        {
                            Padding hp = GetHeaderPadding();
                            int leftPad = Math.Max(0, hp.Left);
                            int rightPad = Math.Max(0, hp.Right);
                            int textW = Math.Max(1, w - leftPad - rightPad);
                            Rectangle textRect = new Rectangle(leftPad, 0, textW, headerH);
                            TextRenderer.DrawText(
                                g,
                                _control.Text,
                                _control.Font,
                                textRect,
                                p.TextPrimary,
                                TextFormatFlags.Left |
                                TextFormatFlags.VerticalCenter |
                                TextFormatFlags.SingleLine |
                                TextFormatFlags.EndEllipsis |
                                TextFormatFlags.NoPrefix);
                        }
                    }

                    if (h > headerH)
                    {
                        using (SolidBrush bodyBrush = new SolidBrush(p.BgSurface))
                        {
                            g.FillRectangle(bodyBrush, 0, headerH, w, h - headerH);
                        }
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                Logger.Error("HeaderPanelDarkHook.PaintDarkHeaderPanel failed", ex);
                return false;
            }
            finally
            {
                EndPaint(Handle, ref ps);
            }
        }

        private Padding GetHeaderPadding()
        {
            try
            {
                if (!_headerPaddingLookedUp)
                {
                    _headerPaddingLookedUp = true;
                    Type t = _control.GetType();
                    while (t != null)
                    {
                        PropertyInfo pi = t.GetProperty(
                            "HeaderPadding",
                            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                        if (pi != null && pi.CanRead && pi.PropertyType == typeof(Padding))
                        {
                            _headerPaddingProp = pi;
                            break;
                        }
                        t = t.BaseType;
                    }
                }
                if (_headerPaddingProp != null)
                {
                    return (Padding)_headerPaddingProp.GetValue(_control, null);
                }
            }
            catch
            {
            }
            return new Padding(6, 0, 6, 0);
        }
    }
}
