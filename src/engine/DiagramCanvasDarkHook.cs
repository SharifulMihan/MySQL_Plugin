using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MySQLDarkTheme.Engine
{
    /// <summary>
    /// Subclasses EER Diagram software Cairo canvas (WindowsCanvasViewerPanel / WindowsGDICanvasView)
    /// and Bird's Eye minimap (DrawablePanel miniViewHost) to remap white diagram backgrounds and
    /// black diagram text/lines into the active dark theme palette.
    /// OpenGL canvases (WindowsGLCanvasView) are left untouched.
    /// </summary>
    internal sealed class DiagramCanvasDarkHook : NativeWindow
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

        private static readonly ConditionalWeakTable<Control, DiagramCanvasDarkHook> Hooks =
            new ConditionalWeakTable<Control, DiagramCanvasDarkHook>();

        private static readonly Dictionary<Type, MethodInfo> OnPaintCache =
            new Dictionary<Type, MethodInfo>();

        private static ThemePalette _activePalette;
        private static bool _darkEnabled;
        private static FieldInfo _canvasField;
        private static bool _canvasFieldLookedUp;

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
            DiagramCanvasDarkHook existing;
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
                DiagramCanvasDarkHook hook = new DiagramCanvasDarkHook(c);
                Hooks.Add(c, hook);
            }
            catch (Exception ex)
            {
                Logger.Error("DiagramCanvasDarkHook.Attach failed", ex);
            }
        }

        private DiagramCanvasDarkHook(Control control)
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
            if (_darkEnabled && _activePalette != null && !_control.IsDisposed && !IsOpenGlCanvas())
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
                    if (PaintDarkDiagram())
                    {
                        m.Result = IntPtr.Zero;
                        return;
                    }
                }
            }
            base.WndProc(ref m);
        }

        private bool IsOpenGlCanvas()
        {
            try
            {
                if (ControlsThemer.IsTypeOrSubclass(_control.GetType(), "MySQL.GUI.Mdc.WindowsCanvasViewerPanel"))
                {
                    if (!_canvasFieldLookedUp)
                    {
                        _canvasFieldLookedUp = true;
                        Type t = _control.GetType();
                        while (t != null)
                        {
                            FieldInfo fi = t.GetField(
                                "canvas",
                                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                            if (fi != null)
                            {
                                _canvasField = fi;
                                break;
                            }
                            t = t.BaseType;
                        }
                    }
                    if (_canvasField != null)
                    {
                        object canvasObj = _canvasField.GetValue(_control);
                        if (canvasObj != null &&
                            canvasObj.GetType().FullName.IndexOf("WindowsGLCanvasView", StringComparison.Ordinal) >= 0)
                        {
                            return true;
                        }
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private bool PaintDarkDiagram()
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

                int rx = Math.Max(0, ps.rcPaint.Left);
                int ry = Math.Max(0, ps.rcPaint.Top);
                int rr = Math.Min(w, ps.rcPaint.Right);
                int rb = Math.Min(h, ps.rcPaint.Bottom);
                if (rr <= rx || rb <= ry)
                {
                    rx = 0;
                    ry = 0;
                    rr = w;
                    rb = h;
                }
                int rw = rr - rx;
                int rh = rb - ry;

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

                // Clear dirty rows to opaque white so Cairo renders onto a neutral white surface
                for (int y = ry; y < rb; y++)
                {
                    int rowStart = y * stride + rx * 4;
                    int rowEnd = y * stride + rr * 4;
                    for (int idx = rowStart; idx < rowEnd; idx++)
                    {
                        _pixelBuffer[idx] = 255;
                    }
                    Marshal.Copy(_pixelBuffer, rowStart, new IntPtr(bits.ToInt64() + rowStart), rowEnd - rowStart);
                }

                MethodInfo onPaint = GetOnPaintMethod(_control.GetType());
                if (onPaint == null)
                {
                    return false;
                }

                using (Graphics g = Graphics.FromHdc(memDc))
                using (PaintEventArgs pea = new PaintEventArgs(g, new Rectangle(rx, ry, rw, rh)))
                {
                    onPaint.Invoke(_control, new object[] { pea });
                }

                for (int y = ry; y < rb; y++)
                {
                    int rowStart = y * stride + rx * 4;
                    int len = rw * 4;
                    Marshal.Copy(new IntPtr(bits.ToInt64() + rowStart), _pixelBuffer, rowStart, len);
                }

                RemapRectPixels(_pixelBuffer, w, h, rx, ry, rr, rb, _activePalette, _origRow);

                for (int y = ry; y < rb; y++)
                {
                    int rowStart = y * stride + rx * 4;
                    int len = rw * 4;
                    Marshal.Copy(_pixelBuffer, rowStart, new IntPtr(bits.ToInt64() + rowStart), len);
                }

                BitBlt(hdc, rx, ry, rw, rh, memDc, rx, ry, SRCCOPY);
                return true;
            }
            catch (Exception ex)
            {
                Logger.Error("DiagramCanvasDarkHook.PaintDarkDiagram failed", ex);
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
            RemapRectPixels(buf, w, h, 0, 0, w, h, p, origRow);
        }

        private static void RemapRectPixels(
            byte[] buf,
            int w,
            int h,
            int rx,
            int ry,
            int rr,
            int rb,
            ThemePalette p,
            byte[] origRow)
        {
            if (buf == null || p == null || w <= 0 || h <= 0) return;

            byte[] lutR, lutG, lutB;
            GetNeutralLuts(p, out lutR, out lutG, out lutB);

            Color bgBase = p.BgBase;
            int bgMax = Math.Max(bgBase.R, Math.Max(bgBase.G, bgBase.B));
            int bgMin = Math.Min(bgBase.R, Math.Min(bgBase.G, bgBase.B));
            float lBg = (bgMax + bgMin) / 510.0f;

            int stride = w * 4;
            int rowSliceLen = (rr - rx) * 4;
            int rowSliceOff = rx * 4;

            for (int y = ry; y < rb; y++)
            {
                int rowOff = y * stride;
                Buffer.BlockCopy(buf, rowOff + rowSliceOff, origRow, rowSliceOff, rowSliceLen);

                for (int x = rx; x < rr; x++)
                {
                    int rowIdx = x * 4;
                    byte b = origRow[rowIdx];
                    byte g = origRow[rowIdx + 1];
                    byte r = origRow[rowIdx + 2];

                    int max = r > g ? (r > b ? r : b) : (g > b ? g : b);
                    int min = r < g ? (r < b ? r : b) : (g < b ? g : b);
                    int delta = max - min;
                    int idx = rowOff + rowIdx;

                    if (delta < 18)
                    {
                        buf[idx] = lutB[b];
                        buf[idx + 1] = lutG[g];
                        buf[idx + 2] = lutR[r];
                        continue;
                    }

                    int lum = (r * 299 + g * 587 + b * 114) / 1000;
                    if (IsClearTypeFringeSlice(origRow, rx, rr, x, r, g, b, lum))
                    {
                        buf[idx] = lutB[lum];
                        buf[idx + 1] = lutG[lum];
                        buf[idx + 2] = lutR[lum];
                        continue;
                    }

                    float hue, sat, light;
                    CanvasDarkModeHook.RgbToHsl(r, g, b, out hue, out sat, out light);

                    float t = 1.0f - light;
                    if (t < 0.0f) t = 0.0f;
                    if (t > 1.0f) t = 1.0f;

                    float lDark = lBg + (0.76f - lBg) * (float)Math.Pow(t, 0.72);
                    if (lDark < lBg) lDark = lBg;
                    if (lDark > 0.78f) lDark = 0.78f;

                    float chromaScale = (delta / 255.0f) * 2.2f;
                    if (chromaScale > 1.0f) chromaScale = 1.0f;
                    float sEff = sat < chromaScale ? sat : chromaScale;

                    byte cr, cg, cb;
                    CanvasDarkModeHook.HslToRgb(hue, sEff, lDark, out cr, out cg, out cb);

                    if (t < 0.16f)
                    {
                        float blend = t / 0.16f;
                        cb = CanvasDarkModeHook.LerpByte(bgBase.B, cb, blend);
                        cg = CanvasDarkModeHook.LerpByte(bgBase.G, cg, blend);
                        cr = CanvasDarkModeHook.LerpByte(bgBase.R, cr, blend);
                    }

                    buf[idx] = cb;
                    buf[idx + 1] = cg;
                    buf[idx + 2] = cr;
                }
            }
        }

        private static bool IsClearTypeFringeSlice(byte[] origRow, int rx, int rr, int x, byte r, byte g, byte b, int lum)
        {
            bool isMonotonicSubpixel = (r >= g && g >= b) || (b >= g && g >= r) || lum >= 125;
            if (!isMonotonicSubpixel)
            {
                return false;
            }

            if (x > rx && IsDarkerNeutral(origRow, x - 1, lum)) return true;
            if (x + 1 < rr && IsDarkerNeutral(origRow, x + 1, lum)) return true;
            return false;
        }

        private static bool IsDarkerNeutral(byte[] origRow, int nx, int centerLum)
        {
            int idx = nx * 4;
            byte b = origRow[idx];
            byte g = origRow[idx + 1];
            byte r = origRow[idx + 2];
            int max = r > g ? (r > b ? r : b) : (g > b ? g : b);
            int min = r < g ? (r < b ? r : b) : (g < b ? g : b);
            if ((max - min) >= 20) return false;
            int lum = (r * 299 + g * 587 + b * 114) / 1000;
            return lum < centerLum - 12;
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

            int primLum = ControlsThemer.GetLuminance(p.TextPrimary);
            Color peakText = primLum < 232
                ? CanvasDarkModeHook.LerpColor(p.TextPrimary, Color.White, 0.25f)
                : p.TextPrimary;

            Color subtleGrid = CanvasDarkModeHook.LerpColor(p.BgBase, p.Border, 0.48f);

            int[] xs = new int[] { 0, 40, 110, 165, 206, 232, 245, 251, 255 };
            Color[] cs = new Color[]
            {
                peakText,
                p.TextPrimary,
                p.TextSecondary,
                p.TextMuted,
                p.Border,
                subtleGrid,
                subtleGrid,
                p.BgBase,
                p.BgBase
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
            if (t == null) return null;
            lock (OnPaintCache)
            {
                MethodInfo cached;
                if (OnPaintCache.TryGetValue(t, out cached))
                {
                    return cached;
                }
                Type cur = t;
                while (cur != null)
                {
                    MethodInfo mi = cur.GetMethod(
                        "OnPaint",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly,
                        null,
                        new Type[] { typeof(PaintEventArgs) },
                        null);
                    if (mi != null)
                    {
                        OnPaintCache[t] = mi;
                        return mi;
                    }
                    cur = cur.BaseType;
                }
                OnPaintCache[t] = null;
                return null;
            }
        }
    }
}
