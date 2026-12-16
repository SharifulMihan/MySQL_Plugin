using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MySQLDarkTheme.Engine
{
    /// <summary>
    /// Custom dark-mode renderer for standard WinForms TabControl and MformsStandardTabControl,
    /// eliminating bright white native SysTabControl32 tab headers, black text, and white borders.
    /// </summary>
    internal sealed class DarkTabControlHook : NativeWindow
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

        private static readonly ConditionalWeakTable<Control, DarkTabControlHook> Hooks =
            new ConditionalWeakTable<Control, DarkTabControlHook>();

        private static ThemePalette _activePalette;
        private static bool _darkEnabled;

        private readonly TabControl _tabControl;
        private int _hotIndex = -1;

        public static void SetState(ThemePalette palette, bool enabled)
        {
            _activePalette = palette;
            _darkEnabled = enabled;
        }

        public static void Attach(TabControl tc)
        {
            if (tc == null || tc.IsDisposed) return;
            DarkTabControlHook existing;
            if (Hooks.TryGetValue(tc, out existing))
            {
                if (tc.IsHandleCreated && existing.Handle != tc.Handle)
                {
                    existing.AssignHandle(tc.Handle);
                }
                return;
            }
            try
            {
                DarkTabControlHook hook = new DarkTabControlHook(tc);
                Hooks.Add(tc, hook);
            }
            catch (Exception ex)
            {
                Logger.Error("DarkTabControlHook.Attach failed", ex);
            }
        }

        private DarkTabControlHook(TabControl tabControl)
        {
            _tabControl = tabControl;
            _tabControl.HandleCreated += OnHandleCreated;
            _tabControl.HandleDestroyed += OnHandleDestroyed;
            _tabControl.MouseMove += OnMouseMove;
            _tabControl.MouseLeave += OnMouseLeave;
            _tabControl.SelectedIndexChanged += OnSelectedIndexChanged;
            if (_tabControl.IsHandleCreated)
            {
                AssignHandle(_tabControl.Handle);
            }
        }

        private void OnHandleCreated(object sender, EventArgs e)
        {
            if (!_tabControl.IsDisposed && _tabControl.IsHandleCreated)
            {
                AssignHandle(_tabControl.Handle);
            }
        }

        private void OnHandleDestroyed(object sender, EventArgs e)
        {
            ReleaseHandle();
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (!_darkEnabled || _tabControl.IsDisposed) return;
            int hit = HitTestTab(e.Location);
            if (hit != _hotIndex)
            {
                _hotIndex = hit;
                _tabControl.Invalidate();
            }
        }

        private void OnMouseLeave(object sender, EventArgs e)
        {
            if (_hotIndex != -1)
            {
                _hotIndex = -1;
                if (_darkEnabled && !_tabControl.IsDisposed)
                {
                    _tabControl.Invalidate();
                }
            }
        }

        private void OnSelectedIndexChanged(object sender, EventArgs e)
        {
            if (_darkEnabled && !_tabControl.IsDisposed)
            {
                _tabControl.Invalidate();
            }
        }

        private int HitTestTab(Point pt)
        {
            try
            {
                int count = _tabControl.TabCount;
                for (int i = 0; i < count; i++)
                {
                    if (_tabControl.GetTabRect(i).Contains(pt))
                    {
                        return i;
                    }
                }
            }
            catch
            {
            }
            return -1;
        }

        protected override void WndProc(ref Message m)
        {
            if (_darkEnabled && _activePalette != null && !_tabControl.IsDisposed)
            {
                if (m.Msg == WM_ERASEBKGND)
                {
                    m.Result = new IntPtr(1);
                    return;
                }
                if (m.Msg == WM_PAINT)
                {
                    if (PaintDarkTabs())
                    {
                        m.Result = IntPtr.Zero;
                        return;
                    }
                }
            }
            base.WndProc(ref m);
        }

        private bool PaintDarkTabs()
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
                using (Bitmap bmp = new Bitmap(w, h))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    using (SolidBrush barBrush = new SolidBrush(p.TabBarBg))
                    {
                        g.FillRectangle(barBrush, 0, 0, w, h);
                    }

                    Rectangle displayRect = _tabControl.DisplayRectangle;
                    if (displayRect.Width > 0 && displayRect.Height > 0)
                    {
                        using (SolidBrush pageBrush = new SolidBrush(p.BgBase))
                        {
                            g.FillRectangle(pageBrush, displayRect);
                        }
                        Rectangle frame = Rectangle.Inflate(displayRect, 1, 1);
                        frame.Intersect(new Rectangle(0, 0, w, h));
                        if (frame.Width > 1 && frame.Height > 1)
                        {
                            using (Pen borderPen = new Pen(p.Border))
                            {
                                g.DrawRectangle(borderPen, frame.X, frame.Y, frame.Width - 1, frame.Height - 1);
                            }
                        }
                    }

                    int tabCount = _tabControl.TabCount;
                    int selectedIndex = _tabControl.SelectedIndex;
                    TabAlignment align = _tabControl.Alignment;

                    // Draw unselected tabs first, then selected tab on top so it overlaps the border cleanly
                    for (int i = 0; i < tabCount; i++)
                    {
                        if (i == selectedIndex) continue;
                        DrawSingleTab(g, i, false, align, p);
                    }
                    if (selectedIndex >= 0 && selectedIndex < tabCount)
                    {
                        DrawSingleTab(g, selectedIndex, true, align, p);
                    }

                    TabPage selectedPage = _tabControl.SelectedTab;
                    if (selectedPage != null && selectedPage.Visible)
                    {
                        Rectangle b = selectedPage.Bounds;
                        NativeDarkMode.ExcludeClipRect(hdc, b.Left, b.Top, b.Right, b.Bottom);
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
                Logger.Error("DarkTabControlHook.PaintDarkTabs failed", ex);
                return false;
            }
            finally
            {
                EndPaint(Handle, ref ps);
            }
        }

        private void DrawSingleTab(Graphics g, int index, bool selected, TabAlignment align, ThemePalette p)
        {
            Rectangle tabRect;
            try
            {
                tabRect = _tabControl.GetTabRect(index);
            }
            catch
            {
                return;
            }
            if (tabRect.Width <= 0 || tabRect.Height <= 0) return;

            if (selected)
            {
                if (align == TabAlignment.Top)
                {
                    tabRect = new Rectangle(tabRect.X - 1, Math.Max(0, tabRect.Y - 1), tabRect.Width + 2, tabRect.Height + 2);
                }
                else if (align == TabAlignment.Bottom)
                {
                    tabRect = new Rectangle(tabRect.X - 1, tabRect.Y - 1, tabRect.Width + 2, tabRect.Height + 2);
                }
            }

            Color fill = selected
                ? p.TabActiveBg
                : (index == _hotIndex ? p.BgHover : p.TabInactiveBg);

            using (SolidBrush bg = new SolidBrush(fill))
            {
                g.FillRectangle(bg, tabRect);
            }

            using (Pen borderPen = new Pen(p.Border))
            {
                int l = tabRect.Left;
                int t = tabRect.Top;
                int r = tabRect.Right - 1;
                int b = tabRect.Bottom - 1;

                if (!selected || align != TabAlignment.Bottom) g.DrawLine(borderPen, l, t, r, t);
                if (!selected || align != TabAlignment.Top) g.DrawLine(borderPen, l, b, r, b);
                if (!selected || align != TabAlignment.Right) g.DrawLine(borderPen, l, t, l, b);
                if (!selected || align != TabAlignment.Left) g.DrawLine(borderPen, r, t, r, b);
            }

            if (selected)
            {
                using (SolidBrush accentBrush = new SolidBrush(p.Accent))
                {
                    if (align == TabAlignment.Bottom)
                    {
                        g.FillRectangle(accentBrush, tabRect.Left, tabRect.Bottom - 2, tabRect.Width, 2);
                    }
                    else if (align == TabAlignment.Left)
                    {
                        g.FillRectangle(accentBrush, tabRect.Left, tabRect.Top, 2, tabRect.Height);
                    }
                    else if (align == TabAlignment.Right)
                    {
                        g.FillRectangle(accentBrush, tabRect.Right - 2, tabRect.Top, 2, tabRect.Height);
                    }
                    else
                    {
                        g.FillRectangle(accentBrush, tabRect.Left, tabRect.Top, tabRect.Width, 2);
                    }
                }
            }

            TabPage page = _tabControl.TabPages[index];
            Rectangle textRect = new Rectangle(tabRect.X + 4, tabRect.Y + 1, Math.Max(1, tabRect.Width - 8), Math.Max(1, tabRect.Height - 2));

            ImageList imgList = _tabControl.ImageList;
            if (imgList != null && imgList.Images.Count > 0)
            {
                Image img = null;
                if (page.ImageIndex >= 0 && page.ImageIndex < imgList.Images.Count)
                {
                    img = imgList.Images[page.ImageIndex];
                }
                else if (!string.IsNullOrEmpty(page.ImageKey) && imgList.Images.ContainsKey(page.ImageKey))
                {
                    img = imgList.Images[page.ImageKey];
                }
                if (img != null)
                {
                    int iy = tabRect.Y + Math.Max(0, (tabRect.Height - img.Height) / 2);
                    int ix = textRect.X;
                    g.DrawImageUnscaled(img, ix, iy);
                    int shift = img.Width + 4;
                    textRect = new Rectangle(
                        textRect.X + shift,
                        textRect.Y,
                        Math.Max(1, textRect.Width - shift),
                        textRect.Height);
                }
            }

            Color textColor = selected ? p.TabActiveText : p.TabInactiveText;
            TextRenderer.DrawText(
                g,
                page.Text ?? "",
                _tabControl.Font,
                textRect,
                textColor,
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPrefix);
        }
    }
}
