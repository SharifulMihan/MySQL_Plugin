using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MySQLDarkTheme.Engine
{
    /// <summary>
    /// Subclasses MySQL.Utilities.CollapsingPanel to remap its light bitmap textures,
    /// white backgrounds, and black/gray GDI+ text into dark theme palette colors.
    /// </summary>
    internal sealed class CollapsingPanelDarkHook : NativeWindow
    {
        private const int WM_PAINT = 0x000F;
        private const int WM_ERASEBKGND = 0x0014;
        private const int SRCCOPY = 0x00CC0020;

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

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public uint bmiColors;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr BeginPaint(IntPtr hWnd, out PAINTSTRUCT lpPaint);

        [DllImport("user32.dll")]
        private static extern bool EndPaint(IntPtr hWnd, ref PAINTSTRUCT lpPaint);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint iUsage, out IntPtr ppvBits, IntPtr hSection, uint dwOffset);

        [DllImport("gdi32.dll")]
        private static extern bool BitBlt(IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight, IntPtr hdcSrc, int nXSrc, int nYSrc, int dwRop);

        private static readonly ConditionalWeakTable<Control, CollapsingPanelDarkHook> Hooks =
            new ConditionalWeakTable<Control, CollapsingPanelDarkHook>();

        private static ThemePalette _activePalette;
        private static bool _darkEnabled;
        private static Type _cachedPanelType;
        private static MethodInfo _cachedOnPaint;

        private static readonly object LutLock = new object();
        private static ThemePalette _lutPalette;
        private static byte[] _lutR;
        private static byte[] _lutG;
        private static byte[] _lutB;

        private readonly Control _control;
        private bool _inPaint;
        private byte[] _pixelBuffer;
        private byte[] _origRow;

        public static void SetState(ThemePalette palette, bool enabled)
        {
            _activePalette = palette;
            _darkEnabled = enabled;
        }

        public static void Attach(Control c)
        {
            if (c == null || c.IsDisposed) return;
            CollapsingPanelDarkHook existing;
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
                CollapsingPanelDarkHook hook = new CollapsingPanelDarkHook(c);
                Hooks.Add(c, hook);
            }
            catch (Exception ex)
            {
                Logger.Error("CollapsingPanelDarkHook.Attach failed", ex);
            }
        }

        private CollapsingPanelDarkHook(Control control)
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
                    if (_inPaint)
                    {
                        base.WndProc(ref m);
                        return;
                    }
                    if (PaintDarkCollapsingPanel())
                    {
                        m.Result = IntPtr.Zero;
                        return;
                    }
                }
            }
            base.WndProc(ref m);
        }

        private bool PaintDarkCollapsingPanel()
        {
            _inPaint = true;
            PAINTSTRUCT ps;
            IntPtr hdc = BeginPaint(Handle, out ps);
            if (hdc == IntPtr.Zero)
            {
                _inPaint = false;
                return false;
            }

            IntPtr memDc = IntPtr.Zero;
            IntPtr hDib = IntPtr.Zero;
            IntPtr oldObj = IntPtr.Zero;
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

                BITMAPINFO bmi = new BITMAPINFO();
                bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
                bmi.bmiHeader.biWidth = w;
                bmi.bmiHeader.biHeight = -h;
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                bmi.bmiHeader.biCompression = 0;

                IntPtr bits;
                memDc = CreateCompatibleDC(hdc);
                hDib = CreateDIBSection(memDc, ref bmi, 0, out bits, IntPtr.Zero, 0);
                if (memDc == IntPtr.Zero || hDib == IntPtr.Zero || bits == IntPtr.Zero)
                {
                    return false;
                }

                oldObj = SelectObject(memDc, hDib);

                int stride = w * 4;
                int byteCount = stride * h;
                if (_pixelBuffer == null || _pixelBuffer.Length < byteCount)
                {
                    _pixelBuffer = new byte[byteCount];
                }
                if (_origRow == null || _origRow.Length < stride)
                {
                    _origRow = new byte[stride];
                }

                // Clear DIB to opaque white so CollapsingPanel paints onto a known neutral surface
                for (int i = 0; i < byteCount; i++)
                {
                    _pixelBuffer[i] = 255;
                }
                Marshal.Copy(_pixelBuffer, 0, bits, byteCount);

                MethodInfo onPaint = GetOnPaintMethod(_control.GetType());
                if (onPaint == null)
                {
                    return false;
                }

                using (Graphics g = Graphics.FromHdc(memDc))
                using (PaintEventArgs pea = new PaintEventArgs(g, new Rectangle(0, 0, w, h)))
                {
                    onPaint.Invoke(_control, new object[] { pea });
                }

                Marshal.Copy(bits, _pixelBuffer, 0, byteCount);
                RemapPixels(_pixelBuffer, w, h, _activePalette, _origRow);
                Marshal.Copy(_pixelBuffer, 0, bits, byteCount);

                // Exclude visible child controls so we never overpaint them
                try
                {
                    int childCount = _control.Controls.Count;
                    for (int i = 0; i < childCount; i++)
                    {
                        Control child = _control.Controls[i];
                        if (child != null && child.Visible)
                        {
                            NativeDarkMode.ExcludeClipRect(hdc, child.Left, child.Top, child.Right, child.Bottom);
                        }
                    }
                }
                catch
                {
                }

                BitBlt(hdc, 0, 0, w, h, memDc, 0, 0, SRCCOPY);
                return true;
            }
            catch (Exception ex)
            {
                Logger.Error("CollapsingPanelDarkHook.PaintDarkCollapsingPanel failed", ex);
                return false;
            }
            finally
            {
                if (oldObj != IntPtr.Zero && memDc != IntPtr.Zero)
                {
                    SelectObject(memDc, oldObj);
                }
                if (hDib != IntPtr.Zero)
                {
                    DeleteObject(hDib);
                }
                if (memDc != IntPtr.Zero)
                {
                    DeleteDC(memDc);
                }
                EndPaint(Handle, ref ps);
                _inPaint = false;
            }
        }

        internal static void RemapPixels(byte[] buf, int w, int h, ThemePalette p)
        {
            if (buf == null || p == null || w <= 0 || h <= 0) return;
            byte[] origRow = new byte[w * 4];
            RemapPixels(buf, w, h, p, origRow);
        }

        private static void RemapPixels(byte[] buf, int w, int h, ThemePalette p, byte[] origRow)
        {
            if (buf == null || p == null || w <= 0 || h <= 0) return;

            byte[] lutR, lutG, lutB;
            GetNeutralLuts(p, out lutR, out lutG, out lutB);

            Color bgSurf = p.BgSurface;
            int bgMax = Math.Max(bgSurf.R, Math.Max(bgSurf.G, bgSurf.B));
            int bgMin = Math.Min(bgSurf.R, Math.Min(bgSurf.G, bgSurf.B));
            float lBg = (bgMax + bgMin) / 510.0f;

            int stride = w * 4;
            for (int y = 0; y < h; y++)
            {
                int rowOff = y * stride;
                Buffer.BlockCopy(buf, rowOff, origRow, 0, stride);

                for (int x = 0; x < w; x++)
                {
                    int rowIdx = x * 4;
                    byte b = origRow[rowIdx];
                    byte g = origRow[rowIdx + 1];
                    byte r = origRow[rowIdx + 2];

                    int max = r > g ? (r > b ? r : b) : (g > b ? g : b);
                    int min = r < g ? (r < b ? r : b) : (g < b ? g : b);
                    int delta = max - min;
                    int idx = rowOff + rowIdx;

                    if (delta < 20)
                    {
                        buf[idx] = lutB[b];
                        buf[idx + 1] = lutG[g];
                        buf[idx + 2] = lutR[r];
                        continue;
                    }

                    int lum = (r * 299 + g * 587 + b * 114) / 1000;
                    if (CanvasDarkModeHook.IsClearTypeNeutralFringe(origRow, w, x, r, g, b, lum))
                    {
                        buf[idx] = lutB[b];
                        buf[idx + 1] = lutG[g];
                        buf[idx + 2] = lutR[r];
                        continue;
                    }

                    float hue, sat, light;
                    CanvasDarkModeHook.RgbToHsl(r, g, b, out hue, out sat, out light);

                    float t = 1.0f - light;
                    if (t < 0.0f) t = 0.0f;
                    if (t > 1.0f) t = 1.0f;

                    float lDark = lBg + (0.76f - lBg) * (float)Math.Pow(t, 0.75);
                    if (lDark < lBg) lDark = lBg;
                    if (lDark > 0.78f) lDark = 0.78f;

                    float chromaScale = (delta / 255.0f) * 2.2f;
                    if (chromaScale > 1.0f) chromaScale = 1.0f;
                    float sEff = sat < chromaScale ? sat : chromaScale;

                    byte cr, cg, cb;
                    CanvasDarkModeHook.HslToRgb(hue, sEff, lDark, out cr, out cg, out cb);

                    if (t < 0.22f)
                    {
                        float blend = t / 0.22f;
                        cb = CanvasDarkModeHook.LerpByte(bgSurf.B, cb, blend);
                        cg = CanvasDarkModeHook.LerpByte(bgSurf.G, cg, blend);
                        cr = CanvasDarkModeHook.LerpByte(bgSurf.R, cr, blend);
                    }

                    buf[idx] = cb;
                    buf[idx + 1] = cg;
                    buf[idx + 2] = cr;
                }
            }
        }

        private static void GetNeutralLuts(ThemePalette p, out byte[] lutR, out byte[] lutG, out byte[] lutB)
        {
            lock (LutLock)
            {
                if (!object.ReferenceEquals(_lutPalette, p) || _lutR == null)
                {
                    BuildNeutralLut(p, out _lutR, out _lutG, out _lutB);
                    _lutPalette = p;
                }
                lutR = _lutR;
                lutG = _lutG;
                lutB = _lutB;
            }
        }

        private static void BuildNeutralLut(ThemePalette p, out byte[] lutR, out byte[] lutG, out byte[] lutB)
        {
            lutR = new byte[256];
            lutG = new byte[256];
            lutB = new byte[256];

            int primLum = (p.TextPrimary.R * 299 + p.TextPrimary.G * 587 + p.TextPrimary.B * 114) / 1000;
            Color peakText = primLum < 232
                ? CanvasDarkModeHook.LerpColor(p.TextPrimary, Color.White, 0.25f)
                : p.TextPrimary;

            Color mutedIcon = p.TextMuted;
            int mutedLum = (mutedIcon.R * 299 + mutedIcon.G * 587 + mutedIcon.B * 114) / 1000;
            if (mutedLum < 126 && primLum > mutedLum)
            {
                float lift = (float)(126 - mutedLum) / (primLum - mutedLum);
                if (lift > 0.65f) lift = 0.65f;
                mutedIcon = CanvasDarkModeHook.LerpColor(mutedIcon, p.TextPrimary, lift);
            }

            int[] xs = new int[] { 0, 40, 115, 160, 206, 232, 246, 250, 255 };
            Color[] cs = new Color[]
            {
                peakText,
                p.TextPrimary,
                p.TextSecondary,
                mutedIcon,
                p.Border,
                p.BgElevated,
                p.BgElevated,
                p.BgSurface,
                p.BgSurface
            };

            for (int seg = 0; seg < xs.Length - 1; seg++)
            {
                int x0 = xs[seg];
                int x1 = xs[seg + 1];
                Color c0 = cs[seg];
                Color c1 = cs[seg + 1];
                int span = x1 - x0;
                for (int v = x0; v <= x1; v++)
                {
                    float t = span > 0 ? (float)(v - x0) / span : 0.0f;
                    lutR[v] = CanvasDarkModeHook.LerpByte(c0.R, c1.R, t);
                    lutG[v] = CanvasDarkModeHook.LerpByte(c0.G, c1.G, t);
                    lutB[v] = CanvasDarkModeHook.LerpByte(c0.B, c1.B, t);
                }
            }
        }

        private static MethodInfo GetOnPaintMethod(Type t)
        {
            while (t != null)
            {
                if (string.Equals(t.FullName, "MySQL.Utilities.CollapsingPanel", StringComparison.Ordinal))
                {
                    if (_cachedPanelType == t && _cachedOnPaint != null)
                    {
                        return _cachedOnPaint;
                    }
                    _cachedPanelType = t;
                    _cachedOnPaint = t.GetMethod(
                        "OnPaint",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly,
                        null,
                        new Type[] { typeof(PaintEventArgs) },
                        null);
                    return _cachedOnPaint;
                }
                t = t.BaseType;
            }
            return null;
        }
    }
}
