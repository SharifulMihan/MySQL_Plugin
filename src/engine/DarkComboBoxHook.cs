using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MySQLDarkTheme.Engine
{
    /// <summary>
    /// Subclasses WinForms ComboBox, MformsComboBox, and AdvComboBox to render dark borders,
    /// dark dropdown arrow buttons, dark disabled text, dark edit/list backgrounds, and dark OwnerDraw items.
    /// </summary>
    internal sealed class DarkComboBoxHook : NativeWindow
    {
        private const int WM_SETFOCUS = 0x0007;
        private const int WM_KILLFOCUS = 0x0008;
        private const int WM_ENABLE = 0x000A;
        private const int WM_PAINT = 0x000F;
        private const int WM_DRAWITEM = 0x002B;
        private const int WM_NCPAINT = 0x0085;
        private const int WM_CTLCOLOREDIT = 0x0133;
        private const int WM_CTLCOLORLISTBOX = 0x0134;
        private const int WM_CTLCOLORSTATIC = 0x0138;
        private const int WM_MOUSELEAVE = 0x02A3;
        private const int WM_PRINTCLIENT = 0x0318;
        private const int WM_REFLECT = 0x2000;
        private const int OCM_DRAWITEM = WM_REFLECT + WM_DRAWITEM;

        private const uint ODS_SELECTED = 0x0001;
        private const uint ODS_DISABLED = 0x0004;
        private const uint ODS_COMBOBOXEDIT = 0x1000;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DRAWITEMSTRUCT
        {
            public uint CtlType;
            public uint CtlID;
            public int itemID;
            public uint itemAction;
            public uint itemState;
            public IntPtr hwndItem;
            public IntPtr hDC;
            public RECT rcItem;
            public IntPtr itemData;
        }

        private static readonly ConditionalWeakTable<Control, DarkComboBoxHook> Hooks =
            new ConditionalWeakTable<Control, DarkComboBoxHook>();

        private static ThemePalette _activePalette;
        private static bool _darkEnabled;
        private static bool _loggedOverlayError;

        private readonly ComboBox _combo;

        public static void SetState(ThemePalette palette, bool enabled)
        {
            _activePalette = palette;
            _darkEnabled = enabled;
        }

        public static void Attach(ComboBox cb)
        {
            if (cb == null || cb.IsDisposed) return;
            DarkComboBoxHook existing;
            if (Hooks.TryGetValue(cb, out existing))
            {
                if (cb.IsHandleCreated && existing.Handle != cb.Handle)
                {
                    existing.AssignHandle(cb.Handle);
                }
                return;
            }
            try
            {
                DarkComboBoxHook hook = new DarkComboBoxHook(cb);
                Hooks.Add(cb, hook);
                RefreshCombo(cb);
            }
            catch (Exception ex)
            {
                Logger.Error("DarkComboBoxHook.Attach failed", ex);
            }
        }

        public static void RefreshCombo(ComboBox cb)
        {
            if (cb == null || cb.IsDisposed || !cb.IsHandleCreated) return;
            try
            {
                cb.Invalidate(true);
                NativeDarkMode.RedrawWindow(cb.Handle, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0080 | 0x0100);
                IntPtr editHwnd = NativeDarkMode.FindWindowEx(cb.Handle, IntPtr.Zero, "Edit", null);
                if (editHwnd != IntPtr.Zero)
                {
                    NativeDarkMode.RedrawWindow(editHwnd, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0100);
                }
            }
            catch
            {
            }
        }

        private DarkComboBoxHook(ComboBox combo)
        {
            _combo = combo;
            _combo.HandleCreated += OnHandleCreated;
            _combo.HandleDestroyed += OnHandleDestroyed;
            if (_combo.IsHandleCreated)
            {
                AssignHandle(_combo.Handle);
            }
        }

        private void OnHandleCreated(object sender, EventArgs e)
        {
            if (!_combo.IsDisposed && _combo.IsHandleCreated)
            {
                AssignHandle(_combo.Handle);
            }
        }

        private void OnHandleDestroyed(object sender, EventArgs e)
        {
            ReleaseHandle();
        }

        protected override void WndProc(ref Message m)
        {
            if (_darkEnabled && _activePalette != null && !_combo.IsDisposed)
            {
                ThemePalette p = _activePalette;

                if (m.Msg == WM_CTLCOLORLISTBOX || m.Msg == WM_CTLCOLOREDIT || m.Msg == WM_CTLCOLORSTATIC)
                {
                    Color bg = _combo.Enabled ? p.BgInput : p.BgSurface;
                    Color fg = _combo.Enabled ? p.TextPrimary : p.TextMuted;
                    NativeDarkMode.SetTextColor(m.WParam, NativeDarkMode.ToColorRef(fg));
                    NativeDarkMode.SetBkColor(m.WParam, NativeDarkMode.ToColorRef(bg));
                    IntPtr brush = NativeDarkMode.GetCachedSolidBrush(bg);
                    if (brush != IntPtr.Zero)
                    {
                        m.Result = brush;
                        return;
                    }
                }
                else if ((m.Msg == OCM_DRAWITEM || m.Msg == WM_DRAWITEM) && _combo.DrawMode != DrawMode.Normal)
                {
                    if (HandleDrawItem(ref m, p))
                    {
                        m.Result = new IntPtr(1);
                        return;
                    }
                }
                else if (m.Msg == WM_PAINT || m.Msg == WM_PRINTCLIENT)
                {
                    IntPtr hdcParam = m.WParam;
                    base.WndProc(ref m);
                    PaintDarkOverlay(p, hdcParam);
                    return;
                }
                else if (m.Msg == WM_NCPAINT || m.Msg == WM_SETFOCUS || m.Msg == WM_KILLFOCUS || m.Msg == WM_ENABLE || m.Msg == WM_MOUSELEAVE)
                {
                    base.WndProc(ref m);
                    PaintDarkOverlay(p, IntPtr.Zero);
                    return;
                }
            }
            base.WndProc(ref m);
        }

        private bool HandleDrawItem(ref Message m, ThemePalette p)
        {
            if (m.LParam == IntPtr.Zero) return false;
            try
            {
                DRAWITEMSTRUCT dis = (DRAWITEMSTRUCT)Marshal.PtrToStructure(m.LParam, typeof(DRAWITEMSTRUCT));
                if (dis.hDC == IntPtr.Zero) return false;

                int x = dis.rcItem.Left;
                int y = dis.rcItem.Top;
                int w = dis.rcItem.Right - dis.rcItem.Left;
                int h = dis.rcItem.Bottom - dis.rcItem.Top;
                if (w <= 0 || h <= 0) return true;

                Rectangle rc = new Rectangle(x, y, w, h);
                bool disabled = !_combo.Enabled || (dis.itemState & ODS_DISABLED) != 0;
                bool isEditBox = (dis.itemState & ODS_COMBOBOXEDIT) != 0;
                bool selected = (dis.itemState & ODS_SELECTED) != 0 && !disabled;

                using (Graphics g = Graphics.FromHdc(dis.hDC))
                {
                    if (dis.itemID < 0 || dis.itemID >= _combo.Items.Count)
                    {
                        Color emptyBg = disabled ? p.BgSurface : p.BgInput;
                        using (SolidBrush b = new SolidBrush(emptyBg))
                        {
                            g.FillRectangle(b, rc);
                        }
                        return true;
                    }

                    object item = _combo.Items[dis.itemID];
                    if (item != null && string.Equals(item.GetType().Name, "SeparatorItem", StringComparison.Ordinal))
                    {
                        using (SolidBrush b = new SolidBrush(p.BgInput))
                        {
                            g.FillRectangle(b, rc);
                        }
                        int midY = rc.Top + rc.Height / 2;
                        using (Pen pen = new Pen(p.Border))
                        {
                            g.DrawLine(pen, rc.Left + 2, midY, rc.Right - 2, midY);
                        }
                        return true;
                    }

                    Color bgColor = selected
                        ? (isEditBox && !_combo.Focused ? p.BgInput : p.BgSelected)
                        : (disabled ? p.BgSurface : p.BgInput);
                    Color fgColor = (selected && (!isEditBox || _combo.Focused))
                        ? p.GridSelectionText
                        : (disabled ? p.TextMuted : p.TextPrimary);

                    using (SolidBrush b = new SolidBrush(bgColor))
                    {
                        g.FillRectangle(b, rc);
                    }

                    string text = item != null ? item.ToString() : "";
                    Rectangle textRect = new Rectangle(rc.X + 3, rc.Y, Math.Max(1, rc.Width - 6), rc.Height);
                    TextRenderer.DrawText(
                        g,
                        text,
                        _combo.Font,
                        textRect,
                        fgColor,
                        TextFormatFlags.Left |
                        TextFormatFlags.VerticalCenter |
                        TextFormatFlags.SingleLine |
                        TextFormatFlags.EndEllipsis |
                        TextFormatFlags.NoPrefix);
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void PaintDarkOverlay(ThemePalette p, IntPtr hdcParam)
        {
            if (!_combo.IsHandleCreated || _combo.IsDisposed) return;
            try
            {
                int w = _combo.Width;
                int h = _combo.Height;
                if (w <= 4 || h <= 4) return;
                if (_combo.DropDownStyle == ComboBoxStyle.Simple) return;

                int btnW = SystemInformation.VerticalScrollBarWidth;
                if (btnW > w - 4) btnW = Math.Max(12, w / 4);

                using (Graphics g = hdcParam != IntPtr.Zero ? Graphics.FromHdc(hdcParam) : Graphics.FromHwnd(Handle))
                {
                    Color fillBg = _combo.Enabled ? p.BgInput : p.BgSurface;
                    Color borderColor = _combo.Focused ? p.BorderFocused : p.Border;

                    // Repaint inner 1px border ring & outer 1px border to remove native white edges
                    using (Pen innerPen = new Pen(fillBg))
                    {
                        g.DrawRectangle(innerPen, 1, 1, w - 3, h - 3);
                    }
                    using (Pen outerPen = new Pen(borderColor))
                    {
                        g.DrawRectangle(outerPen, 0, 0, w - 1, h - 1);
                    }

                    // Paint disabled text cleanly because native WinForms ignores ForeColor when disabled
                    if (!_combo.Enabled)
                    {
                        Rectangle textArea = new Rectangle(2, 2, Math.Max(1, w - btnW - 3), Math.Max(1, h - 4));
                        using (SolidBrush disBg = new SolidBrush(p.BgSurface))
                        {
                            g.FillRectangle(disBg, textArea);
                        }
                        Color disText = p.TextMuted;
                        if (ControlsThemer.GetLuminance(disText) - ControlsThemer.GetLuminance(p.BgSurface) < 70)
                        {
                            disText = CanvasDarkModeHook.LerpColor(disText, p.TextSecondary, 0.6f);
                        }
                        Rectangle textRect = new Rectangle(4, 2, Math.Max(1, textArea.Width - 4), textArea.Height);
                        TextRenderer.DrawText(
                            g,
                            _combo.Text ?? "",
                            _combo.Font,
                            textRect,
                            disText,
                            TextFormatFlags.Left |
                            TextFormatFlags.VerticalCenter |
                            TextFormatFlags.SingleLine |
                            TextFormatFlags.EndEllipsis |
                            TextFormatFlags.NoPrefix);
                    }

                    // Repaint the right-side dropdown arrow button so it is dark instead of bright white
                    Rectangle btnRect = new Rectangle(w - btnW - 1, 1, btnW, h - 2);
                    Color btnBg = _combo.Enabled ? p.BgElevated : p.BgSurface;
                    using (SolidBrush btnBrush = new SolidBrush(btnBg))
                    {
                        g.FillRectangle(btnBrush, btnRect);
                    }
                    using (Pen sepPen = new Pen(p.Border))
                    {
                        g.DrawLine(sepPen, btnRect.Left, 1, btnRect.Left, h - 2);
                    }

                    // Draw downward chevron centered inside button
                    int cx = btnRect.Left + btnRect.Width / 2;
                    int cy = btnRect.Top + btnRect.Height / 2;
                    Color arrowColor = _combo.Enabled ? p.TextPrimary : p.TextMuted;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (Pen arrowPen = new Pen(arrowColor, 1.5f))
                    {
                        arrowPen.StartCap = LineCap.Round;
                        arrowPen.EndCap = LineCap.Round;
                        g.DrawLines(arrowPen, new Point[]
                        {
                            new Point(cx - 3, cy - 1),
                            new Point(cx, cy + 2),
                            new Point(cx + 3, cy - 1)
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                if (!_loggedOverlayError)
                {
                    _loggedOverlayError = true;
                    Logger.Error("DarkComboBoxHook.PaintDarkOverlay failed", ex);
                }
            }
        }
    }
}
