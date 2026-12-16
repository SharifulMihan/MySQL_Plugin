using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MySQLDarkTheme.Engine
{
    internal sealed class CanvasDarkModeHook : NativeWindow
    {
        private const int WM_PAINT = 0x000F;
        private const int WM_ERASEBKGND = 0x0014;
        private const int SRCCOPY = 0x00CC0020;

        private const int BlockSize = 8;
        private const byte BlockEmpty = 0;
        private const byte BlockSeed = 1;
        private const byte BlockKept = 2;
        private const byte BlockOutside = 3;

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

        private static readonly ConditionalWeakTable<Control, CanvasDarkModeHook> Hooks =
            new ConditionalWeakTable<Control, CanvasDarkModeHook>();

        private static ThemePalette _activePalette;
        private static bool _darkEnabled;
        private static Type _cachedCanvasType;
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
        private byte[] _blockState;
        private byte[] _pixelProt;
        private int[] _bfsQueue;

        public static void SetState(ThemePalette palette, bool enabled)
        {
            _activePalette = palette;
            _darkEnabled = enabled;
        }

        public static void Attach(Control c)
        {
            if (c == null || c.IsDisposed) return;
            CanvasDarkModeHook existing;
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
                CanvasDarkModeHook hook = new CanvasDarkModeHook(c);
                Hooks.Add(c, hook);
            }
            catch (Exception ex)
            {
                Logger.Error("CanvasDarkModeHook.Attach failed", ex);
            }
        }

        private CanvasDarkModeHook(Control control)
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
                    if (PaintDarkCanvas())
                    {
                        m.Result = IntPtr.Zero;
                        return;
                    }
                }
            }
            base.WndProc(ref m);
        }

        private bool PaintDarkCanvas()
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
                bmi.bmiHeader.biHeight = -h; // top-down DIB
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                bmi.bmiHeader.biCompression = 0; // BI_RGB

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
                int pixelCount = w * h;
                int bw = (w + 7) >> 3;
                int bh = (h + 7) >> 3;
                int blockCount = bw * bh;

                if (_pixelBuffer == null || _pixelBuffer.Length < byteCount)
                {
                    _pixelBuffer = new byte[byteCount];
                }
                if (_origRow == null || _origRow.Length < stride)
                {
                    _origRow = new byte[stride];
                }
                if (_blockState == null || _blockState.Length < blockCount)
                {
                    _blockState = new byte[blockCount];
                }
                if (_pixelProt == null || _pixelProt.Length < pixelCount)
                {
                    _pixelProt = new byte[pixelCount];
                }
                int queueNeeded = Math.Max(blockCount, pixelCount);
                if (_bfsQueue == null || _bfsQueue.Length < queueNeeded)
                {
                    _bfsQueue = new int[queueNeeded];
                }

                // Clear DIB to opaque white so Cairo draws onto a known neutral background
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
                RemapPixels(_pixelBuffer, w, h, _activePalette, _origRow, _blockState, _pixelProt, _bfsQueue);
                Marshal.Copy(_pixelBuffer, 0, bits, byteCount);

                BitBlt(hdc, 0, 0, w, h, memDc, 0, 0, SRCCOPY);
                return true;
            }
            catch (Exception ex)
            {
                Logger.Error("CanvasDarkModeHook.PaintDarkCanvas failed", ex);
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
            int stride = w * 4;
            int pixelCount = w * h;
            int bw = (w + 7) >> 3;
            int bh = (h + 7) >> 3;
            int blockCount = bw * bh;
            byte[] origRow = new byte[stride];
            byte[] blockState = new byte[blockCount];
            byte[] pixelProt = new byte[pixelCount];
            int[] bfsQueue = new int[Math.Max(blockCount, pixelCount)];
            RemapPixels(buf, w, h, p, origRow, blockState, pixelProt, bfsQueue);
        }

        internal static void RemapPixels(
            byte[] buf,
            int w,
            int h,
            ThemePalette p,
            byte[] origRow,
            byte[] blockState,
            byte[] pixelProt,
            int[] bfsQueue)
        {
            if (buf == null || p == null || w <= 0 || h <= 0) return;

            byte[] lutR, lutG, lutB;
            GetNeutralLuts(p, out lutR, out lutG, out lutB);

            BuildBannerProtectionMask(buf, w, h, blockState, pixelProt, bfsQueue);

            Color bgBase = p.BgBase;
            int bgMax = Math.Max(bgBase.R, Math.Max(bgBase.G, bgBase.B));
            int bgMin = Math.Min(bgBase.R, Math.Min(bgBase.G, bgBase.B));
            float lBg = (bgMax + bgMin) / 510.0f;

            int stride = w * 4;
            for (int y = 0; y < h; y++)
            {
                int rowOff = y * stride;
                int protOff = y * w;
                Buffer.BlockCopy(buf, rowOff, origRow, 0, stride);

                for (int x = 0; x < w; x++)
                {
                    if (pixelProt[protOff + x] != 0)
                    {
                        continue;
                    }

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
                    if (IsClearTypeNeutralFringe(origRow, w, x, r, g, b, lum))
                    {
                        buf[idx] = lutB[b];
                        buf[idx + 1] = lutG[g];
                        buf[idx + 2] = lutR[r];
                        continue;
                    }

                    float hue, sat, light;
                    RgbToHsl(r, g, b, out hue, out sat, out light);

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
                    HslToRgb(hue, sEff, lDark, out cr, out cg, out cb);

                    if (t < 0.22f)
                    {
                        float blend = t / 0.22f;
                        cb = LerpByte(bgBase.B, cb, blend);
                        cg = LerpByte(bgBase.G, cg, blend);
                        cr = LerpByte(bgBase.R, cr, blend);
                    }

                    buf[idx] = cb;
                    buf[idx + 1] = cg;
                    buf[idx + 2] = cr;
                }
            }
        }

        private static void BuildBannerProtectionMask(
            byte[] buf,
            int w,
            int h,
            byte[] blockState,
            byte[] pixelProt,
            int[] bfsQueue)
        {
            int stride = w * 4;
            int bw = (w + BlockSize - 1) >> 3;
            int bh = (h + BlockSize - 1) >> 3;
            int blockCount = bw * bh;
            Array.Clear(blockState, 0, blockCount);

            // Step 1: Classify 8x8 macro-blocks that are >=50% saturated non-white banner pixels
            for (int by = 0; by < bh; by++)
            {
                int yStart = by << 3;
                int yEnd = Math.Min(h, yStart + BlockSize);
                int bhPx = yEnd - yStart;
                for (int bx = 0; bx < bw; bx++)
                {
                    int xStart = bx << 3;
                    int xEnd = Math.Min(w, xStart + BlockSize);
                    int totalPx = bhPx * (xEnd - xStart);
                    int colored = 0;

                    for (int y = yStart; y < yEnd; y++)
                    {
                        int rowOff = y * stride;
                        for (int x = xStart; x < xEnd; x++)
                        {
                            int idx = rowOff + x * 4;
                            byte b = buf[idx];
                            byte g = buf[idx + 1];
                            byte r = buf[idx + 2];
                            if (IsBannerColorPixel(r, g, b))
                            {
                                colored++;
                            }
                        }
                    }

                    if (colored * 2 >= totalPx)
                    {
                        blockState[by * bw + bx] = BlockSeed;
                    }
                }
            }

            // Step 2: 4-connected component filter on Seed blocks
            for (int i = 0; i < blockCount; i++)
            {
                if (blockState[i] != BlockSeed)
                {
                    continue;
                }

                int qHead = 0;
                int qTail = 0;
                bfsQueue[qTail++] = i;
                blockState[i] = BlockKept;

                int minBx = i % bw;
                int maxBx = minBx;
                int minBy = i / bw;
                int maxBy = minBy;

                while (qHead < qTail)
                {
                    int cur = bfsQueue[qHead++];
                    int cx = cur % bw;
                    int cy = cur / bw;
                    if (cx < minBx) minBx = cx;
                    if (cx > maxBx) maxBx = cx;
                    if (cy < minBy) minBy = cy;
                    if (cy > maxBy) maxBy = cy;

                    if (cx > 0 && blockState[cur - 1] == BlockSeed)
                    {
                        blockState[cur - 1] = BlockKept;
                        bfsQueue[qTail++] = cur - 1;
                    }
                    if (cx + 1 < bw && blockState[cur + 1] == BlockSeed)
                    {
                        blockState[cur + 1] = BlockKept;
                        bfsQueue[qTail++] = cur + 1;
                    }
                    if (cy > 0 && blockState[cur - bw] == BlockSeed)
                    {
                        blockState[cur - bw] = BlockKept;
                        bfsQueue[qTail++] = cur - bw;
                    }
                    if (cy + 1 < bh && blockState[cur + bw] == BlockSeed)
                    {
                        blockState[cur + bw] = BlockKept;
                        bfsQueue[qTail++] = cur + bw;
                    }
                }

                bool keep = qTail >= 12 && (maxBx - minBx + 1) >= 3 && (maxBy - minBy + 1) >= 3;
                if (!keep)
                {
                    for (int k = 0; k < qTail; k++)
                    {
                        blockState[bfsQueue[k]] = BlockEmpty;
                    }
                }
            }

            // Step 3: Flood-fill Outside blocks from image border so interior holes (text/icons inside banners) become Kept
            int outHead = 0;
            int outTail = 0;
            for (int bx = 0; bx < bw; bx++)
            {
                int topIdx = bx;
                if (blockState[topIdx] != BlockKept && blockState[topIdx] != BlockOutside)
                {
                    blockState[topIdx] = BlockOutside;
                    bfsQueue[outTail++] = topIdx;
                }
                int botIdx = (bh - 1) * bw + bx;
                if (blockState[botIdx] != BlockKept && blockState[botIdx] != BlockOutside)
                {
                    blockState[botIdx] = BlockOutside;
                    bfsQueue[outTail++] = botIdx;
                }
            }
            for (int by = 1; by < bh - 1; by++)
            {
                int leftIdx = by * bw;
                if (blockState[leftIdx] != BlockKept && blockState[leftIdx] != BlockOutside)
                {
                    blockState[leftIdx] = BlockOutside;
                    bfsQueue[outTail++] = leftIdx;
                }
                int rightIdx = by * bw + (bw - 1);
                if (blockState[rightIdx] != BlockKept && blockState[rightIdx] != BlockOutside)
                {
                    blockState[rightIdx] = BlockOutside;
                    bfsQueue[outTail++] = rightIdx;
                }
            }

            while (outHead < outTail)
            {
                int cur = bfsQueue[outHead++];
                int cx = cur % bw;
                int cy = cur / bw;

                if (cx > 0 && blockState[cur - 1] == BlockEmpty)
                {
                    blockState[cur - 1] = BlockOutside;
                    bfsQueue[outTail++] = cur - 1;
                }
                if (cx + 1 < bw && blockState[cur + 1] == BlockEmpty)
                {
                    blockState[cur + 1] = BlockOutside;
                    bfsQueue[outTail++] = cur + 1;
                }
                if (cy > 0 && blockState[cur - bw] == BlockEmpty)
                {
                    blockState[cur - bw] = BlockOutside;
                    bfsQueue[outTail++] = cur - bw;
                }
                if (cy + 1 < bh && blockState[cur + bw] == BlockEmpty)
                {
                    blockState[cur + bw] = BlockOutside;
                    bfsQueue[outTail++] = cur + bw;
                }
            }

            for (int i = 0; i < blockCount; i++)
            {
                if (blockState[i] == BlockEmpty)
                {
                    blockState[i] = BlockKept;
                }
            }

            // Step 4: Expand Kept blocks to pixel mask
            for (int y = 0; y < h; y++)
            {
                int blockRowOff = (y >> 3) * bw;
                int pOff = y * w;
                for (int x = 0; x < w; x++)
                {
                    pixelProt[pOff + x] = blockState[blockRowOff + (x >> 3)] == BlockKept ? (byte)1 : (byte)0;
                }
            }

            // Step 5: Boundary pixel BFS refinement (clears rounded outer corners & pointer notches up to 24px deep)
            int pxHead = 0;
            int pxTail = 0;
            for (int by = 0; by < bh; by++)
            {
                int bRow = by * bw;
                int yStart = by << 3;
                int yEnd = Math.Min(h, yStart + BlockSize);
                for (int bx = 0; bx < bw; bx++)
                {
                    int bIdx = bRow + bx;
                    if (blockState[bIdx] != BlockKept)
                    {
                        continue;
                    }

                    bool isBoundaryBlock =
                        bx == 0 || bx == bw - 1 || by == 0 || by == bh - 1 ||
                        blockState[bIdx - 1] != BlockKept ||
                        blockState[bIdx + 1] != BlockKept ||
                        blockState[bIdx - bw] != BlockKept ||
                        blockState[bIdx + bw] != BlockKept;

                    if (!isBoundaryBlock)
                    {
                        continue;
                    }

                    int xStart = bx << 3;
                    int xEnd = Math.Min(w, xStart + BlockSize);
                    for (int y = yStart; y < yEnd; y++)
                    {
                        int pOff = y * w;
                        int rowOff = y * stride;
                        for (int x = xStart; x < xEnd; x++)
                        {
                            int pIdx = pOff + x;
                            if (pixelProt[pIdx] == 0)
                            {
                                continue;
                            }

                            bool onOuterEdge =
                                x == 0 || x == w - 1 || y == 0 || y == h - 1 ||
                                pixelProt[pIdx - 1] == 0 ||
                                pixelProt[pIdx + 1] == 0 ||
                                pixelProt[pIdx - w] == 0 ||
                                pixelProt[pIdx + w] == 0;

                            if (!onOuterEdge)
                            {
                                continue;
                            }

                            int cIdx = rowOff + x * 4;
                            byte b = buf[cIdx];
                            byte g = buf[cIdx + 1];
                            byte r = buf[cIdx + 2];
                            int max = r > g ? (r > b ? r : b) : (g > b ? g : b);
                            int min = r < g ? (r < b ? r : b) : (g < b ? g : b);
                            int lum = (r * 299 + g * 587 + b * 114) / 1000;
                            if ((max - min) < 18 && lum >= 220)
                            {
                                pixelProt[pIdx] = 0;
                                bfsQueue[pxTail++] = pIdx;
                            }
                        }
                    }
                }
            }

            const int maxDepth = 24;
            for (int depth = 0; depth < maxDepth && pxHead < pxTail; depth++)
            {
                int levelEnd = pxTail;
                while (pxHead < levelEnd)
                {
                    int cur = bfsQueue[pxHead++];
                    int cx = cur % w;
                    int cy = cur / w;

                    if (cx > 0) TryClearBoundaryPixel(buf, pixelProt, bfsQueue, ref pxTail, cur - 1);
                    if (cx + 1 < w) TryClearBoundaryPixel(buf, pixelProt, bfsQueue, ref pxTail, cur + 1);
                    if (cy > 0) TryClearBoundaryPixel(buf, pixelProt, bfsQueue, ref pxTail, cur - w);
                    if (cy + 1 < h) TryClearBoundaryPixel(buf, pixelProt, bfsQueue, ref pxTail, cur + w);
                }
            }
        }

        private static void TryClearBoundaryPixel(
            byte[] buf,
            byte[] pixelProt,
            int[] bfsQueue,
            ref int pxTail,
            int nIdx)
        {
            if (pixelProt[nIdx] == 0)
            {
                return;
            }
            int cIdx = nIdx * 4;
            byte b = buf[cIdx];
            byte g = buf[cIdx + 1];
            byte r = buf[cIdx + 2];
            int max = r > g ? (r > b ? r : b) : (g > b ? g : b);
            int min = r < g ? (r < b ? r : b) : (g < b ? g : b);
            int lum = (r * 299 + g * 587 + b * 114) / 1000;
            if ((max - min) < 18 && lum >= 198)
            {
                pixelProt[nIdx] = 0;
                bfsQueue[pxTail++] = nIdx;
            }
        }

        private static bool IsBannerColorPixel(byte r, byte g, byte b)
        {
            int max = r > g ? (r > b ? r : b) : (g > b ? g : b);
            if (max == 0) return false;
            int min = r < g ? (r < b ? r : b) : (g < b ? g : b);
            int delta = max - min;
            if (delta < 16) return false;
            int lum = (r * 299 + g * 587 + b * 114) / 1000;
            return lum <= 218 && (delta * 255 >= max * 28);
        }

        internal static bool IsClearTypeNeutralFringe(byte[] origRow, int w, int x, byte r, byte g, byte b, int lum)
        {
            int x0 = x - 2;
            if (x0 < 0) x0 = 0;
            int x1 = x + 2;
            if (x1 >= w) x1 = w - 1;

            int sumR = 0;
            int sumG = 0;
            int sumB = 0;
            int count = x1 - x0 + 1;
            for (int nx = x0; nx <= x1; nx++)
            {
                int idx = nx * 4;
                sumB += origRow[idx];
                sumG += origRow[idx + 1];
                sumR += origRow[idx + 2];
            }

            int avgR = sumR / count;
            int avgG = sumG / count;
            int avgB = sumB / count;
            int maxAvg = avgR > avgG ? (avgR > avgB ? avgR : avgB) : (avgG > avgB ? avgG : avgB);
            int minAvg = avgR < avgG ? (avgR < avgB ? avgR : avgB) : (avgG < avgB ? avgG : avgB);
            if ((maxAvg - minAvg) < 18)
            {
                return true;
            }

            bool isMonotonicSubpixel = (r >= g && g >= b) || (b >= g && g >= r) || lum >= 125;
            if (!isMonotonicSubpixel)
            {
                return false;
            }

            if (x > 0 && IsDarkerNeutralNeighbor(origRow, x - 1, lum))
            {
                return true;
            }
            if (x + 1 < w && IsDarkerNeutralNeighbor(origRow, x + 1, lum))
            {
                return true;
            }
            return false;
        }

        private static bool IsDarkerNeutralNeighbor(byte[] origRow, int nx, int centerLum)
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

            int primLum = (p.TextPrimary.R * 299 + p.TextPrimary.G * 587 + p.TextPrimary.B * 114) / 1000;
            Color peakText = primLum < 232
                ? LerpColor(p.TextPrimary, Color.White, 0.25f)
                : p.TextPrimary;

            Color mutedIcon = p.TextMuted;
            int mutedLum = (mutedIcon.R * 299 + mutedIcon.G * 587 + mutedIcon.B * 114) / 1000;
            if (mutedLum < 126 && primLum > mutedLum)
            {
                float lift = (float)(126 - mutedLum) / (primLum - mutedLum);
                if (lift > 0.65f) lift = 0.65f;
                mutedIcon = LerpColor(mutedIcon, p.TextPrimary, lift);
            }

            int[] xs = new int[] { 0, 40, 105, 160, 206, 236, 241, 248, 255 };
            Color[] cs = new Color[]
            {
                peakText,
                p.TextPrimary,
                p.TextSecondary,
                mutedIcon,
                p.Border,
                p.BgElevated,
                p.BgElevated,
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
                    lutR[v] = LerpByte(c0.R, c1.R, t);
                    lutG[v] = LerpByte(c0.G, c1.G, t);
                    lutB[v] = LerpByte(c0.B, c1.B, t);
                }
            }
        }

        internal static Color LerpColor(Color a, Color b, float t)
        {
            return Color.FromArgb(
                LerpByte(a.R, b.R, t),
                LerpByte(a.G, b.G, t),
                LerpByte(a.B, b.B, t));
        }

        internal static void RgbToHsl(byte r, byte g, byte b, out float h, out float s, out float l)
        {
            float rf = r / 255.0f;
            float gf = g / 255.0f;
            float bf = b / 255.0f;

            float max = rf > gf ? (rf > bf ? rf : bf) : (gf > bf ? gf : bf);
            float min = rf < gf ? (rf < bf ? rf : bf) : (gf < bf ? gf : bf);
            l = (max + min) * 0.5f;

            float d = max - min;
            if (d < 1e-6f)
            {
                h = 0.0f;
                s = 0.0f;
                return;
            }

            s = l > 0.5f ? d / (2.0f - max - min) : d / (max + min);

            if (max == rf)
            {
                h = (gf - bf) / d + (gf < bf ? 6.0f : 0.0f);
            }
            else if (max == gf)
            {
                h = (bf - rf) / d + 2.0f;
            }
            else
            {
                h = (rf - gf) / d + 4.0f;
            }
            h /= 6.0f;
        }

        internal static void HslToRgb(float h, float s, float l, out byte r, out byte g, out byte b)
        {
            if (s <= 1e-6f)
            {
                byte gray = ClampByte((int)(l * 255.0f + 0.5f));
                r = gray;
                g = gray;
                b = gray;
                return;
            }

            float q = l < 0.5f ? l * (1.0f + s) : l + s - l * s;
            float p = 2.0f * l - q;
            r = ClampByte((int)(HueToRgb(p, q, h + 1.0f / 3.0f) * 255.0f + 0.5f));
            g = ClampByte((int)(HueToRgb(p, q, h) * 255.0f + 0.5f));
            b = ClampByte((int)(HueToRgb(p, q, h - 1.0f / 3.0f) * 255.0f + 0.5f));
        }

        private static float HueToRgb(float p, float q, float t)
        {
            if (t < 0.0f) t += 1.0f;
            if (t > 1.0f) t -= 1.0f;
            if (t < 1.0f / 6.0f) return p + (q - p) * 6.0f * t;
            if (t < 0.5f) return q;
            if (t < 2.0f / 3.0f) return p + (q - p) * (2.0f / 3.0f - t) * 6.0f;
            return p;
        }

        internal static byte LerpByte(byte a, byte b, float t)
        {
            int v = (int)(a + (b - a) * t + 0.5f);
            if (v < 0) return 0;
            if (v > 255) return 255;
            return (byte)v;
        }

        private static byte ClampByte(int v)
        {
            if (v < 0) return 0;
            if (v > 255) return 255;
            return (byte)v;
        }

        private static MethodInfo GetOnPaintMethod(Type t)
        {
            while (t != null)
            {
                if (string.Equals(t.FullName, "MySQL.Forms.CanvasControl", StringComparison.Ordinal))
                {
                    if (_cachedCanvasType == t && _cachedOnPaint != null)
                    {
                        return _cachedOnPaint;
                    }
                    _cachedCanvasType = t;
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
