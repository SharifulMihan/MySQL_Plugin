using System;
using System.Collections;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace MySQLDarkTheme.Engine
{
    /// <summary>
    /// Subclasses Aga.Controls.Tree.TreeViewAdv / MformsTree to repaint column headers
    /// with dark surface/text colors instead of light VisualStyle headers and SystemColors.ControlText.
    /// </summary>
    internal sealed class TreeViewAdvDarkHook : NativeWindow
    {
        private const int WM_PAINT = 0x000F;
        private const int WM_PRINTCLIENT = 0x0318;

        private static readonly ConditionalWeakTable<Control, TreeViewAdvDarkHook> Hooks =
            new ConditionalWeakTable<Control, TreeViewAdvDarkHook>();

        private static ThemePalette _activePalette;
        private static bool _darkEnabled;
        private static bool _loggedHeaderError;

        private static bool _propsResolved;
        private static PropertyInfo _useColumnsProp;
        private static PropertyInfo _showHeaderProp;
        private static PropertyInfo _headerHeightProp;
        private static PropertyInfo _offsetXProp;
        private static PropertyInfo _columnsProp;

        private static bool _colPropsResolved;
        private static PropertyInfo _colVisibleProp;
        private static PropertyInfo _colWidthProp;
        private static PropertyInfo _colHeaderProp;
        private static PropertyInfo _colAlignProp;
        private static PropertyInfo _colSortOrderProp;

        private readonly Control _tree;

        public static void SetState(ThemePalette palette, bool enabled)
        {
            _activePalette = palette;
            _darkEnabled = enabled;
        }

        public static void Attach(Control tree)
        {
            if (tree == null || tree.IsDisposed) return;
            TreeViewAdvDarkHook existing;
            if (Hooks.TryGetValue(tree, out existing))
            {
                if (tree.IsHandleCreated && existing.Handle != tree.Handle)
                {
                    existing.AssignHandle(tree.Handle);
                }
                return;
            }
            try
            {
                TreeViewAdvDarkHook hook = new TreeViewAdvDarkHook(tree);
                Hooks.Add(tree, hook);
                RedrawTree(tree);
            }
            catch (Exception ex)
            {
                Logger.Error("TreeViewAdvDarkHook.Attach failed", ex);
            }
        }

        private static void RedrawTree(Control tree)
        {
            if (tree == null || tree.IsDisposed || !tree.IsHandleCreated) return;
            try
            {
                tree.Invalidate(true);
                NativeDarkMode.RedrawWindow(tree.Handle, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0100);
            }
            catch
            {
            }
        }

        private TreeViewAdvDarkHook(Control tree)
        {
            _tree = tree;
            _tree.HandleCreated += OnHandleCreated;
            _tree.HandleDestroyed += OnHandleDestroyed;
            if (_tree.IsHandleCreated)
            {
                AssignHandle(_tree.Handle);
            }
        }

        private void OnHandleCreated(object sender, EventArgs e)
        {
            if (!_tree.IsDisposed && _tree.IsHandleCreated)
            {
                AssignHandle(_tree.Handle);
                if (_darkEnabled && _activePalette != null)
                {
                    RedrawTree(_tree);
                }
            }
        }

        private void OnHandleDestroyed(object sender, EventArgs e)
        {
            ReleaseHandle();
        }

        protected override void WndProc(ref Message m)
        {
            bool isPaint = (m.Msg == WM_PAINT || m.Msg == WM_PRINTCLIENT);
            IntPtr hdcParam = isPaint ? m.WParam : IntPtr.Zero;
            base.WndProc(ref m);

            if (isPaint && _darkEnabled && _activePalette != null && !_tree.IsDisposed && _tree.IsHandleCreated)
            {
                PaintDarkColumnHeaders(_activePalette, hdcParam);
            }
        }

        private void PaintDarkColumnHeaders(ThemePalette p, IntPtr hdcParam)
        {
            try
            {
                EnsureTreeProps(_tree.GetType());
                if (_useColumnsProp == null || _showHeaderProp == null || _headerHeightProp == null || _columnsProp == null)
                {
                    return;
                }

                bool useColumns = (bool)_useColumnsProp.GetValue(_tree, null);
                bool showHeader = (bool)_showHeaderProp.GetValue(_tree, null);
                if (!useColumns || !showHeader)
                {
                    return;
                }

                int headerH = (int)_headerHeightProp.GetValue(_tree, null);
                int w = _tree.ClientSize.Width;
                if (headerH <= 0 || w <= 0)
                {
                    return;
                }

                int offsetX = _offsetXProp != null ? (int)_offsetXProp.GetValue(_tree, null) : 0;
                IEnumerable cols = _columnsProp.GetValue(_tree, null) as IEnumerable;
                if (cols == null)
                {
                    return;
                }

                using (Graphics g = hdcParam != IntPtr.Zero ? Graphics.FromHdc(hdcParam) : Graphics.FromHwnd(Handle))
                {
                    g.SetClip(new Rectangle(0, 0, w, headerH));
                    using (SolidBrush bg = new SolidBrush(p.GridHeaderBg))
                    {
                        g.FillRectangle(bg, 0, 0, w, headerH);
                    }

                    int x = -offsetX;
                    using (Pen linePen = new Pen(p.GridLine))
                    {
                        foreach (object col in cols)
                        {
                            if (col == null) continue;
                            EnsureColumnProps(col.GetType());

                            bool isVisible = _colVisibleProp == null || (bool)_colVisibleProp.GetValue(col, null);
                            if (!isVisible) continue;

                            int colW = _colWidthProp != null ? (int)_colWidthProp.GetValue(col, null) : 0;
                            if (colW <= 0) continue;

                            string headerText = _colHeaderProp != null ? (_colHeaderProp.GetValue(col, null) as string) ?? "" : "";
                            HorizontalAlignment align = _colAlignProp != null
                                ? (HorizontalAlignment)_colAlignProp.GetValue(col, null)
                                : HorizontalAlignment.Left;
                            SortOrder sort = _colSortOrderProp != null
                                ? (SortOrder)_colSortOrderProp.GetValue(col, null)
                                : SortOrder.None;

                            if (x + colW > 0 && x < w)
                            {
                                int textRightReserve = sort != SortOrder.None ? 16 : 5;
                                int textW = Math.Max(1, colW - 5 - textRightReserve);
                                Rectangle textRect = new Rectangle(x + 5, 0, textW, headerH - 1);

                                TextFormatFlags flags = TextFormatFlags.VerticalCenter |
                                    TextFormatFlags.SingleLine |
                                    TextFormatFlags.EndEllipsis |
                                    TextFormatFlags.NoPrefix;
                                if (align == HorizontalAlignment.Right) flags |= TextFormatFlags.Right;
                                else if (align == HorizontalAlignment.Center) flags |= TextFormatFlags.HorizontalCenter;
                                else flags |= TextFormatFlags.Left;

                                TextRenderer.DrawText(g, headerText, _tree.Font, textRect, p.GridHeaderText, flags);

                                if (sort != SortOrder.None && colW >= 18)
                                {
                                    DrawSortTriangle(g, x + colW - 12, headerH / 2, sort, p.Accent);
                                }

                                int divX = x + colW - 1;
                                if (divX >= 0 && divX < w)
                                {
                                    g.DrawLine(linePen, divX, 2, divX, headerH - 3);
                                }
                            }

                            x += colW;
                        }

                        g.DrawLine(linePen, 0, headerH - 1, w - 1, headerH - 1);
                    }
                }
            }
            catch (Exception ex)
            {
                if (!_loggedHeaderError)
                {
                    _loggedHeaderError = true;
                    Logger.Error("TreeViewAdvDarkHook.PaintDarkColumnHeaders failed", ex);
                }
            }
        }

        private static void DrawSortTriangle(Graphics g, int cx, int cy, SortOrder sort, Color color)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Point[] pts;
            if (sort == SortOrder.Ascending)
            {
                pts = new Point[]
                {
                    new Point(cx - 3, cy + 2),
                    new Point(cx + 3, cy + 2),
                    new Point(cx, cy - 2)
                };
            }
            else
            {
                pts = new Point[]
                {
                    new Point(cx - 3, cy - 2),
                    new Point(cx + 3, cy - 2),
                    new Point(cx, cy + 2)
                };
            }
            using (SolidBrush b = new SolidBrush(color))
            {
                g.FillPolygon(b, pts);
            }
        }

        private static void EnsureTreeProps(Type t)
        {
            if (_propsResolved) return;
            _propsResolved = true;
            _useColumnsProp = FindProperty(t, "UseColumns");
            _showHeaderProp = FindProperty(t, "ShowHeader");
            _headerHeightProp = FindProperty(t, "ColumnHeaderHeight");
            _offsetXProp = FindProperty(t, "OffsetX");
            _columnsProp = FindProperty(t, "Columns");
        }

        private static void EnsureColumnProps(Type t)
        {
            if (_colPropsResolved) return;
            _colPropsResolved = true;
            _colVisibleProp = FindProperty(t, "IsVisible");
            _colWidthProp = FindProperty(t, "Width");
            _colHeaderProp = FindProperty(t, "Header");
            _colAlignProp = FindProperty(t, "TextAlign");
            _colSortOrderProp = FindProperty(t, "SortOrder");
        }

        private static PropertyInfo FindProperty(Type t, string name)
        {
            BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            while (t != null)
            {
                PropertyInfo pi = t.GetProperty(name, flags);
                if (pi != null) return pi;
                t = t.BaseType;
            }
            return null;
        }
    }
}
