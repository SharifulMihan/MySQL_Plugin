using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace MySQLDarkTheme.Engine
{
    internal sealed class DarkColorTable : ProfessionalColorTable
    {
        private readonly ThemePalette _p;

        public DarkColorTable(ThemePalette palette)
        {
            _p = palette;
            UseSystemColors = false;
        }

        public override Color MenuStripGradientBegin { get { return _p.BgSurface; } }
        public override Color MenuStripGradientEnd { get { return _p.BgSurface; } }

        public override Color ToolStripGradientBegin { get { return _p.BgSurface; } }
        public override Color ToolStripGradientMiddle { get { return _p.BgSurface; } }
        public override Color ToolStripGradientEnd { get { return _p.BgSurface; } }
        public override Color ToolStripBorder { get { return _p.Border; } }
        public override Color ToolStripContentPanelGradientBegin { get { return _p.BgBase; } }
        public override Color ToolStripContentPanelGradientEnd { get { return _p.BgBase; } }
        public override Color ToolStripPanelGradientBegin { get { return _p.BgSurface; } }
        public override Color ToolStripPanelGradientEnd { get { return _p.BgSurface; } }

        public override Color ToolStripDropDownBackground { get { return _p.BgElevated; } }
        public override Color MenuBorder { get { return _p.Border; } }
        public override Color MenuItemBorder { get { return _p.BorderFocused; } }
        public override Color MenuItemSelected { get { return _p.BgHover; } }
        public override Color MenuItemSelectedGradientBegin { get { return _p.BgHover; } }
        public override Color MenuItemSelectedGradientEnd { get { return _p.BgHover; } }
        public override Color MenuItemPressedGradientBegin { get { return _p.BgElevated; } }
        public override Color MenuItemPressedGradientMiddle { get { return _p.BgElevated; } }
        public override Color MenuItemPressedGradientEnd { get { return _p.BgElevated; } }

        public override Color ImageMarginGradientBegin { get { return _p.BgSurface; } }
        public override Color ImageMarginGradientMiddle { get { return _p.BgSurface; } }
        public override Color ImageMarginGradientEnd { get { return _p.BgSurface; } }

        public override Color SeparatorDark { get { return _p.Border; } }
        public override Color SeparatorLight { get { return _p.BgSurface; } }

        public override Color ButtonSelectedHighlight { get { return _p.BgHover; } }
        public override Color ButtonSelectedHighlightBorder { get { return _p.BorderFocused; } }
        public override Color ButtonSelectedBorder { get { return _p.BorderFocused; } }
        public override Color ButtonSelectedGradientBegin { get { return _p.BgHover; } }
        public override Color ButtonSelectedGradientMiddle { get { return _p.BgHover; } }
        public override Color ButtonSelectedGradientEnd { get { return _p.BgHover; } }

        public override Color ButtonPressedHighlight { get { return _p.BgSelected; } }
        public override Color ButtonPressedHighlightBorder { get { return _p.Accent; } }
        public override Color ButtonPressedBorder { get { return _p.Accent; } }
        public override Color ButtonPressedGradientBegin { get { return _p.BgSelected; } }
        public override Color ButtonPressedGradientMiddle { get { return _p.BgSelected; } }
        public override Color ButtonPressedGradientEnd { get { return _p.BgSelected; } }

        public override Color ButtonCheckedHighlight { get { return _p.BgSelected; } }
        public override Color ButtonCheckedHighlightBorder { get { return _p.Accent; } }
        public override Color ButtonCheckedGradientBegin { get { return _p.BgSelected; } }
        public override Color ButtonCheckedGradientMiddle { get { return _p.BgSelected; } }
        public override Color ButtonCheckedGradientEnd { get { return _p.BgSelected; } }

        public override Color CheckBackground { get { return _p.BgSelected; } }
        public override Color CheckSelectedBackground { get { return _p.Accent; } }
        public override Color CheckPressedBackground { get { return _p.Accent; } }

        public override Color GripDark { get { return _p.Border; } }
        public override Color GripLight { get { return _p.BgSurface; } }

        public override Color OverflowButtonGradientBegin { get { return _p.BgSurface; } }
        public override Color OverflowButtonGradientMiddle { get { return _p.BgSurface; } }
        public override Color OverflowButtonGradientEnd { get { return _p.BgSurface; } }

        public override Color StatusStripGradientBegin { get { return _p.BgBase; } }
        public override Color StatusStripGradientEnd { get { return _p.BgBase; } }
    }

    internal sealed class DarkToolStripRenderer : ToolStripProfessionalRenderer, IDisposable
    {
        private readonly ThemePalette _p;
        private readonly bool _boostIcons;
        private readonly Dictionary<Image, Bitmap> _iconCache = new Dictionary<Image, Bitmap>();
        private readonly Dictionary<Image, Bitmap> _bgIconCache = new Dictionary<Image, Bitmap>();

        public DarkToolStripRenderer(ThemePalette palette, bool boostIcons)
            : base(new DarkColorTable(palette))
        {
            _p = palette;
            _boostIcons = boostIcons;
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            Color bg = _p.BgSurface;
            if (e.ToolStrip is ToolStripDropDown)
            {
                bg = _p.BgElevated;
            }
            else if (e.ToolStrip is StatusStrip)
            {
                bg = _p.BgBase;
            }
            using (SolidBrush b = new SolidBrush(bg))
            {
                e.Graphics.FillRectangle(b, e.AffectedBounds);
            }
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is ToolStripDropDown)
            {
                using (Pen pen = new Pen(_p.Border))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
                }
            }
            else
            {
                using (Pen pen = new Pen(_p.Border))
                {
                    e.Graphics.DrawLine(pen, 0, e.ToolStrip.Height - 1, e.ToolStrip.Width, e.ToolStrip.Height - 1);
                }
            }
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Rectangle rect = new Rectangle(2, 1, e.Item.Width - 4, e.Item.Height - 2);
            if (!e.Item.IsOnDropDown)
            {
                rect = new Rectangle(1, 1, e.Item.Width - 2, e.Item.Height - 2);
            }

            if (e.Item.Pressed && !e.Item.IsOnDropDown)
            {
                using (SolidBrush b = new SolidBrush(_p.BgElevated))
                {
                    e.Graphics.FillRectangle(b, rect);
                }
                using (Pen p = new Pen(_p.Border))
                {
                    e.Graphics.DrawRectangle(p, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
                }
            }
            else if (e.Item.Selected && e.Item.Enabled)
            {
                using (SolidBrush b = new SolidBrush(_p.BgHover))
                {
                    e.Graphics.FillRectangle(b, rect);
                }
            }
        }

        protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.BackgroundImage != null)
            {
                Rectangle bgRect = new Rectangle(1, 1, e.Item.Width - 2, e.Item.Height - 2);
                if (e.Item.Pressed)
                {
                    using (SolidBrush b = new SolidBrush(_p.BgElevated))
                    {
                        e.Graphics.FillRectangle(b, bgRect);
                    }
                    using (Pen p = new Pen(_p.BorderFocused))
                    {
                        e.Graphics.DrawRectangle(p, bgRect.X, bgRect.Y, bgRect.Width - 1, bgRect.Height - 1);
                    }
                }
                else if (e.Item.Selected && e.Item.Enabled)
                {
                    using (SolidBrush b = new SolidBrush(_p.BgHover))
                    {
                        e.Graphics.FillRectangle(b, bgRect);
                    }
                    using (Pen p = new Pen(_p.Border))
                    {
                        e.Graphics.DrawRectangle(p, bgRect.X, bgRect.Y, bgRect.Width - 1, bgRect.Height - 1);
                    }
                }

                Bitmap bgBmp = GetOrCreateDarkBackgroundIcon(e.Item.BackgroundImage);
                if (bgBmp != null)
                {
                    int w = bgBmp.Width;
                    int h = bgBmp.Height;
                    if (w <= e.Item.Width && h <= e.Item.Height)
                    {
                        int x = (e.Item.Width - w) / 2;
                        int y = (e.Item.Height - h) / 2;
                        e.Graphics.DrawImage(bgBmp, x, y, w, h);
                    }
                    else
                    {
                        e.Graphics.DrawImage(bgBmp, new Rectangle(0, 0, e.Item.Width, e.Item.Height));
                    }
                }
                else
                {
                    e.Graphics.DrawImageUnscaledAndClipped(e.Item.BackgroundImage, new Rectangle(0, 0, e.Item.Width, e.Item.Height));
                }
                return;
            }

            ToolStripButton btn = e.Item as ToolStripButton;
            bool isChecked = (btn != null && btn.Checked);
            Rectangle rect = new Rectangle(1, 1, e.Item.Width - 2, e.Item.Height - 2);

            if (e.Item.Pressed || isChecked)
            {
                using (SolidBrush b = new SolidBrush(_p.BgSelected))
                {
                    e.Graphics.FillRectangle(b, rect);
                }
                using (Pen p = new Pen(_p.BorderFocused))
                {
                    e.Graphics.DrawRectangle(p, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
                }
            }
            else if (e.Item.Selected && e.Item.Enabled)
            {
                using (SolidBrush b = new SolidBrush(_p.BgHover))
                {
                    e.Graphics.FillRectangle(b, rect);
                }
                using (Pen p = new Pen(_p.Border))
                {
                    e.Graphics.DrawRectangle(p, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
                }
            }
        }

        protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e)
        {
            OnRenderButtonBackground(e);
        }

        protected override void OnRenderSplitButtonBackground(ToolStripItemRenderEventArgs e)
        {
            OnRenderButtonBackground(e);
            ToolStripSplitButton sb = e.Item as ToolStripSplitButton;
            if (sb != null)
            {
                DrawArrow(new ToolStripArrowRenderEventArgs(
                    e.Graphics,
                    sb,
                    sb.DropDownButtonBounds,
                    _p.TextSecondary,
                    ArrowDirection.Down));
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (e.Item != null && string.Equals(e.Item.Tag as string, "MySQLDarkTheme_Brand", StringComparison.Ordinal))
            {
                e.TextColor = _p.Accent;
                base.OnRenderItemText(e);
                return;
            }
            e.TextColor = e.Item.Enabled ? _p.TextPrimary : _p.TextMuted;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            if (e.Item != null)
            {
                e.ArrowColor = e.Item.Enabled ? _p.TextSecondary : _p.TextMuted;
            }
            base.OnRenderArrow(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (Pen pen = new Pen(_p.Border))
            {
                if (e.Vertical)
                {
                    int x = e.Item.Width / 2;
                    e.Graphics.DrawLine(pen, x, 4, x, e.Item.Height - 5);
                }
                else
                {
                    int y = e.Item.Height / 2;
                    e.Graphics.DrawLine(pen, 6, y, e.Item.Width - 6, y);
                }
            }
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Rectangle r = new Rectangle(e.ImageRectangle.Left - 2, e.ImageRectangle.Top - 2,
                e.ImageRectangle.Width + 4, e.ImageRectangle.Height + 4);
            using (SolidBrush b = new SolidBrush(_p.BgSelected))
            {
                e.Graphics.FillRectangle(b, r);
            }
            using (Pen p = new Pen(_p.Accent))
            {
                e.Graphics.DrawRectangle(p, r);
            }
            using (Pen checkPen = new Pen(_p.AccentText, 2f))
            {
                checkPen.StartCap = LineCap.Round;
                checkPen.EndCap = LineCap.Round;
                int x = e.ImageRectangle.Left;
                int y = e.ImageRectangle.Top;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.DrawLines(checkPen, new Point[]
                {
                    new Point(x + 3, y + 8),
                    new Point(x + 6, y + 11),
                    new Point(x + 12, y + 4)
                });
            }
        }

        protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
        {
            if (!_boostIcons || e.Image == null || !e.Item.Enabled)
            {
                base.OnRenderItemImage(e);
                return;
            }

            Bitmap lifted = GetOrCreateLiftedIcon(e.Image);
            if (lifted != null)
            {
                e.Graphics.DrawImage(lifted, e.ImageRectangle);
            }
            else
            {
                base.OnRenderItemImage(e);
            }
        }

        private Bitmap GetOrCreateLiftedIcon(Image src)
        {
            Bitmap cached;
            if (_iconCache.TryGetValue(src, out cached))
            {
                return cached;
            }

            try
            {
                Bitmap bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.DrawImage(src, 0, 0, src.Width, src.Height);
                }

                // Remap dark neutral strokes (black/dark gray icons) to light neutral strokes
                // while preserving colorful saturated accents (blue/yellow/green/red).
                Color targetLight = _p.TextPrimary;
                for (int y = 0; y < bmp.Height; y++)
                {
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        Color px = bmp.GetPixel(x, y);
                        if (px.A < 16)
                        {
                            continue;
                        }
                        int max = Math.Max(px.R, Math.Max(px.G, px.B));
                        int min = Math.Min(px.R, Math.Min(px.G, px.B));
                        int delta = max - min;
                        int lum = (px.R * 299 + px.G * 587 + px.B * 114) / 1000;

                        // Dark neutral or slightly tinted dark stroke
                        if (delta < 36 && lum < 135)
                        {
                            float factor = 1.0f - (lum / 135.0f) * 0.35f;
                            int nr = ClampByte((int)(targetLight.R * factor));
                            int ng = ClampByte((int)(targetLight.G * factor));
                            int nb = ClampByte((int)(targetLight.B * factor));
                            bmp.SetPixel(x, y, Color.FromArgb(px.A, nr, ng, nb));
                        }
                        else if (lum < 75 && delta >= 36)
                        {
                            // Gently brighten very dark colored accents so they remain visible on dark bg
                            int nr = ClampByte(px.R + 45);
                            int ng = ClampByte(px.G + 45);
                            int nb = ClampByte(px.B + 45);
                            bmp.SetPixel(x, y, Color.FromArgb(px.A, nr, ng, nb));
                        }
                    }
                }

                _iconCache[src] = bmp;
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        private Bitmap GetOrCreateDarkBackgroundIcon(Image src)
        {
            Bitmap cached;
            if (_bgIconCache.TryGetValue(src, out cached))
            {
                return cached;
            }

            try
            {
                Bitmap bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.DrawImage(src, 0, 0, src.Width, src.Height);
                }

                Color innerPane = _p.BgBase;
                Color offStroke = _p.TextSecondary;
                for (int y = 0; y < bmp.Height; y++)
                {
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        Color px = bmp.GetPixel(x, y);
                        if (px.A < 16)
                        {
                            continue;
                        }
                        int max = Math.Max(px.R, Math.Max(px.G, px.B));
                        int min = Math.Min(px.R, Math.Min(px.G, px.B));
                        int delta = max - min;
                        int lum = (px.R * 299 + px.G * 587 + px.B * 114) / 1000;

                        if (delta < 20 && lum > 230)
                        {
                            // Remap pure white inner pane of toggle icons to dark surface
                            bmp.SetPixel(x, y, Color.FromArgb(px.A, innerPane.R, innerPane.G, innerPane.B));
                        }
                        else if (delta < 36 && lum < 135)
                        {
                            // Remap dark neutral strokes (OFF state) to readable light gray
                            bmp.SetPixel(x, y, Color.FromArgb(px.A, offStroke.R, offStroke.G, offStroke.B));
                        }
                        else if (lum < 75 && delta >= 36)
                        {
                            int nr = ClampByte(px.R + 45);
                            int ng = ClampByte(px.G + 45);
                            int nb = ClampByte(px.B + 45);
                            bmp.SetPixel(x, y, Color.FromArgb(px.A, nr, ng, nb));
                        }
                    }
                }

                _bgIconCache[src] = bmp;
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        private static int ClampByte(int v)
        {
            if (v < 0) return 0;
            if (v > 255) return 255;
            return v;
        }

        public void Dispose()
        {
            foreach (Bitmap bmp in _iconCache.Values)
            {
                if (bmp != null)
                {
                    bmp.Dispose();
                }
            }
            _iconCache.Clear();

            foreach (Bitmap bmp in _bgIconCache.Values)
            {
                if (bmp != null)
                {
                    bmp.Dispose();
                }
            }
            _bgIconCache.Clear();
        }
    }
}
