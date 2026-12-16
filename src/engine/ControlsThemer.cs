using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace MySQLDarkTheme.Engine
{
    internal sealed class OriginalControlStyle
    {
        public bool HasBackColor;
        public Color BackColor;
        public bool HasForeColor;
        public Color ForeColor;
        public bool HasBorderStyle;
        public BorderStyle BorderStyle;
        public bool HasFlatStyle;
        public FlatStyle FlatStyle;

        // DataGridView
        public bool IsGrid;
        public Color GridBackgroundColor;
        public Color GridColor;
        public bool EnableHeadersVisualStyles;
        public DataGridViewCellStyle GridDefaultCellStyle;
        public DataGridViewCellStyle GridAltRowStyle;
        public DataGridViewCellStyle GridRowsDefaultStyle;
        public DataGridViewCellStyle GridColHeaderStyle;
        public DataGridViewCellStyle GridRowHeaderStyle;

        // ToolStrip / ToolStripPanel
        public ToolStripRenderer OriginalRenderer;

        // HtmlPanel / HtmlLabel
        public bool IsHtmlControl;
        public string OriginalBaseStylesheet;

        // ScintillaControl
        public bool IsScintillaControl;

        // FlatTabControl / HeaderPanel / TreeViewAdv reflection values
        public Dictionary<string, object> CustomValues;
    }

    internal static class ControlsThemer
    {
        private const string CssMarker = "/*MySQLDarkTheme*/";

        private static readonly ConditionalWeakTable<Control, OriginalControlStyle> Originals =
            new ConditionalWeakTable<Control, OriginalControlStyle>();

        private static readonly ConditionalWeakTable<object, object> HookedNodeControls =
            new ConditionalWeakTable<object, object>();

        private static readonly ConditionalWeakTable<Control, object> HookedHtmlControls =
            new ConditionalWeakTable<Control, object>();

        private static readonly ConditionalWeakTable<DataGridView, object> HookedGrids =
            new ConditionalWeakTable<DataGridView, object>();

        private static readonly ConditionalWeakTable<Button, object> HookedButtons =
            new ConditionalWeakTable<Button, object>();

        private static ThemePalette _currentPalette;
        private static bool _darkEnabled;
        private static bool _rebuildingHtml;

        public static void SetActiveState(ThemePalette palette, bool enabled)
        {
            _currentPalette = palette;
            _darkEnabled = enabled;
            CanvasDarkModeHook.SetState(palette, enabled);
            HeaderPanelDarkHook.SetState(palette, enabled);
        }

        public static bool IsTypeOrSubclass(Type type, string targetFullName)
        {
            while (type != null)
            {
                if (string.Equals(type.FullName, targetFullName, StringComparison.Ordinal))
                {
                    return true;
                }
                type = type.BaseType;
            }
            return false;
        }

        public static bool NeedsReapply(Control c, ThemePalette p, ToolStripRenderer activeRenderer)
        {
            if (c == null || c.IsDisposed || p == null) return false;
            if (c is SettingsDialog || (c.TopLevelControl is SettingsDialog)) return false;

            Type t = c.GetType();
            try
            {
                if (IsTypeOrSubclass(t, "MySQL.Forms.ScintillaControl"))
                {
                    return ScintillaThemer.GetDefaultBackColorBgr(c, c.Handle) != ScintillaThemer.ToBgr(p.EditorBg);
                }
                if (IsTypeOrSubclass(t, "MySQL.Controls.FlatTabControl"))
                {
                    object bgProp = GetPropertyRecursive(c, "BackgroundColor");
                    if (bgProp is Color && IsLightColor((Color)bgProp)) return true;
                    object unSel = GetFieldRecursive(c, "unselectedTabColor");
                    if (unSel is Color && IsLightColor((Color)unSel)) return true;
                    object botSel = GetFieldRecursive(c, "bottomTabSelectedColor");
                    if (botSel is Color && IsLightColor((Color)botSel)) return true;
                    object topSel = GetFieldRecursive(c, "topNormalTabSelectedFocusedColor");
                    if (topSel is Color && IsLightColor((Color)topSel)) return true;
                    return false;
                }
                if (IsTypeOrSubclass(t, "MySQL.Controls.HeaderPanel"))
                {
                    object hc = GetPropertyRecursive(c, "HeaderColor");
                    if (hc is Color && IsLightColor((Color)hc)) return true;
                    if (IsLightColor(c.BackColor)) return true;
                    return false;
                }
                if (IsTypeOrSubclass(t, "Aga.Controls.Tree.TreeViewAdv"))
                {
                    if (IsLightColor(c.BackColor)) return true;
                    if (IsTypeOrSubclass(t, "MformsTree"))
                    {
                        object alt = GetFieldRecursive(c, "alternateRowColors");
                        if (alt is bool && (bool)alt) return true;
                    }
                    return false;
                }
                if (IsTypeOrSubclass(t, "HtmlRenderer.HtmlPanel") || IsTypeOrSubclass(t, "HtmlRenderer.HtmlLabel"))
                {
                    if (IsLightColor(c.BackColor)) return true;
                    object ss = GetPropertyRecursive(c, "BaseStylesheet");
                    string s = ss as string;
                    if (string.IsNullOrEmpty(s) || s.IndexOf(CssMarker, StringComparison.Ordinal) < 0) return true;
                    return false;
                }
                if (c is ToolStrip)
                {
                    ToolStrip ts = (ToolStrip)c;
                    if (activeRenderer != null && ts.Renderer != activeRenderer) return true;
                    if (IsLightColor(ts.BackColor)) return true;
                    return false;
                }
                if (c is ToolStripPanel)
                {
                    ToolStripPanel tsp = (ToolStripPanel)c;
                    if (activeRenderer != null && tsp.Renderer != activeRenderer) return true;
                    if (IsLightColor(tsp.BackColor)) return true;
                    return false;
                }
                if (c is DataGridView)
                {
                    DataGridView dgv = (DataGridView)c;
                    if (IsLightColor(dgv.BackgroundColor) ||
                        IsLightColor(dgv.DefaultCellStyle.BackColor) ||
                        dgv.EnableHeadersVisualStyles)
                    {
                        return true;
                    }
                    if (IsTypeOrSubclass(t, "MySQL.Controls.GridView"))
                    {
                        object gc = GetFieldRecursive(dgv, "gridColor");
                        if (gc is Color && IsLightColor((Color)gc)) return true;
                        object gac = GetFieldRecursive(dgv, "gridAlternateRowColor");
                        if (gac is Color && IsLightColor((Color)gac)) return true;
                    }
                    return false;
                }
                if (IsTypeOrSubclass(t, "MformsTextBox"))
                {
                    if (IsLightColor(c.BackColor)) return true;
                    object pc = GetFieldRecursive(c, "placeholderColor");
                    if (pc is Color && !IsLightColor((Color)pc)) return true;
                    object tc = GetFieldRecursive(c, "textColor");
                    if (tc is Color && !IsLightColor((Color)tc)) return true;
                    return false;
                }
                if (c is SplitContainer)
                {
                    SplitContainer sc = (SplitContainer)c;
                    return IsLightColor(sc.BackColor) ||
                           IsLightColor(sc.Panel1.BackColor) ||
                           IsLightColor(sc.Panel2.BackColor);
                }
                if (c is TextBoxBase || c is ComboBox || c is ListView || c is TreeView || c is ListBox)
                {
                    return IsLightColor(c.BackColor);
                }
                if (c is TabPage || c is Panel || c is UserControl || c is ScrollableControl)
                {
                    return c.BackColor != Color.Transparent && IsLightColor(c.BackColor);
                }
            }
            catch
            {
            }
            return false;
        }

        public static void ApplyToControl(Control c, ThemePalette p, DarkToolStripRenderer renderer)
        {
            if (c == null || c.IsDisposed || p == null)
            {
                return;
            }

            if (c is SettingsDialog || (c.TopLevelControl is SettingsDialog))
            {
                return;
            }

            CaptureOriginalIfNeeded(c);

            Type type = c.GetType();

            // 1. Specialized Workbench / mforms / third-party controls (inheritance-aware!)
            if (IsTypeOrSubclass(type, "MySQL.Forms.ScintillaControl"))
            {
                ScintillaThemer.ApplyDark(c, c.Handle, p);
                ScintillaAutoCaseHook.Attach(c);
                return;
            }
            if (IsTypeOrSubclass(type, "MySQL.Forms.CanvasControl"))
            {
                c.BackColor = p.BgBase;
                c.ForeColor = p.TextPrimary;
                CanvasDarkModeHook.Attach(c);
                c.Invalidate(true);
                return;
            }
            if (IsTypeOrSubclass(type, "MformsTextBox"))
            {
                ApplyMformsTextBox(c, p);
                return;
            }
            if (IsTypeOrSubclass(type, "MySQL.Controls.FlatTabControl"))
            {
                ApplyFlatTabControl(c, p);
                return;
            }
            if (IsTypeOrSubclass(type, "MySQL.Controls.HeaderPanel"))
            {
                ApplyHeaderPanel(c, p);
                return;
            }
            if (IsTypeOrSubclass(type, "MySQL.Utilities.CollapsingPanel"))
            {
                ApplyCollapsingPanel(c, p);
                return;
            }
            if (IsTypeOrSubclass(type, "Aga.Controls.Tree.TreeViewAdv"))
            {
                ApplyTreeViewAdv(c, p);
                return;
            }
            if (IsTypeOrSubclass(type, "HtmlRenderer.HtmlPanel") || IsTypeOrSubclass(type, "HtmlRenderer.HtmlLabel"))
            {
                ApplyHtmlControl(c, p);
                return;
            }

            // 2. Standard WinForms controls
            if (c is Form)
            {
                Form f = (Form)c;
                f.BackColor = p.BgBase;
                f.ForeColor = p.TextPrimary;
                NativeDarkMode.SetTitleBarDark(f.Handle, true);
                return;
            }

            if (c is MenuStrip || c is ToolStrip || c is StatusStrip)
            {
                ToolStrip ts = (ToolStrip)c;
                if (c is StatusStrip)
                {
                    ts.BackColor = p.BgBase;
                }
                else
                {
                    ts.BackColor = p.BgSurface;
                }
                ts.ForeColor = p.TextPrimary;
                if (renderer != null && ts.Renderer != renderer)
                {
                    ts.Renderer = renderer;
                }
                ThemeToolStripItems(ts.Items, p);
                return;
            }

            if (c is ToolStripPanel)
            {
                ToolStripPanel tsp = (ToolStripPanel)c;
                tsp.BackColor = p.BgSurface;
                tsp.ForeColor = p.TextPrimary;
                if (renderer != null && tsp.Renderer != renderer)
                {
                    tsp.Renderer = renderer;
                }
                return;
            }

            if (c is ToolStripContentPanel)
            {
                ToolStripContentPanel tscp = (ToolStripContentPanel)c;
                tscp.BackColor = p.BgBase;
                tscp.ForeColor = p.TextPrimary;
                return;
            }

            if (c is DataGridView)
            {
                ApplyDataGridView((DataGridView)c, p);
                return;
            }

            if (c is SplitContainer)
            {
                SplitContainer sc = (SplitContainer)c;
                sc.BackColor = p.Border;
                sc.ForeColor = p.TextPrimary;
                sc.Panel1.BackColor = p.BgBase;
                sc.Panel1.ForeColor = p.TextPrimary;
                sc.Panel2.BackColor = p.BgBase;
                sc.Panel2.ForeColor = p.TextPrimary;
                return;
            }

            if (c is TabControl)
            {
                TabControl tc = (TabControl)c;
                tc.BackColor = p.BgBase;
                tc.ForeColor = p.TextPrimary;
                return;
            }

            if (c is TabPage)
            {
                c.BackColor = p.BgBase;
                c.ForeColor = p.TextPrimary;
                return;
            }

            if (c is TextBoxBase)
            {
                TextBoxBase tb = (TextBoxBase)c;
                tb.BackColor = p.BgInput;
                tb.ForeColor = p.TextPrimary;
                if (tb.BorderStyle == BorderStyle.Fixed3D)
                {
                    tb.BorderStyle = BorderStyle.FixedSingle;
                }
                NativeDarkMode.SetScrollbarsDark(tb.Handle, true);
                return;
            }

            if (c is ComboBox)
            {
                ComboBox cb = (ComboBox)c;
                cb.BackColor = p.BgInput;
                cb.ForeColor = p.TextPrimary;
                cb.FlatStyle = FlatStyle.Flat;
                return;
            }

            if (c is Button)
            {
                Button btn = (Button)c;
                btn.BackColor = p.BgElevated;
                btn.ForeColor = p.TextPrimary;
                btn.FlatStyle = FlatStyle.Flat;
                btn.FlatAppearance.BorderColor = p.Border;
                btn.FlatAppearance.MouseOverBackColor = p.BgHover;
                btn.FlatAppearance.MouseDownBackColor = p.BgSelected;
                HookDisabledButtonPaint(btn);
                return;
            }

            if (c is CheckBox)
            {
                CheckBox chk = (CheckBox)c;
                chk.ForeColor = p.TextPrimary;
                if (chk.BackColor != Color.Transparent)
                {
                    chk.BackColor = p.BgSurface;
                }
                return;
            }

            if (c is RadioButton)
            {
                RadioButton rb = (RadioButton)c;
                rb.ForeColor = p.TextPrimary;
                if (rb.BackColor != Color.Transparent)
                {
                    rb.BackColor = p.BgSurface;
                }
                return;
            }

            if (c is LinkLabel)
            {
                LinkLabel ll = (LinkLabel)c;
                ll.LinkColor = p.Accent;
                ll.ActiveLinkColor = p.BorderFocused;
                ll.VisitedLinkColor = p.Accent;
                ll.ForeColor = p.TextPrimary;
                if (ll.BackColor != Color.Transparent)
                {
                    ll.BackColor = p.BgSurface;
                }
                return;
            }

            if (c is Label)
            {
                c.ForeColor = p.TextPrimary;
                if (c.BackColor != Color.Transparent && IsLightColor(c.BackColor))
                {
                    c.BackColor = p.BgSurface;
                }
                return;
            }

            if (c is ListView)
            {
                ListView lv = (ListView)c;
                lv.BackColor = p.BgSurface;
                lv.ForeColor = p.TextPrimary;
                NativeDarkMode.SetScrollbarsDark(lv.Handle, true);
                return;
            }

            if (c is TreeView)
            {
                TreeView tv = (TreeView)c;
                tv.BackColor = p.BgSurface;
                tv.ForeColor = p.TextPrimary;
                tv.LineColor = p.Border;
                NativeDarkMode.SetScrollbarsDark(tv.Handle, true);
                return;
            }

            if (c is ListBox)
            {
                ListBox lb = (ListBox)c;
                lb.BackColor = p.BgInput;
                lb.ForeColor = p.TextPrimary;
                NativeDarkMode.SetScrollbarsDark(lb.Handle, true);
                return;
            }

            if (c is GroupBox)
            {
                c.BackColor = p.BgSurface;
                c.ForeColor = p.TextPrimary;
                return;
            }

            if (c is Panel || c is UserControl || c is ScrollableControl)
            {
                if (c.BackColor != Color.Transparent)
                {
                    c.BackColor = p.BgSurface;
                }
                c.ForeColor = p.TextPrimary;
                NativeDarkMode.SetScrollbarsDark(c.Handle, true);
                return;
            }

            try
            {
                if (c.BackColor != Color.Transparent)
                {
                    c.BackColor = p.BgSurface;
                }
                c.ForeColor = p.TextPrimary;
                NativeDarkMode.SetScrollbarsDark(c.Handle, true);
            }
            catch
            {
            }
        }

        public static void RestoreControl(Control c)
        {
            if (c == null || c.IsDisposed)
            {
                return;
            }
            if (c is SettingsDialog || (c.TopLevelControl is SettingsDialog))
            {
                return;
            }

            OriginalControlStyle orig;
            if (!Originals.TryGetValue(c, out orig))
            {
                return;
            }

            try
            {
                if (orig.IsScintillaControl)
                {
                    ScintillaThemer.ApplyLightDefaults(c, c.Handle);
                    return;
                }

                if (c is Form)
                {
                    NativeDarkMode.SetTitleBarDark(c.Handle, false);
                }

                if (orig.HasBackColor)
                {
                    c.BackColor = orig.BackColor;
                }
                if (orig.HasForeColor)
                {
                    c.ForeColor = orig.ForeColor;
                }

                if (c is TextBoxBase && orig.HasBorderStyle)
                {
                    ((TextBoxBase)c).BorderStyle = orig.BorderStyle;
                }
                if (c is ButtonBase && orig.HasFlatStyle)
                {
                    ((ButtonBase)c).FlatStyle = orig.FlatStyle;
                }
                if (c is ComboBox && orig.HasFlatStyle)
                {
                    ((ComboBox)c).FlatStyle = orig.FlatStyle;
                }

                if (c is ToolStrip && orig.OriginalRenderer != null)
                {
                    ((ToolStrip)c).Renderer = orig.OriginalRenderer;
                }
                if (c is ToolStripPanel && orig.OriginalRenderer != null)
                {
                    ((ToolStripPanel)c).Renderer = orig.OriginalRenderer;
                }

                if (c is DataGridView && orig.IsGrid)
                {
                    DataGridView dgv = (DataGridView)c;
                    dgv.BackgroundColor = orig.GridBackgroundColor;
                    dgv.GridColor = orig.GridColor;
                    dgv.EnableHeadersVisualStyles = orig.EnableHeadersVisualStyles;
                    if (orig.GridDefaultCellStyle != null) dgv.DefaultCellStyle = orig.GridDefaultCellStyle.Clone();
                    if (orig.GridAltRowStyle != null) dgv.AlternatingRowsDefaultCellStyle = orig.GridAltRowStyle.Clone();
                    if (orig.GridRowsDefaultStyle != null) dgv.RowsDefaultCellStyle = orig.GridRowsDefaultStyle.Clone();
                    if (orig.GridColHeaderStyle != null) dgv.ColumnHeadersDefaultCellStyle = orig.GridColHeaderStyle.Clone();
                    if (orig.GridRowHeaderStyle != null) dgv.RowHeadersDefaultCellStyle = orig.GridRowHeaderStyle.Clone();
                }

                if (orig.IsHtmlControl)
                {
                    SetPropertyRecursive(c, "BaseStylesheet", orig.OriginalBaseStylesheet);
                    RefreshHtmlText(c);
                }

                if (orig.CustomValues != null)
                {
                    foreach (KeyValuePair<string, object> kv in orig.CustomValues)
                    {
                        if (kv.Key.StartsWith("prop:", StringComparison.Ordinal))
                        {
                            SetPropertyRecursive(c, kv.Key.Substring(5), kv.Value);
                        }
                        else if (kv.Key.StartsWith("field:", StringComparison.Ordinal))
                        {
                            SetFieldRecursive(c, kv.Key.Substring(6), kv.Value);
                        }
                    }
                }

                NativeDarkMode.SetScrollbarsDark(c.Handle, false);
                c.Invalidate(true);
            }
            catch
            {
            }
        }

        private static void CaptureOriginalIfNeeded(Control c)
        {
            OriginalControlStyle existing;
            if (Originals.TryGetValue(c, out existing))
            {
                return;
            }

            OriginalControlStyle orig = new OriginalControlStyle();
            try
            {
                orig.BackColor = c.BackColor;
                orig.HasBackColor = true;
            }
            catch { }
            try
            {
                orig.ForeColor = c.ForeColor;
                orig.HasForeColor = true;
            }
            catch { }

            if (c is TextBoxBase)
            {
                orig.HasBorderStyle = true;
                orig.BorderStyle = ((TextBoxBase)c).BorderStyle;
            }
            if (c is ButtonBase)
            {
                orig.HasFlatStyle = true;
                orig.FlatStyle = ((ButtonBase)c).FlatStyle;
            }
            if (c is ComboBox)
            {
                orig.HasFlatStyle = true;
                orig.FlatStyle = ((ComboBox)c).FlatStyle;
            }
            if (c is ToolStrip)
            {
                orig.OriginalRenderer = ((ToolStrip)c).Renderer;
            }
            if (c is ToolStripPanel)
            {
                orig.OriginalRenderer = ((ToolStripPanel)c).Renderer;
            }
            if (c is DataGridView)
            {
                DataGridView dgv = (DataGridView)c;
                orig.IsGrid = true;
                orig.GridBackgroundColor = dgv.BackgroundColor;
                orig.GridColor = dgv.GridColor;
                orig.EnableHeadersVisualStyles = dgv.EnableHeadersVisualStyles;
                orig.GridDefaultCellStyle = dgv.DefaultCellStyle.Clone();
                orig.GridAltRowStyle = dgv.AlternatingRowsDefaultCellStyle.Clone();
                orig.GridRowsDefaultStyle = dgv.RowsDefaultCellStyle.Clone();
                orig.GridColHeaderStyle = dgv.ColumnHeadersDefaultCellStyle.Clone();
                orig.GridRowHeaderStyle = dgv.RowHeadersDefaultCellStyle.Clone();
                if (IsTypeOrSubclass(c.GetType(), "MySQL.Controls.GridView"))
                {
                    orig.CustomValues = new Dictionary<string, object>();
                    SaveField(c, orig.CustomValues, "gridColor");
                    SaveField(c, orig.CustomValues, "gridAlternateRowColor");
                }
            }

            Type type = c.GetType();
            if (IsTypeOrSubclass(type, "MySQL.Forms.ScintillaControl"))
            {
                orig.IsScintillaControl = true;
            }
            else if (IsTypeOrSubclass(type, "MformsTextBox"))
            {
                orig.CustomValues = new Dictionary<string, object>();
                SaveField(c, orig.CustomValues, "placeholderColor");
                SaveField(c, orig.CustomValues, "textColor");
            }
            else if (IsTypeOrSubclass(type, "HtmlRenderer.HtmlPanel") || IsTypeOrSubclass(type, "HtmlRenderer.HtmlLabel"))
            {
                orig.IsHtmlControl = true;
                object ss = GetPropertyRecursive(c, "BaseStylesheet");
                orig.OriginalBaseStylesheet = ss != null ? ss.ToString() : "";
            }
            else if (IsTypeOrSubclass(type, "MySQL.Controls.FlatTabControl"))
            {
                orig.CustomValues = new Dictionary<string, object>();
                SaveProp(c, orig.CustomValues, "BackgroundColor");
                string[] fields = new string[]
                {
                    "topTransparentTabColor", "topTransparentTabTextColor",
                    "topNormalTabTextColor", "topNormalTabSelectedFocusedColor",
                    "topNormalTabSelectedFocusedTextColor", "topNormalTabSelectedUnfocusedColor",
                    "topNormalTabSelectedUnfocusedTextColor", "unselectedTabColor",
                    "bottomTabTextColor", "bottomTabSelectedColor", "bottomTabSelectedTextColor"
                };
                foreach (string fn in fields)
                {
                    SaveField(c, orig.CustomValues, fn);
                }
            }
            else if (IsTypeOrSubclass(type, "MySQL.Controls.HeaderPanel"))
            {
                orig.CustomValues = new Dictionary<string, object>();
                SaveProp(c, orig.CustomValues, "HeaderColor");
                SaveProp(c, orig.CustomValues, "HeaderColorFocused");
                SaveProp(c, orig.CustomValues, "ForeColorFocused");
            }
            else if (IsTypeOrSubclass(type, "MySQL.Utilities.CollapsingPanel"))
            {
                orig.CustomValues = new Dictionary<string, object>();
                SaveField(c, orig.CustomValues, "fontDarkBrush");
            }
            else if (IsTypeOrSubclass(type, "Aga.Controls.Tree.TreeViewAdv"))
            {
                orig.CustomValues = new Dictionary<string, object>();
                SaveProp(c, orig.CustomValues, "LineColor");
                SaveProp(c, orig.CustomValues, "GridColor");
                SaveProp(c, orig.CustomValues, "DragDropMarkColor");
                if (IsTypeOrSubclass(type, "MformsTree"))
                {
                    SaveField(c, orig.CustomValues, "alternateRowColors");
                }
            }

            try
            {
                Originals.Add(c, orig);
            }
            catch
            {
            }
        }

        private static void ApplyFlatTabControl(Control c, ThemePalette p)
        {
            c.BackColor = p.TabBarBg;
            c.ForeColor = p.TabActiveText;
            SetPropertyRecursive(c, "BackgroundColor", p.TabBarBg);

            SetFieldRecursive(c, "topTransparentTabColor", p.TabBarBg);
            SetFieldRecursive(c, "topTransparentTabTextColor", p.TabInactiveText);
            SetFieldRecursive(c, "topNormalTabTextColor", p.TabInactiveText);
            SetFieldRecursive(c, "topNormalTabSelectedFocusedColor", p.TabActiveBg);
            SetFieldRecursive(c, "topNormalTabSelectedFocusedTextColor", p.TabActiveText);
            SetFieldRecursive(c, "topNormalTabSelectedUnfocusedColor", p.BgSurface);
            SetFieldRecursive(c, "topNormalTabSelectedUnfocusedTextColor", p.TextPrimary);
            SetFieldRecursive(c, "unselectedTabColor", p.TabInactiveBg);
            SetFieldRecursive(c, "bottomTabTextColor", p.TabInactiveText);
            SetFieldRecursive(c, "bottomTabSelectedColor", p.TabBottomActiveBg);
            SetFieldRecursive(c, "bottomTabSelectedTextColor", p.TabActiveText);
            c.Invalidate(true);
        }

        private static void ApplyHeaderPanel(Control c, ThemePalette p)
        {
            c.BackColor = p.BgSurface;
            c.ForeColor = p.TextPrimary;
            SetPropertyRecursive(c, "HeaderColor", p.BgElevated);
            SetPropertyRecursive(c, "HeaderColorFocused", p.BgHover);
            SetPropertyRecursive(c, "ForeColorFocused", p.TextPrimary);
            SetFieldRecursive(c, "headerColor", p.BgElevated);
            SetFieldRecursive(c, "headerColorFocused", p.BgHover);
            SetFieldRecursive(c, "foreColorFocused", p.TextPrimary);
            HeaderPanelDarkHook.Attach(c);
            c.Invalidate(true);
        }

        private static void ApplyCollapsingPanel(Control c, ThemePalette p)
        {
            c.BackColor = p.BgSurface;
            c.ForeColor = p.TextPrimary;
            SetFieldRecursive(c, "fontDarkBrush", new SolidBrush(p.TextPrimary));
            c.Invalidate(true);
        }

        private static void ApplyTreeViewAdv(Control c, ThemePalette p)
        {
            c.BackColor = p.BgSurface;
            c.ForeColor = p.TextPrimary;
            SetPropertyRecursive(c, "LineColor", p.Border);
            SetPropertyRecursive(c, "GridColor", p.Border);
            SetPropertyRecursive(c, "DragDropMarkColor", p.Accent);
            if (IsTypeOrSubclass(c.GetType(), "MformsTree"))
            {
                SetFieldRecursive(c, "alternateRowColors", false);
            }
            NativeDarkMode.SetScrollbarsDark(c.Handle, true);

            // Hook DrawText on NodeControls so node labels paint cleanly in dark mode
            try
            {
                object nodeControls = GetPropertyRecursive(c, "NodeControls");
                IEnumerable enumerable = nodeControls as IEnumerable;
                if (enumerable != null)
                {
                    foreach (object nc in enumerable)
                    {
                        if (nc == null) continue;
                        object dummy;
                        if (HookedNodeControls.TryGetValue(nc, out dummy)) continue;

                        EventInfo ev = nc.GetType().GetEvent("DrawText");
                        if (ev != null)
                        {
                            Delegate handler = CreateDrawTextDelegate(ev.EventHandlerType);
                            if (handler != null)
                            {
                                ev.AddEventHandler(nc, handler);
                                HookedNodeControls.Add(nc, handler);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("ApplyTreeViewAdv DrawText hook failed", ex);
            }

            c.Invalidate(true);
        }

        private static Delegate CreateDrawTextDelegate(Type eventHandlerType)
        {
            try
            {
                MethodInfo invoke = eventHandlerType.GetMethod("Invoke");
                ParameterInfo[] parameters = invoke.GetParameters();
                if (parameters.Length != 2) return null;

                ParameterExpression senderParam = Expression.Parameter(typeof(object), "sender");
                ParameterExpression argsParam = Expression.Parameter(parameters[1].ParameterType, "e");
                MethodInfo handlerMethod = typeof(ControlsThemer).GetMethod(
                    "OnTreeNodeDrawText",
                    BindingFlags.NonPublic | BindingFlags.Static);

                MethodCallExpression call = Expression.Call(
                    handlerMethod,
                    senderParam,
                    Expression.Convert(argsParam, typeof(object)));

                LambdaExpression lambda = Expression.Lambda(eventHandlerType, call, senderParam, argsParam);
                return lambda.Compile();
            }
            catch
            {
                return null;
            }
        }

        private static void OnTreeNodeDrawText(object sender, object drawArgs)
        {
            if (!_darkEnabled || _currentPalette == null || drawArgs == null)
            {
                return;
            }
            try
            {
                bool isSelected = false;
                object node = GetPropertyRecursive(drawArgs, "Node");
                if (node != null)
                {
                    object selObj = GetPropertyRecursive(node, "IsSelected");
                    if (selObj is bool)
                    {
                        isSelected = (bool)selObj;
                    }
                }
                SetPropertyRecursive(drawArgs, "TextColor", isSelected ? _currentPalette.AccentText : _currentPalette.TextPrimary);
            }
            catch
            {
            }
        }

        private static void ApplyMformsTextBox(Control c, ThemePalette p)
        {
            c.BackColor = p.BgInput;
            SetFieldRecursive(c, "placeholderColor", p.TextSecondary);
            SetFieldRecursive(c, "textColor", p.TextPrimary);

            bool hasRealText = true;
            object hasObj = GetFieldRecursive(c, "hasRealText");
            if (hasObj is bool)
            {
                hasRealText = (bool)hasObj;
            }
            c.ForeColor = hasRealText ? p.TextPrimary : p.TextSecondary;

            TextBoxBase tb = c as TextBoxBase;
            if (tb != null && tb.BorderStyle == BorderStyle.Fixed3D)
            {
                tb.BorderStyle = BorderStyle.FixedSingle;
            }
            NativeDarkMode.SetScrollbarsDark(c.Handle, true);
        }

        private static void ApplyDataGridView(DataGridView dgv, ThemePalette p)
        {
            dgv.BackgroundColor = p.GridBg;
            dgv.ForeColor = p.TextPrimary;
            dgv.GridColor = p.GridLine;
            dgv.EnableHeadersVisualStyles = false;
            dgv.BorderStyle = BorderStyle.None;

            if (IsTypeOrSubclass(dgv.GetType(), "MySQL.Controls.GridView"))
            {
                SetFieldRecursive(dgv, "gridColor", p.GridBg);
                SetFieldRecursive(dgv, "gridAlternateRowColor", p.GridAltRowBg);
            }

            dgv.DefaultCellStyle.BackColor = p.GridBg;
            dgv.DefaultCellStyle.ForeColor = p.TextPrimary;
            dgv.DefaultCellStyle.SelectionBackColor = p.GridSelectionBg;
            dgv.DefaultCellStyle.SelectionForeColor = p.GridSelectionText;

            dgv.RowsDefaultCellStyle.BackColor = p.GridBg;
            dgv.RowsDefaultCellStyle.ForeColor = p.TextPrimary;
            dgv.RowsDefaultCellStyle.SelectionBackColor = p.GridSelectionBg;
            dgv.RowsDefaultCellStyle.SelectionForeColor = p.GridSelectionText;

            dgv.AlternatingRowsDefaultCellStyle.BackColor = p.GridAltRowBg;
            dgv.AlternatingRowsDefaultCellStyle.ForeColor = p.TextPrimary;
            dgv.AlternatingRowsDefaultCellStyle.SelectionBackColor = p.GridSelectionBg;
            dgv.AlternatingRowsDefaultCellStyle.SelectionForeColor = p.GridSelectionText;

            dgv.ColumnHeadersDefaultCellStyle.BackColor = p.GridHeaderBg;
            dgv.ColumnHeadersDefaultCellStyle.ForeColor = p.GridHeaderText;
            dgv.ColumnHeadersDefaultCellStyle.SelectionBackColor = p.GridHeaderBg;
            dgv.ColumnHeadersDefaultCellStyle.SelectionForeColor = p.GridHeaderText;

            dgv.RowHeadersDefaultCellStyle.BackColor = p.GridHeaderBg;
            dgv.RowHeadersDefaultCellStyle.ForeColor = p.GridHeaderText;
            dgv.RowHeadersDefaultCellStyle.SelectionBackColor = p.GridSelectionBg;
            dgv.RowHeadersDefaultCellStyle.SelectionForeColor = p.GridSelectionText;

            HookGridCellFormatting(dgv);
            NativeDarkMode.SetScrollbarsDark(dgv.Handle, true);
            dgv.Invalidate(true);
        }

        private static void HookDisabledButtonPaint(Button btn)
        {
            if (btn == null || btn.IsDisposed) return;
            object dummy;
            if (HookedButtons.TryGetValue(btn, out dummy)) return;
            try
            {
                HookedButtons.Add(btn, new object());
                btn.EnabledChanged += delegate
                {
                    if (!btn.IsDisposed)
                    {
                        btn.Invalidate();
                    }
                };
                btn.Paint += OnButtonPaint;
            }
            catch
            {
            }
        }

        private static void OnButtonPaint(object sender, PaintEventArgs e)
        {
            Button btn = sender as Button;
            if (!_darkEnabled || _currentPalette == null || btn == null || btn.Enabled || btn.IsDisposed)
            {
                return;
            }

            ThemePalette p = _currentPalette;
            Rectangle rect = btn.ClientRectangle;
            if (rect.Width <= 0 || rect.Height <= 0) return;

            using (SolidBrush bg = new SolidBrush(p.BgSurface))
            {
                e.Graphics.FillRectangle(bg, rect);
            }
            using (Pen borderPen = new Pen(p.Border))
            {
                e.Graphics.DrawRectangle(borderPen, 0, 0, rect.Width - 1, rect.Height - 1);
            }

            bool hasText = !string.IsNullOrEmpty(btn.Text);
            Rectangle textRect = new Rectangle(
                rect.X + 4,
                rect.Y + 2,
                Math.Max(1, rect.Width - 8),
                Math.Max(1, rect.Height - 4));

            if (btn.Image != null)
            {
                int iw = btn.Image.Width;
                int ih = btn.Image.Height;
                Point imgPos = ComputeAlignedPosition(rect, iw, ih, btn.ImageAlign, hasText);
                Rectangle imgRect = new Rectangle(imgPos.X, imgPos.Y, iw, ih);

                ColorMatrix cm = new ColorMatrix();
                cm.Matrix33 = 0.42f;
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                    e.Graphics.DrawImage(
                        btn.Image,
                        imgRect,
                        0, 0, iw, ih,
                        GraphicsUnit.Pixel,
                        ia);
                }

                if (hasText && (btn.ImageAlign == ContentAlignment.MiddleLeft ||
                                btn.ImageAlign == ContentAlignment.TopLeft ||
                                btn.ImageAlign == ContentAlignment.BottomLeft))
                {
                    int shift = iw + 4;
                    textRect = new Rectangle(
                        textRect.X + shift,
                        textRect.Y,
                        Math.Max(1, textRect.Width - shift),
                        textRect.Height);
                }
            }

            if (hasText)
            {
                TextFormatFlags flags = MapTextAlign(btn.TextAlign) | TextFormatFlags.EndEllipsis;
                if (!btn.UseMnemonic)
                {
                    flags |= TextFormatFlags.NoPrefix;
                }
                TextRenderer.DrawText(e.Graphics, btn.Text, btn.Font, textRect, p.TextMuted, flags);
            }
        }

        private static Point ComputeAlignedPosition(Rectangle bounds, int w, int h, ContentAlignment align, bool hasText)
        {
            int x;
            int y;
            if (!hasText && align == ContentAlignment.MiddleCenter)
            {
                x = bounds.X + (bounds.Width - w) / 2;
                y = bounds.Y + (bounds.Height - h) / 2;
                return new Point(x, y);
            }

            switch (align)
            {
                case ContentAlignment.TopLeft:
                case ContentAlignment.MiddleLeft:
                case ContentAlignment.BottomLeft:
                    x = bounds.X + 6;
                    break;
                case ContentAlignment.TopRight:
                case ContentAlignment.MiddleRight:
                case ContentAlignment.BottomRight:
                    x = bounds.Right - w - 6;
                    break;
                default:
                    x = bounds.X + (bounds.Width - w) / 2;
                    break;
            }

            switch (align)
            {
                case ContentAlignment.TopLeft:
                case ContentAlignment.TopCenter:
                case ContentAlignment.TopRight:
                    y = bounds.Y + 4;
                    break;
                case ContentAlignment.BottomLeft:
                case ContentAlignment.BottomCenter:
                case ContentAlignment.BottomRight:
                    y = bounds.Bottom - h - 4;
                    break;
                default:
                    y = bounds.Y + (bounds.Height - h) / 2;
                    break;
            }
            return new Point(x, y);
        }

        private static TextFormatFlags MapTextAlign(ContentAlignment align)
        {
            TextFormatFlags flags = TextFormatFlags.Default;
            switch (align)
            {
                case ContentAlignment.TopLeft:
                case ContentAlignment.MiddleLeft:
                case ContentAlignment.BottomLeft:
                    flags |= TextFormatFlags.Left;
                    break;
                case ContentAlignment.TopRight:
                case ContentAlignment.MiddleRight:
                case ContentAlignment.BottomRight:
                    flags |= TextFormatFlags.Right;
                    break;
                default:
                    flags |= TextFormatFlags.HorizontalCenter;
                    break;
            }

            switch (align)
            {
                case ContentAlignment.TopLeft:
                case ContentAlignment.TopCenter:
                case ContentAlignment.TopRight:
                    flags |= TextFormatFlags.Top;
                    break;
                case ContentAlignment.BottomLeft:
                case ContentAlignment.BottomCenter:
                case ContentAlignment.BottomRight:
                    flags |= TextFormatFlags.Bottom;
                    break;
                default:
                    flags |= TextFormatFlags.VerticalCenter;
                    break;
            }
            return flags;
        }

        private static void HookGridCellFormatting(DataGridView dgv)
        {
            object dummy;
            if (HookedGrids.TryGetValue(dgv, out dummy)) return;
            try
            {
                HookedGrids.Add(dgv, new object());
                dgv.CellFormatting += delegate(object sender, DataGridViewCellFormattingEventArgs e)
                {
                    if (!_darkEnabled || _currentPalette == null || e == null || e.CellStyle == null)
                    {
                        return;
                    }
                    if (e.CellStyle.BackColor.IsEmpty || IsLightColor(e.CellStyle.BackColor))
                    {
                        e.CellStyle.BackColor = (e.RowIndex % 2 == 1)
                            ? _currentPalette.GridAltRowBg
                            : _currentPalette.GridBg;
                    }
                    if (e.CellStyle.ForeColor.IsEmpty || !IsLightColor(e.CellStyle.ForeColor))
                    {
                        e.CellStyle.ForeColor = _currentPalette.TextPrimary;
                    }
                    e.CellStyle.SelectionBackColor = _currentPalette.GridSelectionBg;
                    e.CellStyle.SelectionForeColor = _currentPalette.GridSelectionText;
                };
            }
            catch
            {
            }
        }

        private static void ApplyHtmlControl(Control c, ThemePalette p)
        {
            c.BackColor = p.BgSurface;
            c.ForeColor = p.TextPrimary;
            string bgHex = p.ToHtmlHex(p.BgSurface);
            string fgHex = p.ToHtmlHex(p.TextPrimary);
            string mutedHex = p.ToHtmlHex(p.TextSecondary);
            string codeBgHex = p.ToHtmlHex(p.BgElevated);
            string accentHex = p.ToHtmlHex(p.Accent);
            string borderHex = p.ToHtmlHex(p.Border);

            string css = string.Format(
                "{6} " +
                "html, body {{ background-color: {0} !important; color: {1} !important; font-family: Segoe UI, sans-serif; }} " +
                "p, div, span, li, td, th, h1, h2, h3, h4, b, strong, em, font {{ color: {1} !important; }} " +
                "body * {{ background-color: transparent; }} " +
                "a {{ color: {4} !important; }} " +
                "pre, code, tt {{ background-color: {3} !important; color: {2} !important; border: 1px solid {5}; padding: 2px 4px; }} " +
                "table {{ border-color: {5}; }}",
                bgHex, fgHex, mutedHex, codeBgHex, accentHex, borderHex, CssMarker);

            object currentObj = GetPropertyRecursive(c, "BaseStylesheet");
            string currentCss = currentObj as string;
            bool cssChanged = !string.Equals(currentCss, css, StringComparison.Ordinal);
            if (cssChanged)
            {
                SetPropertyRecursive(c, "BaseStylesheet", css);
                RefreshHtmlText(c);
            }

            HookHtmlTextChanged(c);
            NativeDarkMode.SetScrollbarsDark(c.Handle, true);
            c.Invalidate(true);
        }

        private static void HookHtmlTextChanged(Control c)
        {
            object dummy;
            if (HookedHtmlControls.TryGetValue(c, out dummy)) return;
            try
            {
                HookedHtmlControls.Add(c, new object());
                c.TextChanged += delegate
                {
                    if (_rebuildingHtml || !_darkEnabled || _currentPalette == null || c.IsDisposed) return;
                    ApplyHtmlControl(c, _currentPalette);
                };
            }
            catch
            {
            }
        }

        private static void RefreshHtmlText(Control c)
        {
            if (_rebuildingHtml) return;
            try
            {
                _rebuildingHtml = true;
                string txt = c.Text;
                if (!string.IsNullOrEmpty(txt))
                {
                    c.Text = "";
                    c.Text = txt;
                }
            }
            catch
            {
            }
            finally
            {
                _rebuildingHtml = false;
            }
        }

        private static void ThemeToolStripItems(ToolStripItemCollection items, ThemePalette p)
        {
            if (items == null) return;
            foreach (ToolStripItem item in items)
            {
                item.ForeColor = item.Enabled ? p.TextPrimary : p.TextMuted;
                ToolStripDropDownItem dd = item as ToolStripDropDownItem;
                if (dd != null && dd.DropDown != null)
                {
                    dd.DropDown.BackColor = p.BgElevated;
                    dd.DropDown.ForeColor = p.TextPrimary;
                    if (dd.DropDownItems != null && dd.DropDownItems.Count > 0)
                    {
                        ThemeToolStripItems(dd.DropDownItems, p);
                    }
                }
                ToolStripTextBox tb = item as ToolStripTextBox;
                if (tb != null)
                {
                    tb.BackColor = p.BgInput;
                    tb.ForeColor = p.TextPrimary;
                }
                ToolStripComboBox cb = item as ToolStripComboBox;
                if (cb != null)
                {
                    cb.BackColor = p.BgInput;
                    cb.ForeColor = p.TextPrimary;
                }
            }
        }

        public static bool IsLightColor(Color c)
        {
            if (c == Color.Transparent || c.A == 0)
            {
                return false;
            }
            int lum = (c.R * 299 + c.G * 587 + c.B * 114) / 1000;
            return lum > 155;
        }

        private static void SaveProp(object target, Dictionary<string, object> store, string propName)
        {
            object v = GetPropertyRecursive(target, propName);
            if (v != null)
            {
                store["prop:" + propName] = v;
            }
        }

        private static void SaveField(object target, Dictionary<string, object> store, string fieldName)
        {
            object v = GetFieldRecursive(target, fieldName);
            if (v != null)
            {
                store["field:" + fieldName] = v;
            }
        }

        private static PropertyInfo FindProperty(Type t, string name)
        {
            while (t != null)
            {
                PropertyInfo pi = t.GetProperty(
                    name,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (pi != null) return pi;
                t = t.BaseType;
            }
            return null;
        }

        private static FieldInfo FindField(Type t, string name)
        {
            while (t != null)
            {
                FieldInfo fi = t.GetField(
                    name,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (fi != null) return fi;
                t = t.BaseType;
            }
            return null;
        }

        private static object GetPropertyRecursive(object target, string name)
        {
            try
            {
                PropertyInfo pi = FindProperty(target.GetType(), name);
                if (pi != null && pi.CanRead)
                {
                    return pi.GetValue(target, null);
                }
            }
            catch { }
            return null;
        }

        private static void SetPropertyRecursive(object target, string name, object value)
        {
            try
            {
                PropertyInfo pi = FindProperty(target.GetType(), name);
                if (pi != null && pi.CanWrite)
                {
                    pi.SetValue(target, value, null);
                }
            }
            catch { }
        }

        private static object GetFieldRecursive(object target, string name)
        {
            try
            {
                FieldInfo fi = FindField(target.GetType(), name);
                if (fi != null)
                {
                    return fi.GetValue(target);
                }
            }
            catch { }
            return null;
        }

        private static void SetFieldRecursive(object target, string name, object value)
        {
            try
            {
                FieldInfo fi = FindField(target.GetType(), name);
                if (fi != null)
                {
                    fi.SetValue(target, value);
                }
            }
            catch { }
        }
    }
}
