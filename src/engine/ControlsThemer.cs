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
        public bool HasUseVisualStyleBackColor;
        public bool UseVisualStyleBackColor;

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

        // Panel BackgroundImage
        public bool HasBackgroundImage;
        public Image BackgroundImage;

        // FlatTabControl / HeaderPanel / TreeViewAdv / PropertyGrid reflection values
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

        private static readonly ConditionalWeakTable<Control, object> HookedForeColorControls =
            new ConditionalWeakTable<Control, object>();

        private static readonly ConditionalWeakTable<Label, object> HookedDisabledLabels =
            new ConditionalWeakTable<Label, object>();

        private static readonly ConditionalWeakTable<ButtonBase, CheckRadioState> HookedCheckRadios =
            new ConditionalWeakTable<ButtonBase, CheckRadioState>();

        private static readonly ConditionalWeakTable<GroupBox, object> HookedGroupBoxes =
            new ConditionalWeakTable<GroupBox, object>();

        private static readonly ConditionalWeakTable<Control, object> HookedBevels =
            new ConditionalWeakTable<Control, object>();

        private static readonly ConditionalWeakTable<object, Bitmap[]> OriginalNodeCheckBoxes =
            new ConditionalWeakTable<object, Bitmap[]>();

        private static readonly ConditionalWeakTable<object, ThemePalette> ThemedNodeCheckBoxes =
            new ConditionalWeakTable<object, ThemePalette>();

        private sealed class CheckRadioState
        {
            public bool Hovered;
        }

        private static ThemePalette _currentPalette;
        private static bool _darkEnabled;
        private static bool _rebuildingHtml;
        private static bool _applyingControl;
        private static Color _cachedTreeSelColor;
        private static SolidBrush _cachedTreeSelBrush;
        private static ThemePalette _cachedCheckBmpPalette;
        private static Bitmap _cachedCheckBmp;
        private static Bitmap _cachedUncheckBmp;
        private static Bitmap _cachedUnknownBmp;

        public static void SetActiveState(ThemePalette palette, bool enabled)
        {
            _currentPalette = palette;
            _darkEnabled = enabled;
            CanvasDarkModeHook.SetState(palette, enabled);
            HeaderPanelDarkHook.SetState(palette, enabled);
            CollapsingPanelDarkHook.SetState(palette, enabled);
            DarkTabControlHook.SetState(palette, enabled);
            DarkComboBoxHook.SetState(palette, enabled);
            TreeViewAdvDarkHook.SetState(palette, enabled);
            FlatTabScrollerDarkHook.SetState(palette, enabled);
            DiagramCanvasDarkHook.SetState(palette, enabled);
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
                    return ScintillaThemer.GetDefaultBackColorBgr(c, c.Handle) != ScintillaThemer.ToBgr(p.EditorBg) ||
                           ScintillaThemer.GetDefaultForeColorBgr(c, c.Handle) != ScintillaThemer.ToBgr(p.EditorFg);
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
                    object topTxt = GetFieldRecursive(c, "topNormalTabTextColor");
                    if (topTxt is Color && IsDarkTextColor((Color)topTxt)) return true;
                    object botTxt = GetFieldRecursive(c, "bottomTabTextColor");
                    if (botTxt is Color && IsDarkTextColor((Color)botTxt)) return true;
                    object topSelTxt = GetFieldRecursive(c, "topNormalTabSelectedFocusedTextColor");
                    if (topSelTxt is Color && IsDarkTextColor((Color)topSelTxt)) return true;
                    object tabStyleObj = GetPropertyRecursive(c, "TabStyle");
                    if (tabStyleObj != null && string.Equals(tabStyleObj.ToString(), "TopTransparent", StringComparison.Ordinal)) return true;
                    if (IsDarkTextColor(c.ForeColor)) return true;
                    return false;
                }
                if (IsTypeOrSubclass(t, "MySQL.Controls.HeaderPanel"))
                {
                    object hc = GetPropertyRecursive(c, "HeaderColor");
                    if (hc is Color && IsLightColor((Color)hc)) return true;
                    if (IsLightColor(c.BackColor) || IsDarkTextColor(c.ForeColor)) return true;
                    return false;
                }
                if (IsTypeOrSubclass(t, "MySQL.Utilities.CollapsingPanel"))
                {
                    if (c.BackColor != Color.White || IsDarkTextColor(c.ForeColor)) return true;
                    SolidBrush fdb = GetFieldRecursive(c, "fontDarkBrush") as SolidBrush;
                    if (fdb != null && IsLightColor(fdb.Color)) return true;
                    return false;
                }
                if (IsTypeOrSubclass(t, "Aga.Controls.Tree.TreeViewAdv"))
                {
                    if (IsLightColor(c.BackColor) || IsDarkTextColor(c.ForeColor)) return true;
                    if (IsTypeOrSubclass(t, "MformsTree"))
                    {
                        object alt = GetFieldRecursive(c, "alternateRowColors");
                        if (alt is bool && (bool)alt) return true;
                    }
                    object nodeControls = GetPropertyRecursive(c, "NodeControls");
                    IEnumerable enumerable = nodeControls as IEnumerable;
                    if (enumerable != null)
                    {
                        foreach (object nc in enumerable)
                        {
                            if (nc == null) continue;
                            if (nc.GetType().GetEvent("DrawText") != null)
                            {
                                object dummy;
                                if (!HookedNodeControls.TryGetValue(nc, out dummy)) return true;
                            }
                            if (IsTypeOrSubclass(nc.GetType(), "Aga.Controls.Tree.NodeControls.NodeCheckBox"))
                            {
                                ThemePalette themedPal;
                                if (!ThemedNodeCheckBoxes.TryGetValue(nc, out themedPal) || !object.ReferenceEquals(themedPal, p))
                                {
                                    return true;
                                }
                            }
                        }
                    }
                    return false;
                }
                if (IsTypeOrSubclass(t, "HtmlRenderer.HtmlPanel") || IsTypeOrSubclass(t, "HtmlRenderer.HtmlLabel"))
                {
                    if (IsLightColor(c.BackColor) || IsDarkTextColor(c.ForeColor)) return true;
                    object ss = GetPropertyRecursive(c, "BaseStylesheet");
                    string s = ss as string;
                    if (string.IsNullOrEmpty(s) || s.IndexOf(CssMarker, StringComparison.Ordinal) < 0) return true;
                    return false;
                }
                if (c is ToolStrip)
                {
                    ToolStrip ts = (ToolStrip)c;
                    if (activeRenderer != null && ts.Renderer != activeRenderer) return true;
                    if (IsLightColor(ts.BackColor) || IsDarkTextColor(ts.ForeColor)) return true;
                    if (NeedsToolStripItemsReapply(ts.Items)) return true;
                    return false;
                }
                if (c is ToolStripPanel)
                {
                    ToolStripPanel tsp = (ToolStripPanel)c;
                    if (activeRenderer != null && tsp.Renderer != activeRenderer) return true;
                    if (IsLightColor(tsp.BackColor) || IsDarkTextColor(tsp.ForeColor)) return true;
                    return false;
                }
                if (c is DataGridView)
                {
                    DataGridView dgv = (DataGridView)c;
                    if (IsLightColor(dgv.BackgroundColor) ||
                        IsLightColor(dgv.DefaultCellStyle.BackColor) ||
                        IsLightColor(dgv.ColumnHeadersDefaultCellStyle.BackColor) ||
                        IsDarkTextColor(dgv.ForeColor) ||
                        IsDarkTextColor(dgv.DefaultCellStyle.ForeColor) ||
                        IsDarkTextColor(dgv.ColumnHeadersDefaultCellStyle.ForeColor) ||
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
                    if (IsLightColor(c.BackColor) || IsDarkTextColor(c.ForeColor)) return true;
                    object pc = GetFieldRecursive(c, "placeholderColor");
                    if (pc is Color && IsDarkTextColor((Color)pc)) return true;
                    object tc = GetFieldRecursive(c, "textColor");
                    if (tc is Color && IsDarkTextColor((Color)tc)) return true;
                    return false;
                }
                if (c is ListView)
                {
                    ListView lv = (ListView)c;
                    if (IsLightColor(lv.BackColor) || IsDarkTextColor(lv.ForeColor)) return true;
                    return NeedsListViewItemReapply(lv);
                }
                if (c is TreeView)
                {
                    TreeView tv = (TreeView)c;
                    if (IsLightColor(tv.BackColor) || IsDarkTextColor(tv.ForeColor)) return true;
                    int budget = 200;
                    return NeedsTreeNodeReapply(tv.Nodes, ref budget);
                }
                if (c is PropertyGrid)
                {
                    PropertyGrid pg = (PropertyGrid)c;
                    return IsLightColor(pg.ViewBackColor) || IsDarkTextColor(pg.ViewForeColor) ||
                           IsLightColor(pg.BackColor) || IsDarkTextColor(pg.ForeColor);
                }
                if (c is SplitContainer)
                {
                    SplitContainer sc = (SplitContainer)c;
                    return IsLightColor(sc.BackColor) ||
                           IsLightColor(sc.Panel1.BackColor) ||
                           IsLightColor(sc.Panel2.BackColor) ||
                           IsDarkTextColor(sc.ForeColor) ||
                           IsDarkTextColor(sc.Panel1.ForeColor) ||
                           IsDarkTextColor(sc.Panel2.ForeColor);
                }
                if (c is ComboBox)
                {
                    ComboBox cb = (ComboBox)c;
                    return cb.FlatStyle != FlatStyle.Flat || IsLightColor(cb.BackColor) || IsDarkTextColor(cb.ForeColor);
                }
                if (c is TextBoxBase || c is ListBox || c is UpDownBase)
                {
                    return IsLightColor(c.BackColor) || IsDarkTextColor(c.ForeColor);
                }
                if (c is CheckBox || c is RadioButton)
                {
                    ButtonBase bb = (ButtonBase)c;
                    if (bb.FlatStyle == FlatStyle.System) return true;
                    return IsDarkTextColor(c.ForeColor) || (c.BackColor != Color.Transparent && IsLightColor(c.BackColor));
                }
                if (c is Label || c is LinkLabel || c is GroupBox || c is Button)
                {
                    return IsDarkTextColor(c.ForeColor) || (c.BackColor != Color.Transparent && IsLightColor(c.BackColor));
                }
                if (c is Panel && c.BackgroundImage != null && IsLightBackgroundTexture(c.BackgroundImage))
                {
                    return true;
                }
                if (c is TabControl)
                {
                    return IsDarkTextColor(c.ForeColor);
                }
                if (c is Form || c is TabPage || c is Panel || c is UserControl || c is ScrollableControl)
                {
                    return IsDarkTextColor(c.ForeColor) || (c.BackColor != Color.Transparent && IsLightColor(c.BackColor));
                }
                return IsDarkTextColor(c.ForeColor) || (c.BackColor != Color.Transparent && IsLightColor(c.BackColor));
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

            bool prevApplying = _applyingControl;
            _applyingControl = true;
            try
            {
                ApplyToControlCore(c, p, renderer);
            }
            finally
            {
                _applyingControl = prevApplying;
            }
        }

        private static void ApplyToControlCore(Control c, ThemePalette p, DarkToolStripRenderer renderer)
        {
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
            if (IsTypeOrSubclass(type, "MySQL.GUI.Mdc.WindowsCanvasViewerPanel"))
            {
                c.BackColor = p.BgBase;
                c.ForeColor = p.TextPrimary;
                DiagramCanvasDarkHook.Attach(c);
                c.Invalidate(true);
                return;
            }
            if (IsTypeOrSubclass(type, "MySQL.Controls.DrawablePanel") &&
                string.Equals(c.Name, "miniViewHost", StringComparison.OrdinalIgnoreCase))
            {
                c.BackColor = p.BgBase;
                c.ForeColor = p.TextPrimary;
                DiagramCanvasDarkHook.Attach(c);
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
            if (IsTypeOrSubclass(type, "MySQL.Utilities.Bevel"))
            {
                c.BackColor = p.BgSurface;
                c.ForeColor = p.TextPrimary;
                HookBevelPaint(c);
                c.Invalidate(true);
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
                tc.BackColor = p.TabBarBg;
                tc.ForeColor = p.TabActiveText;
                DarkTabControlHook.Attach(tc);
                HookForeColorGuard(tc);
                tc.Invalidate(true);
                return;
            }

            if (c is TabPage)
            {
                c.BackColor = p.BgBase;
                c.ForeColor = p.TextPrimary;
                HookForeColorGuard(c);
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
                if (tb is RichTextBox)
                {
                    ApplyRichTextBoxColors((RichTextBox)tb, p);
                }
                HookForeColorGuard(tb);
                NativeDarkMode.SetScrollbarsDark(tb.Handle, true);
                return;
            }

            if (c is UpDownBase)
            {
                UpDownBase ud = (UpDownBase)c;
                ud.BackColor = p.BgInput;
                ud.ForeColor = p.TextPrimary;
                if (ud.BorderStyle == BorderStyle.Fixed3D)
                {
                    ud.BorderStyle = BorderStyle.FixedSingle;
                }
                HookForeColorGuard(ud);
                return;
            }

            if (c is ComboBox)
            {
                ComboBox cb = (ComboBox)c;
                cb.BackColor = p.BgInput;
                cb.ForeColor = p.TextPrimary;
                cb.FlatStyle = FlatStyle.Flat;
                DarkComboBoxHook.Attach(cb);
                DarkComboBoxHook.RefreshCombo(cb);
                HookForeColorGuard(cb);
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
                HookForeColorGuard(btn);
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
                if (chk.Appearance == Appearance.Button)
                {
                    chk.BackColor = chk.Checked ? p.BgSelected : p.BgElevated;
                    chk.FlatStyle = FlatStyle.Flat;
                    chk.FlatAppearance.BorderColor = p.Border;
                    chk.FlatAppearance.MouseOverBackColor = p.BgHover;
                    chk.FlatAppearance.MouseDownBackColor = p.BgSelected;
                }
                else
                {
                    if (chk.FlatStyle == FlatStyle.System)
                    {
                        chk.FlatStyle = FlatStyle.Standard;
                    }
                    chk.UseVisualStyleBackColor = false;
                    HookDarkCheckRadioPaint(chk);
                    chk.Invalidate();
                }
                HookForeColorGuard(chk);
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
                if (rb.Appearance == Appearance.Button)
                {
                    rb.BackColor = rb.Checked ? p.BgSelected : p.BgElevated;
                    rb.FlatStyle = FlatStyle.Flat;
                    rb.FlatAppearance.BorderColor = p.Border;
                    rb.FlatAppearance.MouseOverBackColor = p.BgHover;
                    rb.FlatAppearance.MouseDownBackColor = p.BgSelected;
                }
                else
                {
                    if (rb.FlatStyle == FlatStyle.System)
                    {
                        rb.FlatStyle = FlatStyle.Standard;
                    }
                    rb.UseVisualStyleBackColor = false;
                    HookDarkCheckRadioPaint(rb);
                    rb.Invalidate();
                }
                HookForeColorGuard(rb);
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
                HookDisabledLabelPaint(ll);
                HookForeColorGuard(ll);
                return;
            }

            if (c is Label)
            {
                Label lbl = (Label)c;
                lbl.ForeColor = ResolveReadableForeColor(lbl.ForeColor, p);
                if (lbl.BackColor != Color.Transparent && IsLightColor(lbl.BackColor))
                {
                    lbl.BackColor = p.BgSurface;
                }
                HookDisabledLabelPaint(lbl);
                HookForeColorGuard(lbl);
                return;
            }

            if (c is ListView)
            {
                ListView lv = (ListView)c;
                lv.BackColor = p.BgSurface;
                lv.ForeColor = p.TextPrimary;
                ThemeListViewItems(lv, p);
                HookForeColorGuard(lv);
                NativeDarkMode.SetListViewDark(lv.Handle, true);
                NativeDarkMode.SetScrollbarsDark(lv.Handle, true);
                return;
            }

            if (c is TreeView)
            {
                TreeView tv = (TreeView)c;
                tv.BackColor = p.BgSurface;
                tv.ForeColor = p.TextPrimary;
                tv.LineColor = p.Border;
                ThemeTreeViewNodes(tv.Nodes, p);
                HookForeColorGuard(tv);
                NativeDarkMode.SetScrollbarsDark(tv.Handle, true);
                return;
            }

            if (c is ListBox)
            {
                ListBox lb = (ListBox)c;
                lb.BackColor = p.BgInput;
                lb.ForeColor = p.TextPrimary;
                HookForeColorGuard(lb);
                NativeDarkMode.SetScrollbarsDark(lb.Handle, true);
                return;
            }

            if (c is PropertyGrid)
            {
                ApplyPropertyGrid((PropertyGrid)c, p);
                HookForeColorGuard(c);
                return;
            }

            if (c is GroupBox)
            {
                GroupBox gb = (GroupBox)c;
                gb.BackColor = p.BgSurface;
                gb.ForeColor = p.TextPrimary;
                HookGroupBoxPaint(gb);
                HookForeColorGuard(gb);
                return;
            }

            if (c is Panel || c is UserControl || c is ScrollableControl)
            {
                if (c is Panel && c.BackgroundImage != null && IsLightBackgroundTexture(c.BackgroundImage))
                {
                    c.BackgroundImage = null;
                    c.BackColor = p.BgElevated;
                }
                else if (c.BackColor != Color.Transparent)
                {
                    c.BackColor = p.BgSurface;
                }
                c.ForeColor = p.TextPrimary;
                HookForeColorGuard(c);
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
                HookForeColorGuard(c);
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

                if (orig.HasBackgroundImage)
                {
                    c.BackgroundImage = orig.BackgroundImage;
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
                if (c is ButtonBase && orig.HasUseVisualStyleBackColor)
                {
                    ((ButtonBase)c).UseVisualStyleBackColor = orig.UseVisualStyleBackColor;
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

                if (c is ListView)
                {
                    ListView lv = (ListView)c;
                    NativeDarkMode.SetListViewDark(lv.Handle, false);
                    RestoreListViewItems(lv);
                }
                if (c is TreeView)
                {
                    RestoreTreeViewNodes(((TreeView)c).Nodes);
                }
                if (IsTypeOrSubclass(c.GetType(), "Aga.Controls.Tree.TreeViewAdv"))
                {
                    RestoreNodeCheckBoxes(c);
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

            if (c is Panel && c.BackgroundImage != null)
            {
                orig.HasBackgroundImage = true;
                orig.BackgroundImage = c.BackgroundImage;
            }
            if (c is PropertyGrid)
            {
                orig.CustomValues = new Dictionary<string, object>();
                string[] pgProps = new string[]
                {
                    "ViewBackColor", "ViewForeColor", "LineColor", "CategoryForeColor",
                    "HelpBackColor", "HelpForeColor", "CommandsBackColor", "CommandsForeColor",
                    "CommandsLinkColor", "CommandsActiveLinkColor", "DisabledItemForeColor"
                };
                foreach (string pn in pgProps)
                {
                    SaveProp(c, orig.CustomValues, pn);
                }
            }

            if (c is TextBoxBase)
            {
                orig.HasBorderStyle = true;
                orig.BorderStyle = ((TextBoxBase)c).BorderStyle;
            }
            if (c is ButtonBase)
            {
                orig.HasFlatStyle = true;
                orig.FlatStyle = ((ButtonBase)c).FlatStyle;
                orig.HasUseVisualStyleBackColor = true;
                orig.UseVisualStyleBackColor = ((ButtonBase)c).UseVisualStyleBackColor;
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
                SaveProp(c, orig.CustomValues, "TabStyle");
                SaveField(c, orig.CustomValues, "darkCloseButton");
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

            // TopTransparent draws tab labels with hardcoded Color.Black in Win32.DrawTextOnGlass; switch to TopNormal
            object tabStyleObj = GetPropertyRecursive(c, "TabStyle");
            if (tabStyleObj != null && string.Equals(tabStyleObj.ToString(), "TopTransparent", StringComparison.Ordinal))
            {
                try
                {
                    object topNormal = Enum.Parse(tabStyleObj.GetType(), "TopNormal");
                    SetPropertyRecursive(c, "TabStyle", topNormal);
                }
                catch
                {
                }
            }

            // Use light close button bitmap on dark tabs so 'x' icon is visible
            object lightClose = GetFieldRecursive(c, "lightCloseButton");
            if (lightClose is Bitmap)
            {
                SetFieldRecursive(c, "darkCloseButton", lightClose);
            }

            FlatTabScrollerDarkHook.AttachToTabControl(c);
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
            // Keep BackColor white and fontDarkBrush black so CollapsingPanel.OnPaint draws onto a clean neutral
            // surface and CollapsingPanelDarkHook's LUT remaps them to p.BgSurface / p.TextPrimary without flicker or loop
            c.BackColor = Color.White;
            c.ForeColor = p.TextPrimary;
            SetFieldRecursive(c, "fontDarkBrush", Brushes.Black);
            CollapsingPanelDarkHook.Attach(c);
            HookForeColorGuard(c);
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
            TreeViewAdvDarkHook.Attach(c);
            HookForeColorGuard(c);
            NativeDarkMode.SetScrollbarsDark(c.Handle, true);

            // Hook DrawText on NodeControls & replace bright white NodeCheckBox bitmaps
            try
            {
                object nodeControls = GetPropertyRecursive(c, "NodeControls");
                IEnumerable enumerable = nodeControls as IEnumerable;
                if (enumerable != null)
                {
                    Bitmap darkChk, darkUnchk, darkUnk;
                    GetDarkCheckBoxBitmaps(p, out darkChk, out darkUnchk, out darkUnk);

                    foreach (object nc in enumerable)
                    {
                        if (nc == null) continue;

                        if (IsTypeOrSubclass(nc.GetType(), "Aga.Controls.Tree.NodeControls.NodeCheckBox"))
                        {
                            Bitmap[] origBmps;
                            if (!OriginalNodeCheckBoxes.TryGetValue(nc, out origBmps))
                            {
                                origBmps = new Bitmap[]
                                {
                                    GetFieldRecursive(nc, "_check") as Bitmap,
                                    GetFieldRecursive(nc, "_uncheck") as Bitmap,
                                    GetFieldRecursive(nc, "_unknown") as Bitmap
                                };
                                try { OriginalNodeCheckBoxes.Add(nc, origBmps); } catch { }
                            }
                            SetFieldRecursive(nc, "_check", darkChk);
                            SetFieldRecursive(nc, "_uncheck", darkUnchk);
                            SetFieldRecursive(nc, "_unknown", darkUnk);
                            try
                            {
                                ThemedNodeCheckBoxes.Remove(nc);
                                ThemedNodeCheckBoxes.Add(nc, p);
                            }
                            catch { }
                        }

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
                Logger.Error("ApplyTreeViewAdv NodeControl hook failed", ex);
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
                SetPropertyRecursive(drawArgs, "TextColor", isSelected ? _currentPalette.GridSelectionText : _currentPalette.TextPrimary);
                if (isSelected)
                {
                    SetPropertyRecursive(drawArgs, "BackgroundBrush", GetCachedTreeSelectionBrush(_currentPalette.BgSelected));
                }
            }
            catch
            {
            }
        }

        private static SolidBrush GetCachedTreeSelectionBrush(Color c)
        {
            if (_cachedTreeSelBrush == null || _cachedTreeSelColor != c)
            {
                _cachedTreeSelColor = c;
                _cachedTreeSelBrush = new SolidBrush(c);
            }
            return _cachedTreeSelBrush;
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

            foreach (DataGridViewColumn col in dgv.Columns)
            {
                if (col != null && col.HasDefaultCellStyle)
                {
                    if (col.DefaultCellStyle.BackColor.IsEmpty || IsLightColor(col.DefaultCellStyle.BackColor))
                    {
                        col.DefaultCellStyle.BackColor = p.GridBg;
                    }
                    if (col.DefaultCellStyle.ForeColor.IsEmpty || IsDarkTextColor(col.DefaultCellStyle.ForeColor))
                    {
                        col.DefaultCellStyle.ForeColor = p.TextPrimary;
                    }
                    col.DefaultCellStyle.SelectionBackColor = p.GridSelectionBg;
                    col.DefaultCellStyle.SelectionForeColor = p.GridSelectionText;
                }
            }

            HookGridCellFormatting(dgv);
            HookForeColorGuard(dgv);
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
                    if (e.CellStyle.ForeColor.IsEmpty || IsDarkTextColor(e.CellStyle.ForeColor))
                    {
                        e.CellStyle.ForeColor = _currentPalette.TextPrimary;
                    }
                    e.CellStyle.SelectionBackColor = _currentPalette.GridSelectionBg;
                    e.CellStyle.SelectionForeColor = _currentPalette.GridSelectionText;
                };
                dgv.EditingControlShowing += delegate(object sender, DataGridViewEditingControlShowingEventArgs e)
                {
                    if (!_darkEnabled || _currentPalette == null || e == null || e.Control == null)
                    {
                        return;
                    }
                    ApplyToControl(e.Control, _currentPalette, null);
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
                "p, div, span, li, td, th, h1, h2, h3, h4, h5, h6, b, strong, em, font, label, dt, dd, ul, ol, small, i, u, s, blockquote, caption, summary {{ color: {1} !important; }} " +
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
                    if (cb.ComboBox != null)
                    {
                        cb.ComboBox.BackColor = p.BgInput;
                        cb.ComboBox.ForeColor = p.TextPrimary;
                        cb.ComboBox.FlatStyle = FlatStyle.Flat;
                        DarkComboBoxHook.Attach(cb.ComboBox);
                    }
                }
            }
        }

        private static bool NeedsToolStripItemsReapply(ToolStripItemCollection items)
        {
            if (items == null) return false;
            foreach (ToolStripItem item in items)
            {
                if (item == null) continue;
                if (IsDarkTextColor(item.ForeColor)) return true;
                ToolStripTextBox tb = item as ToolStripTextBox;
                if (tb != null && (IsLightColor(tb.BackColor) || IsDarkTextColor(tb.ForeColor))) return true;
                ToolStripComboBox cb = item as ToolStripComboBox;
                if (cb != null && (IsLightColor(cb.BackColor) || IsDarkTextColor(cb.ForeColor))) return true;
            }
            return false;
        }

        public static int GetLuminance(Color c)
        {
            return (c.R * 299 + c.G * 587 + c.B * 114) / 1000;
        }

        public static bool IsLightColor(Color c)
        {
            if (c == Color.Transparent || c.A == 0)
            {
                return false;
            }
            return GetLuminance(c) > 155;
        }

        public static bool IsDarkTextColor(Color c)
        {
            if (c == Color.Transparent || c.A == 0)
            {
                return false;
            }
            return GetLuminance(c) < 115;
        }

        private static Color GetReadableDisabledText(ThemePalette p)
        {
            Color disText = p.TextMuted;
            if (GetLuminance(disText) - GetLuminance(p.BgSurface) < 75)
            {
                disText = CanvasDarkModeHook.LerpColor(disText, p.TextSecondary, 0.55f);
            }
            return disText;
        }

        private static Color ResolveControlBackground(Control ctrl, ThemePalette p)
        {
            Control cur = ctrl;
            while (cur != null)
            {
                if (cur.BackColor != Color.Transparent && cur.BackColor.A > 0 && !IsLightColor(cur.BackColor))
                {
                    return cur.BackColor;
                }
                cur = cur.Parent;
            }
            return p.BgSurface;
        }

        private static void GetDarkCheckBoxBitmaps(ThemePalette p, out Bitmap checkBmp, out Bitmap uncheckBmp, out Bitmap unknownBmp)
        {
            if (_cachedCheckBmpPalette == p && _cachedCheckBmp != null && _cachedUncheckBmp != null && _cachedUnknownBmp != null)
            {
                checkBmp = _cachedCheckBmp;
                uncheckBmp = _cachedUncheckBmp;
                unknownBmp = _cachedUnknownBmp;
                return;
            }

            const int size = 13;
            Bitmap unchk = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(unchk))
            using (SolidBrush bg = new SolidBrush(p.BgInput))
            using (Pen border = new Pen(p.Border))
            {
                g.FillRectangle(bg, 0, 0, size, size);
                g.DrawRectangle(border, 0, 0, size - 1, size - 1);
            }

            Bitmap chk = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(chk))
            using (SolidBrush bg = new SolidBrush(p.Accent))
            using (Pen border = new Pen(p.Accent))
            using (Pen ckPen = new Pen(p.AccentText, 1.8f))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillRectangle(bg, 0, 0, size, size);
                g.DrawRectangle(border, 0, 0, size - 1, size - 1);
                g.DrawLines(ckPen, new Point[]
                {
                    new Point(3, 6),
                    new Point(5, 9),
                    new Point(10, 3)
                });
            }

            Bitmap unk = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(unk))
            using (SolidBrush bg = new SolidBrush(p.BgElevated))
            using (Pen border = new Pen(p.Border))
            using (SolidBrush bar = new SolidBrush(p.TextSecondary))
            {
                g.FillRectangle(bg, 0, 0, size, size);
                g.DrawRectangle(border, 0, 0, size - 1, size - 1);
                g.FillRectangle(bar, 3, 5, size - 6, 3);
            }

            _cachedCheckBmpPalette = p;
            _cachedCheckBmp = chk;
            _cachedUncheckBmp = unchk;
            _cachedUnknownBmp = unk;
            checkBmp = chk;
            uncheckBmp = unchk;
            unknownBmp = unk;
        }

        private static void RestoreNodeCheckBoxes(Control tree)
        {
            try
            {
                object nodeControls = GetPropertyRecursive(tree, "NodeControls");
                IEnumerable enumerable = nodeControls as IEnumerable;
                if (enumerable == null) return;
                foreach (object nc in enumerable)
                {
                    if (nc == null) continue;
                    Bitmap[] origBmps;
                    if (OriginalNodeCheckBoxes.TryGetValue(nc, out origBmps) && origBmps != null && origBmps.Length == 3)
                    {
                        SetFieldRecursive(nc, "_check", origBmps[0]);
                        SetFieldRecursive(nc, "_uncheck", origBmps[1]);
                        SetFieldRecursive(nc, "_unknown", origBmps[2]);
                        ThemedNodeCheckBoxes.Remove(nc);
                    }
                }
            }
            catch
            {
            }
        }

        private static Color ResolveReadableForeColor(Color current, ThemePalette p)
        {
            if (current.R > 160 && current.G < 70 && current.B < 70)
            {
                return Color.FromArgb(248, 113, 113);
            }
            if (current == Color.FromArgb(248, 113, 113))
            {
                return current;
            }
            return p.TextPrimary;
        }

        private static bool IsLightBackgroundTexture(Image img)
        {
            Bitmap bmp = img as Bitmap;
            if (bmp == null || bmp.Width <= 0 || bmp.Height <= 0) return false;
            try
            {
                int sum = 0;
                int count = 0;
                for (int gy = 0; gy < 5; gy++)
                {
                    int y = (gy * (bmp.Height - 1)) / 4;
                    for (int gx = 0; gx < 5; gx++)
                    {
                        int x = (gx * (bmp.Width - 1)) / 4;
                        Color px = bmp.GetPixel(x, y);
                        if (px.A < 32) continue;
                        sum += GetLuminance(px);
                        count++;
                    }
                }
                return count > 0 && (sum / count) > 180;
            }
            catch
            {
                return false;
            }
        }

        private static void HookForeColorGuard(Control c)
        {
            if (c == null || c.IsDisposed) return;
            object dummy;
            if (HookedForeColorControls.TryGetValue(c, out dummy)) return;
            try
            {
                HookedForeColorControls.Add(c, new object());
                c.ForeColorChanged += delegate
                {
                    if (_applyingControl || !_darkEnabled || _currentPalette == null || c.IsDisposed)
                    {
                        return;
                    }
                    Color cur = c.ForeColor;
                    if (IsDarkTextColor(cur))
                    {
                        bool prev = _applyingControl;
                        _applyingControl = true;
                        try
                        {
                            c.ForeColor = ResolveReadableForeColor(cur, _currentPalette);
                        }
                        finally
                        {
                            _applyingControl = prev;
                        }
                    }
                };
            }
            catch
            {
            }
        }

        private static void HookDisabledLabelPaint(Label lbl)
        {
            if (lbl == null || lbl.IsDisposed) return;
            object dummy;
            if (HookedDisabledLabels.TryGetValue(lbl, out dummy)) return;
            try
            {
                HookedDisabledLabels.Add(lbl, new object());
                lbl.EnabledChanged += delegate
                {
                    if (!lbl.IsDisposed) lbl.Invalidate();
                };
                lbl.Paint += OnDisabledLabelPaint;
            }
            catch
            {
            }
        }

        private static void OnDisabledLabelPaint(object sender, PaintEventArgs e)
        {
            Label lbl = sender as Label;
            if (!_darkEnabled || _currentPalette == null || lbl == null || lbl.Enabled || lbl.IsDisposed)
            {
                return;
            }
            ThemePalette p = _currentPalette;
            Rectangle rect = lbl.ClientRectangle;
            if (rect.Width <= 0 || rect.Height <= 0) return;

            Color bg = lbl.BackColor;
            if (bg == Color.Transparent)
            {
                if (lbl.Parent != null && lbl.Parent.BackColor != Color.Transparent && !IsLightColor(lbl.Parent.BackColor))
                {
                    bg = lbl.Parent.BackColor;
                }
                else
                {
                    bg = p.BgSurface;
                }
            }
            using (SolidBrush b = new SolidBrush(bg))
            {
                e.Graphics.FillRectangle(b, rect);
            }

            TextFormatFlags flags = MapTextAlign(lbl.TextAlign) | TextFormatFlags.WordBreak;
            if (!lbl.UseMnemonic) flags |= TextFormatFlags.NoPrefix;
            if (lbl.AutoEllipsis) flags |= TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(e.Graphics, lbl.Text ?? "", lbl.Font, rect, GetReadableDisabledText(p), flags);
        }

        private static void HookDarkCheckRadioPaint(ButtonBase ctrl)
        {
            if (ctrl == null || ctrl.IsDisposed) return;
            CheckRadioState existing;
            if (HookedCheckRadios.TryGetValue(ctrl, out existing)) return;
            try
            {
                CheckRadioState state = new CheckRadioState();
                HookedCheckRadios.Add(ctrl, state);
                ctrl.EnabledChanged += delegate { if (!ctrl.IsDisposed) ctrl.Invalidate(); };
                ctrl.MouseEnter += delegate { state.Hovered = true; if (!ctrl.IsDisposed) ctrl.Invalidate(); };
                ctrl.MouseLeave += delegate { state.Hovered = false; if (!ctrl.IsDisposed) ctrl.Invalidate(); };
                ctrl.GotFocus += delegate { if (!ctrl.IsDisposed) ctrl.Invalidate(); };
                ctrl.LostFocus += delegate { if (!ctrl.IsDisposed) ctrl.Invalidate(); };

                CheckBox chk = ctrl as CheckBox;
                if (chk != null)
                {
                    chk.CheckStateChanged += delegate { if (!chk.IsDisposed) chk.Invalidate(); };
                }
                RadioButton rb = ctrl as RadioButton;
                if (rb != null)
                {
                    rb.CheckedChanged += delegate { if (!rb.IsDisposed) rb.Invalidate(); };
                }

                ctrl.Paint += OnDarkCheckRadioPaint;
            }
            catch
            {
            }
        }

        private static void OnDarkCheckRadioPaint(object sender, PaintEventArgs e)
        {
            ButtonBase ctrl = sender as ButtonBase;
            if (!_darkEnabled || _currentPalette == null || ctrl == null || ctrl.IsDisposed)
            {
                return;
            }

            CheckBox chk = ctrl as CheckBox;
            RadioButton rb = ctrl as RadioButton;
            if ((chk != null && chk.Appearance == Appearance.Button) ||
                (rb != null && rb.Appearance == Appearance.Button))
            {
                return;
            }

            ThemePalette p = _currentPalette;
            Rectangle rect = ctrl.ClientRectangle;
            if (rect.Width <= 0 || rect.Height <= 0) return;

            Color bg = ResolveControlBackground(ctrl, p);
            using (SolidBrush b = new SolidBrush(bg))
            {
                e.Graphics.FillRectangle(b, rect);
            }

            CheckRadioState state;
            bool hovered = HookedCheckRadios.TryGetValue(ctrl, out state) && state.Hovered;
            bool enabled = ctrl.Enabled;
            Color disabledText = GetReadableDisabledText(p);

            const int boxSize = 13;
            int boxY = Math.Max(0, (rect.Height - boxSize) / 2);
            Rectangle boxRect = new Rectangle(1, boxY, boxSize, boxSize);

            if (chk != null)
            {
                bool isChecked = chk.CheckState == CheckState.Checked;
                bool isIndet = chk.CheckState == CheckState.Indeterminate;
                Color boxBgColor = enabled
                    ? (isChecked ? p.Accent : p.BgInput)
                    : (isChecked || isIndet ? p.BgElevated : p.BgSurface);
                Color borderColor = enabled
                    ? (isChecked ? p.Accent : (hovered || ctrl.Focused ? p.BorderFocused : p.Border))
                    : p.Border;

                using (SolidBrush boxBg = new SolidBrush(boxBgColor))
                {
                    e.Graphics.FillRectangle(boxBg, boxRect);
                }
                using (Pen borderPen = new Pen(borderColor))
                {
                    e.Graphics.DrawRectangle(borderPen, boxRect.X, boxRect.Y, boxRect.Width - 1, boxRect.Height - 1);
                }
                if (isChecked)
                {
                    Color ckColor = enabled ? p.AccentText : disabledText;
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    using (Pen ckPen = new Pen(ckColor, 1.8f))
                    {
                        e.Graphics.DrawLines(ckPen, new Point[]
                        {
                            new Point(boxRect.X + 3, boxRect.Y + 6),
                            new Point(boxRect.X + 5, boxRect.Y + 9),
                            new Point(boxRect.X + 10, boxRect.Y + 3)
                        });
                    }
                }
                else if (isIndet)
                {
                    using (SolidBrush ind = new SolidBrush(enabled ? p.Accent : disabledText))
                    {
                        e.Graphics.FillRectangle(ind, boxRect.X + 3, boxRect.Y + 3, boxSize - 6, boxSize - 6);
                    }
                }
            }
            else if (rb != null)
            {
                bool isChecked = rb.Checked;
                Color rbBgColor = enabled ? p.BgInput : p.BgSurface;
                Color borderColor = enabled
                    ? (isChecked ? p.Accent : (hovered || ctrl.Focused ? p.BorderFocused : p.Border))
                    : p.Border;

                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (SolidBrush rbBg = new SolidBrush(rbBgColor))
                {
                    e.Graphics.FillEllipse(rbBg, boxRect);
                }
                using (Pen borderPen = new Pen(borderColor))
                {
                    e.Graphics.DrawEllipse(borderPen, boxRect.X, boxRect.Y, boxRect.Width - 1, boxRect.Height - 1);
                }
                if (isChecked)
                {
                    using (SolidBrush dot = new SolidBrush(enabled ? p.Accent : disabledText))
                    {
                        e.Graphics.FillEllipse(dot, boxRect.X + 3, boxRect.Y + 3, boxSize - 7, boxSize - 7);
                    }
                }
            }

            Rectangle textRect = new Rectangle(boxSize + 5, 0, Math.Max(1, rect.Width - boxSize - 6), rect.Height);
            TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak;
            if (!ctrl.UseMnemonic) flags |= TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(e.Graphics, ctrl.Text ?? "", ctrl.Font, textRect, enabled ? p.TextPrimary : disabledText, flags);
        }

        private static void HookGroupBoxPaint(GroupBox gb)
        {
            if (gb == null || gb.IsDisposed) return;
            object dummy;
            if (HookedGroupBoxes.TryGetValue(gb, out dummy)) return;
            try
            {
                HookedGroupBoxes.Add(gb, new object());
                gb.EnabledChanged += delegate
                {
                    if (!gb.IsDisposed) gb.Invalidate();
                };
                gb.Paint += OnGroupBoxPaint;
            }
            catch
            {
            }
        }

        private static void OnGroupBoxPaint(object sender, PaintEventArgs e)
        {
            GroupBox gb = sender as GroupBox;
            if (!_darkEnabled || _currentPalette == null || gb == null || gb.IsDisposed)
            {
                return;
            }
            ThemePalette p = _currentPalette;
            Rectangle rect = gb.ClientRectangle;
            if (rect.Width <= 2 || rect.Height <= 2) return;

            Color bg = (gb.BackColor != Color.Transparent && !IsLightColor(gb.BackColor)) ? gb.BackColor : p.BgSurface;
            using (SolidBrush bgBrush = new SolidBrush(bg))
            {
                e.Graphics.FillRectangle(bgBrush, rect);
            }

            string text = gb.Text ?? "";
            Size textSize = string.IsNullOrEmpty(text)
                ? new Size(0, gb.Font.Height)
                : TextRenderer.MeasureText(e.Graphics, text, gb.Font, new Size(Math.Max(1, rect.Width - 16), rect.Height), TextFormatFlags.SingleLine);

            int topOffset = Math.Max(4, textSize.Height / 2);
            using (Pen borderPen = new Pen(p.Border))
            {
                e.Graphics.DrawRectangle(borderPen, 0, topOffset, rect.Width - 1, Math.Max(1, rect.Height - topOffset - 1));
            }

            if (!string.IsNullOrEmpty(text))
            {
                Rectangle textRect = new Rectangle(8, 0, Math.Min(textSize.Width + 4, Math.Max(1, rect.Width - 16)), textSize.Height);
                using (SolidBrush capBg = new SolidBrush(bg))
                {
                    e.Graphics.FillRectangle(capBg, textRect);
                }
                Color fg = gb.Enabled ? p.TextPrimary : GetReadableDisabledText(p);
                TextRenderer.DrawText(
                    e.Graphics,
                    text,
                    gb.Font,
                    textRect,
                    fg,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }
        }

        private static void HookBevelPaint(Control bevel)
        {
            if (bevel == null || bevel.IsDisposed) return;
            object dummy;
            if (HookedBevels.TryGetValue(bevel, out dummy)) return;
            try
            {
                HookedBevels.Add(bevel, new object());
                bevel.Paint += OnBevelPaint;
            }
            catch
            {
            }
        }

        private static void OnBevelPaint(object sender, PaintEventArgs e)
        {
            Control bevel = sender as Control;
            if (!_darkEnabled || _currentPalette == null || bevel == null || bevel.IsDisposed)
            {
                return;
            }
            ThemePalette p = _currentPalette;
            Rectangle rect = bevel.ClientRectangle;
            if (rect.Width <= 0 || rect.Height <= 0) return;

            using (SolidBrush bg = new SolidBrush(p.BgSurface))
            {
                e.Graphics.FillRectangle(bg, rect);
            }
            using (Pen linePen = new Pen(p.Border))
            {
                if (rect.Width >= rect.Height)
                {
                    int y = rect.Height / 2;
                    e.Graphics.DrawLine(linePen, 0, y, rect.Width - 1, y);
                }
                else
                {
                    int x = rect.Width / 2;
                    e.Graphics.DrawLine(linePen, x, 0, x, rect.Height - 1);
                }
            }
        }

        private static void ApplyRichTextBoxColors(RichTextBox rtb, ThemePalette p)
        {
            if (rtb == null || !rtb.ReadOnly || rtb.Focused) return;
            try
            {
                string rtf = rtb.Rtf;
                if (!string.IsNullOrEmpty(rtf) && rtf.IndexOf("\\red0\\green0\\blue0;", StringComparison.Ordinal) >= 0)
                {
                    string repl = string.Format("\\red{0}\\green{1}\\blue{2};",
                        p.TextPrimary.R, p.TextPrimary.G, p.TextPrimary.B);
                    rtb.Rtf = rtf.Replace("\\red0\\green0\\blue0;", repl);
                }
            }
            catch
            {
            }
        }

        private static void ApplyPropertyGrid(PropertyGrid pg, ThemePalette p)
        {
            pg.BackColor = p.BgSurface;
            pg.ForeColor = p.TextPrimary;
            pg.ViewBackColor = p.BgSurface;
            pg.ViewForeColor = p.TextPrimary;
            pg.LineColor = p.Border;
            pg.CategoryForeColor = p.TextPrimary;
            pg.HelpBackColor = p.BgElevated;
            pg.HelpForeColor = p.TextPrimary;
            pg.CommandsBackColor = p.BgSurface;
            pg.CommandsForeColor = p.TextPrimary;
            pg.CommandsLinkColor = p.Accent;
            pg.CommandsActiveLinkColor = p.BorderFocused;
            pg.DisabledItemForeColor = p.TextMuted;
        }

        private static void ThemeListViewItems(ListView lv, ThemePalette p)
        {
            if (lv == null || lv.VirtualMode) return;
            try
            {
                foreach (ListViewItem item in lv.Items)
                {
                    if (item == null) continue;
                    if (IsDarkTextColor(item.ForeColor))
                    {
                        item.ForeColor = p.TextPrimary;
                    }
                    if (item.BackColor != Color.Transparent && IsLightColor(item.BackColor))
                    {
                        item.BackColor = p.BgSurface;
                    }
                    if (!item.UseItemStyleForSubItems)
                    {
                        foreach (ListViewItem.ListViewSubItem sub in item.SubItems)
                        {
                            if (sub == null) continue;
                            if (IsDarkTextColor(sub.ForeColor))
                            {
                                sub.ForeColor = p.TextPrimary;
                            }
                            if (sub.BackColor != Color.Transparent && IsLightColor(sub.BackColor))
                            {
                                sub.BackColor = p.BgSurface;
                            }
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static bool NeedsListViewItemReapply(ListView lv)
        {
            if (lv == null || lv.VirtualMode) return false;
            try
            {
                int checkedCount = 0;
                foreach (ListViewItem item in lv.Items)
                {
                    if (item == null) continue;
                    if (IsDarkTextColor(item.ForeColor)) return true;
                    if (item.BackColor != Color.Transparent && IsLightColor(item.BackColor)) return true;
                    if (!item.UseItemStyleForSubItems)
                    {
                        foreach (ListViewItem.ListViewSubItem sub in item.SubItems)
                        {
                            if (sub == null) continue;
                            if (IsDarkTextColor(sub.ForeColor)) return true;
                            if (sub.BackColor != Color.Transparent && IsLightColor(sub.BackColor)) return true;
                        }
                    }
                    if (++checkedCount >= 200) break;
                }
            }
            catch
            {
            }
            return false;
        }

        private static void RestoreListViewItems(ListView lv)
        {
            if (lv == null || lv.VirtualMode) return;
            try
            {
                foreach (ListViewItem item in lv.Items)
                {
                    if (item == null) continue;
                    if (IsLightColor(item.ForeColor)) item.ForeColor = SystemColors.WindowText;
                    if (!IsLightColor(item.BackColor) && item.BackColor != Color.Empty && item.BackColor != Color.Transparent)
                    {
                        item.BackColor = Color.Empty;
                    }
                    if (!item.UseItemStyleForSubItems)
                    {
                        foreach (ListViewItem.ListViewSubItem sub in item.SubItems)
                        {
                            if (sub == null) continue;
                            if (IsLightColor(sub.ForeColor)) sub.ForeColor = SystemColors.WindowText;
                            if (!IsLightColor(sub.BackColor) && sub.BackColor != Color.Empty && sub.BackColor != Color.Transparent)
                            {
                                sub.BackColor = Color.Empty;
                            }
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static void ThemeTreeViewNodes(TreeNodeCollection nodes, ThemePalette p)
        {
            if (nodes == null) return;
            try
            {
                foreach (TreeNode node in nodes)
                {
                    if (node == null) continue;
                    if (IsDarkTextColor(node.ForeColor))
                    {
                        node.ForeColor = p.TextPrimary;
                    }
                    if (node.BackColor != Color.Transparent && IsLightColor(node.BackColor))
                    {
                        node.BackColor = p.BgSurface;
                    }
                    if (node.Nodes.Count > 0)
                    {
                        ThemeTreeViewNodes(node.Nodes, p);
                    }
                }
            }
            catch
            {
            }
        }

        private static bool NeedsTreeNodeReapply(TreeNodeCollection nodes, ref int budget)
        {
            if (nodes == null || budget <= 0) return false;
            try
            {
                foreach (TreeNode node in nodes)
                {
                    if (node == null) continue;
                    if (IsDarkTextColor(node.ForeColor)) return true;
                    if (node.BackColor != Color.Transparent && IsLightColor(node.BackColor)) return true;
                    if (--budget <= 0) return false;
                    if (node.Nodes.Count > 0 && NeedsTreeNodeReapply(node.Nodes, ref budget))
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static void RestoreTreeViewNodes(TreeNodeCollection nodes)
        {
            if (nodes == null) return;
            try
            {
                foreach (TreeNode node in nodes)
                {
                    if (node == null) continue;
                    if (IsLightColor(node.ForeColor)) node.ForeColor = Color.Empty;
                    if (!IsLightColor(node.BackColor) && node.BackColor != Color.Empty && node.BackColor != Color.Transparent)
                    {
                        node.BackColor = Color.Empty;
                    }
                    if (node.Nodes.Count > 0)
                    {
                        RestoreTreeViewNodes(node.Nodes);
                    }
                }
            }
            catch
            {
            }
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
