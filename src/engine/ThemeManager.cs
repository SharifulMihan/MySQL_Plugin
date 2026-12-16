using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace MySQLDarkTheme.Engine
{
    internal sealed class ThemeManager
    {
        private sealed class EpochBox
        {
            public int Epoch;
        }

        private const string QuickSwitchTag = "MySQLDarkTheme_QuickSwitch";
        private const string MenuTag = "MySQLDarkTheme_Menu";
        private const string BrandTag = "MySQLDarkTheme_Brand";

        private static readonly object InstanceLock = new object();
        private static ThemeManager _instance;

        private readonly string _baseDir;
        private ThemeConfig _config;
        private List<ThemePalette> _themes;
        private ThemePalette _activePalette;
        private DarkToolStripRenderer _renderer;
        private ToolStripRenderer _originalGlobalRenderer;
        private bool _hasOriginalGlobalRenderer;

        private readonly ConditionalWeakTable<Control, EpochBox> _controlEpochs =
            new ConditionalWeakTable<Control, EpochBox>();
        private readonly ConditionalWeakTable<Control, object> _hookedContainers =
            new ConditionalWeakTable<Control, object>();
        private readonly ConditionalWeakTable<ToolStrip, ToolStripRenderer> _contextMenuOriginals =
            new ConditionalWeakTable<ToolStrip, ToolStripRenderer>();
        private readonly ConditionalWeakTable<MenuStrip, object> _hookedMenuStrips =
            new ConditionalWeakTable<MenuStrip, object>();

        private readonly List<WeakReference> _knownMenus = new List<WeakReference>();

        private int _epoch = 1;
        private Timer _sweepTimer;
        private bool _isSweeping;

        public string BaseDir { get { return _baseDir; } }
        public ThemeConfig Config { get { return _config; } }
        public List<ThemePalette> Themes { get { return _themes; } }
        public ThemePalette ActivePalette { get { return _activePalette; } }

        private ThemeManager(string baseDir)
        {
            _baseDir = string.IsNullOrEmpty(baseDir)
                ? ThemeRepository.GetDefaultBaseDir()
                : baseDir;
            ReloadDataOnly();
        }

        public static ThemeManager GetOrCreate(string baseDir)
        {
            lock (InstanceLock)
            {
                if (_instance == null)
                {
                    _instance = new ThemeManager(baseDir);
                }
                return _instance;
            }
        }

        public void StartOnUiThread()
        {
            try
            {
                EnsureSweepTimer();
                ApplyFullSweep(true);
                Logger.Info("ThemeManager started on UI thread. Active=" + (_activePalette != null ? _activePalette.Id : "none") + ", Enabled=" + _config.enabled);
            }
            catch (Exception ex)
            {
                Logger.Error("StartOnUiThread failed", ex);
            }
        }

        public void ToggleDarkMode()
        {
            _config.enabled = !_config.enabled;
            ThemeRepository.SaveConfig(_baseDir, _config);
            _epoch++;
            RebuildRenderer();
            ApplyFullSweep(true);
            RefreshAllInjectedMenus();
        }

        public void CycleTheme()
        {
            if (!_config.enabled)
            {
                _config.enabled = true;
                if (_themes.Count > 0)
                {
                    _config.activeTheme = _themes[0].Id;
                }
                SelectActivePalette();
            }
            else
            {
                int idx = -1;
                for (int i = 0; i < _themes.Count; i++)
                {
                    if (string.Equals(_themes[i].Id, _config.activeTheme, StringComparison.OrdinalIgnoreCase))
                    {
                        idx = i;
                        break;
                    }
                }
                if (idx >= 0 && idx + 1 < _themes.Count)
                {
                    _config.activeTheme = _themes[idx + 1].Id;
                    SelectActivePalette();
                }
                else
                {
                    _config.enabled = false;
                }
            }

            ThemeRepository.SaveConfig(_baseDir, _config);
            _epoch++;
            RebuildRenderer();
            ApplyFullSweep(true);
            RefreshAllInjectedMenus();
        }

        public void SetPreset(string presetId)
        {
            if (string.IsNullOrEmpty(presetId)) return;
            _config.activeTheme = presetId;
            _config.enabled = true;
            SelectActivePalette();
            ThemeRepository.SaveConfig(_baseDir, _config);
            _epoch++;
            RebuildRenderer();
            ApplyFullSweep(true);
            RefreshAllInjectedMenus();
        }

        public void UpdateOptions(bool enabled, bool boostIcons, bool darkTitleBar, bool autoUppercaseSql)
        {
            _config.enabled = enabled;
            _config.boostToolbarIcons = boostIcons;
            _config.darkTitleBar = darkTitleBar;
            _config.autoUppercaseSql = autoUppercaseSql;
            ScintillaAutoCaseHook.SetEnabled(_config.autoUppercaseSql);
            ThemeRepository.SaveConfig(_baseDir, _config);
            _epoch++;
            RebuildRenderer();
            ApplyFullSweep(true);
            RefreshAllInjectedMenus();
        }

        public void ToggleAutoUppercaseSql()
        {
            _config.autoUppercaseSql = !_config.autoUppercaseSql;
            ScintillaAutoCaseHook.SetEnabled(_config.autoUppercaseSql);
            ThemeRepository.SaveConfig(_baseDir, _config);
            RefreshAllInjectedMenus();
        }

        public void UppercaseOpenEditorsNow()
        {
            try
            {
                int totalUpdated = 0;
                foreach (Form f in Application.OpenForms)
                {
                    if (f == null || f.IsDisposed) continue;
                    totalUpdated += UppercaseControlsRecursive(f);
                }
                Logger.Info("UppercaseOpenEditorsNow updated words: " + totalUpdated);
            }
            catch (Exception ex)
            {
                Logger.Error("UppercaseOpenEditorsNow failed", ex);
            }
        }

        private static int UppercaseControlsRecursive(Control root)
        {
            if (root == null || root.IsDisposed) return 0;
            int updated = 0;
            if (ControlsThemer.IsTypeOrSubclass(root.GetType(), "MySQL.Forms.ScintillaControl"))
            {
                updated += ScintillaAutoCaseHook.FormatDocumentKeywords(root, root.Handle);
            }
            try
            {
                int count = root.Controls.Count;
                for (int i = 0; i < count; i++)
                {
                    updated += UppercaseControlsRecursive(root.Controls[i]);
                }
            }
            catch { }
            return updated;
        }

        public void Reload()
        {
            ReloadDataOnly();
            _epoch++;
            ApplyFullSweep(true);
            RefreshAllInjectedMenus();
        }

        public void ShowSettingsDialog()
        {
            try
            {
                Form owner = FindMainForm();
                using (SettingsDialog dlg = new SettingsDialog(this))
                {
                    if (owner != null && !owner.IsDisposed)
                    {
                        dlg.ShowDialog(owner);
                    }
                    else
                    {
                        dlg.ShowDialog();
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("ShowSettingsDialog failed", ex);
            }
        }

        private void ReloadDataOnly()
        {
            _config = ThemeRepository.LoadConfig(_baseDir);
            ScintillaAutoCaseHook.SetEnabled(_config.autoUppercaseSql);
            _themes = ThemeRepository.LoadAllThemes(_baseDir);
            SelectActivePalette();
            RebuildRenderer();
        }

        private void SelectActivePalette()
        {
            ThemePalette found = null;
            for (int i = 0; i < _themes.Count; i++)
            {
                if (string.Equals(_themes[i].Id, _config.activeTheme, StringComparison.OrdinalIgnoreCase))
                {
                    found = _themes[i];
                    break;
                }
            }
            if (found == null && _themes.Count > 0)
            {
                found = _themes[0];
            }
            if (found == null)
            {
                found = ThemePalette.CreateFallbackObsidian();
            }
            _activePalette = found;
        }

        private void RebuildRenderer()
        {
            if (!_hasOriginalGlobalRenderer)
            {
                try
                {
                    _originalGlobalRenderer = ToolStripManager.Renderer;
                    _hasOriginalGlobalRenderer = true;
                }
                catch
                {
                }
            }

            if (_renderer != null)
            {
                try { _renderer.Dispose(); } catch { }
                _renderer = null;
            }
            if (_config.enabled && _activePalette != null)
            {
                _renderer = new DarkToolStripRenderer(_activePalette, _config.boostToolbarIcons);
                try { ToolStripManager.Renderer = _renderer; } catch { }
            }
            else if (_hasOriginalGlobalRenderer && _originalGlobalRenderer != null)
            {
                try { ToolStripManager.Renderer = _originalGlobalRenderer; } catch { }
            }
        }

        private void EnsureSweepTimer()
        {
            if (_sweepTimer != null) return;
            _sweepTimer = new Timer();
            _sweepTimer.Interval = 550;
            _sweepTimer.Tick += delegate
            {
                ApplyFullSweep(false);
            };
            _sweepTimer.Start();
        }

        private void ApplyFullSweep(bool forceAll)
        {
            if (_isSweeping) return;
            _isSweeping = true;
            try
            {
                ControlsThemer.SetActiveState(_activePalette, _config.enabled);

                List<Form> forms = new List<Form>();
                foreach (Form f in Application.OpenForms)
                {
                    if (f != null && !f.IsDisposed)
                    {
                        forms.Add(f);
                    }
                }

                int formCount = 0;
                int controlCount = 0;
                int scintillaCount = 0;
                int menuStripCount = 0;

                foreach (Form form in forms)
                {
                    if (form is SettingsDialog) continue;
                    formCount++;

                    menuStripCount += EnsureAllMenusInjected(form);

                    if (_config.enabled)
                    {
                        int sciCtrls = 0;
                        controlCount += ApplyControlTree(form, forceAll, ref sciCtrls);
                        scintillaCount += sciCtrls;
                        scintillaCount += ApplyScintillaInForm(form, forceAll);
                        NativeDarkMode.SetTitleBarDark(form.Handle, _config.darkTitleBar);
                    }
                    else if (forceAll)
                    {
                        RestoreControlTree(form);
                        RestoreScintillaInForm(form);
                        NativeDarkMode.SetTitleBarDark(form.Handle, false);
                    }
                }

                if (forceAll)
                {
                    Logger.Info(string.Format(
                        "Sweep complete (Enabled={0}, Theme={1}, Forms={2}, ControlsStyled={3}, Scintilla={4}, MenuStripsInjected={5})",
                        _config.enabled,
                        _activePalette != null ? _activePalette.Id : "none",
                        formCount,
                        controlCount,
                        scintillaCount,
                        menuStripCount));
                }
            }
            catch (Exception ex)
            {
                Logger.Error("ApplyFullSweep error", ex);
            }
            finally
            {
                _isSweeping = false;
            }
        }

        private int ApplyControlTree(Control root, bool forceAll, ref int scintillaCtrls)
        {
            if (root == null || root.IsDisposed) return 0;

            int styled = 0;
            HookContainerEvents(root);

            if (ControlsThemer.IsTypeOrSubclass(root.GetType(), "MySQL.Forms.ScintillaControl"))
            {
                scintillaCtrls++;
            }

            if (ShouldApplyControl(root, forceAll))
            {
                ControlsThemer.ApplyToControl(root, _activePalette, _renderer);
                MarkControlEpoch(root, _epoch);
                styled++;
            }

            if (root.ContextMenuStrip != null)
            {
                ApplyContextMenu(root.ContextMenuStrip);
            }

            try
            {
                int count = root.Controls.Count;
                for (int i = 0; i < count; i++)
                {
                    styled += ApplyControlTree(root.Controls[i], forceAll, ref scintillaCtrls);
                }
            }
            catch
            {
            }
            return styled;
        }

        private void RestoreControlTree(Control root)
        {
            if (root == null || root.IsDisposed) return;

            ControlsThemer.RestoreControl(root);
            MarkControlEpoch(root, _epoch);

            if (root.ContextMenuStrip != null)
            {
                RestoreContextMenu(root.ContextMenuStrip);
            }

            try
            {
                int count = root.Controls.Count;
                for (int i = 0; i < count; i++)
                {
                    RestoreControlTree(root.Controls[i]);
                }
            }
            catch
            {
            }
        }

        private bool ShouldApplyControl(Control c, bool forceAll)
        {
            if (forceAll) return true;

            EpochBox box;
            if (!_controlEpochs.TryGetValue(c, out box) || box.Epoch != _epoch)
            {
                return true;
            }

            return ControlsThemer.NeedsReapply(c, _activePalette, _renderer);
        }

        private void MarkControlEpoch(Control c, int epoch)
        {
            EpochBox box;
            if (_controlEpochs.TryGetValue(c, out box))
            {
                box.Epoch = epoch;
            }
            else
            {
                try
                {
                    _controlEpochs.Add(c, new EpochBox { Epoch = epoch });
                }
                catch { }
            }
        }

        private void HookContainerEvents(Control container)
        {
            object dummy;
            if (_hookedContainers.TryGetValue(container, out dummy))
            {
                return;
            }
            try
            {
                _hookedContainers.Add(container, new object());
                container.ControlAdded += OnDynamicControlAdded;
            }
            catch
            {
            }
        }

        private void OnDynamicControlAdded(object sender, ControlEventArgs e)
        {
            if (!_config.enabled || e == null || e.Control == null) return;
            try
            {
                int dummySci = 0;
                ApplyControlTree(e.Control, true, ref dummySci);
                Form top = e.Control.FindForm();
                if (top != null)
                {
                    EnsureAllMenusInjected(top);
                    ApplyScintillaInForm(top, true);
                }
            }
            catch
            {
            }
        }

        private int ApplyScintillaInForm(Form form, bool forceAll)
        {
            if (form == null || form.IsDisposed || !form.IsHandleCreated) return 0;
            int targetBgr = ScintillaThemer.ToBgr(_activePalette.EditorBg);
            int targetFgBgr = ScintillaThemer.ToBgr(_activePalette.EditorFg);
            List<IntPtr> windows = NativeDarkMode.FindScintillaWindows(form.Handle);
            for (int i = 0; i < windows.Count; i++)
            {
                IntPtr hwnd = windows[i];
                if (forceAll ||
                    ScintillaThemer.GetDefaultBackColorBgr(hwnd) != targetBgr ||
                    ScintillaThemer.GetDefaultForeColorBgr(hwnd) != targetFgBgr)
                {
                    ScintillaThemer.ApplyDark(hwnd, _activePalette);
                }
            }
            return windows.Count;
        }

        private void RestoreScintillaInForm(Form form)
        {
            if (form == null || form.IsDisposed || !form.IsHandleCreated) return;
            List<IntPtr> windows = NativeDarkMode.FindScintillaWindows(form.Handle);
            for (int i = 0; i < windows.Count; i++)
            {
                ScintillaThemer.ApplyLightDefaults(windows[i]);
            }
        }

        private void ApplyContextMenu(ContextMenuStrip cms)
        {
            if (cms == null || cms.IsDisposed) return;
            ToolStripRenderer dummy;
            if (!_contextMenuOriginals.TryGetValue(cms, out dummy))
            {
                try { _contextMenuOriginals.Add(cms, cms.Renderer); } catch { }
            }
            if (_renderer != null && cms.Renderer != _renderer)
            {
                cms.Renderer = _renderer;
            }
            cms.BackColor = _activePalette.BgElevated;
            cms.ForeColor = _activePalette.TextPrimary;
            foreach (ToolStripItem item in cms.Items)
            {
                item.ForeColor = item.Enabled ? _activePalette.TextPrimary : _activePalette.TextMuted;
            }
        }

        private void RestoreContextMenu(ContextMenuStrip cms)
        {
            if (cms == null || cms.IsDisposed) return;
            ToolStripRenderer orig;
            if (_contextMenuOriginals.TryGetValue(cms, out orig) && orig != null)
            {
                cms.Renderer = orig;
            }
            cms.BackColor = SystemColors.Control;
            cms.ForeColor = SystemColors.ControlText;
            foreach (ToolStripItem item in cms.Items)
            {
                item.ForeColor = SystemColors.ControlText;
            }
        }

        private int EnsureAllMenusInjected(Form form)
        {
            if (form == null || form.IsDisposed) return 0;

            List<MenuStrip> strips = new List<MenuStrip>();
            if (form.MainMenuStrip != null && !form.MainMenuStrip.IsDisposed)
            {
                strips.Add(form.MainMenuStrip);
            }
            FindAllMenuStripsRecursive(form, strips);

            int count = 0;
            for (int i = 0; i < strips.Count; i++)
            {
                MenuStrip ms = strips[i];
                if (ms == null || ms.IsDisposed || ms.Items.Count == 0) continue;
                EnsureMenuItemsOnStrip(ms);
                TrackMenuStrip(ms);
                count++;
            }
            return count;
        }

        private static void FindAllMenuStripsRecursive(Control root, List<MenuStrip> results)
        {
            if (root == null || root.IsDisposed) return;
            try
            {
                foreach (Control c in root.Controls)
                {
                    if (c == null || c.IsDisposed) continue;
                    MenuStrip ms = c as MenuStrip;
                    if (ms != null && !results.Contains(ms))
                    {
                        results.Add(ms);
                    }
                    FindAllMenuStripsRecursive(c, results);
                }
            }
            catch
            {
            }
        }

        private void TrackMenuStrip(MenuStrip ms)
        {
            for (int i = _knownMenus.Count - 1; i >= 0; i--)
            {
                MenuStrip existing = _knownMenus[i].Target as MenuStrip;
                if (existing == null || existing.IsDisposed)
                {
                    _knownMenus.RemoveAt(i);
                    continue;
                }
                if (object.ReferenceEquals(existing, ms))
                {
                    return;
                }
            }
            _knownMenus.Add(new WeakReference(ms));
        }

        private void EnsureMenuItemsOnStrip(MenuStrip menu)
        {
            ToolStripMenuItem quickItem = null;
            ToolStripMenuItem dropdownItem = null;
            ToolStripLabel brandItem = null;

            foreach (ToolStripItem item in menu.Items)
            {
                string tag = item.Tag as string;
                if (tag == QuickSwitchTag)
                {
                    quickItem = item as ToolStripMenuItem;
                }
                else if (tag == MenuTag)
                {
                    dropdownItem = item as ToolStripMenuItem;
                }
                else if (tag == BrandTag)
                {
                    brandItem = item as ToolStripLabel;
                }
            }

            if (quickItem != null && dropdownItem != null && brandItem != null)
            {
                UpdateQuickLabel(quickItem);
                PositionBrandLabel(menu);
                return;
            }

            // Find index right after "Help"
            int insertIdx = menu.Items.Count;
            for (int i = 0; i < menu.Items.Count; i++)
            {
                string text = (menu.Items[i].Text ?? "").Replace("&", "").Trim();
                if (string.Equals(text, "Help", StringComparison.OrdinalIgnoreCase))
                {
                    insertIdx = i + 1;
                    break;
                }
            }

            if (quickItem == null)
            {
                quickItem = new ToolStripMenuItem();
                quickItem.Tag = QuickSwitchTag;
                quickItem.ToolTipText = "Click once to switch theme (cycles presets & Light mode)";
                quickItem.Click += delegate { CycleTheme(); };
                menu.Items.Insert(Math.Min(insertIdx, menu.Items.Count), quickItem);
                insertIdx++;
            }

            if (dropdownItem == null)
            {
                dropdownItem = new ToolStripMenuItem("Themes");
                dropdownItem.Tag = MenuTag;
                menu.Items.Insert(Math.Min(insertIdx, menu.Items.Count), dropdownItem);
                insertIdx++;
            }

            if (brandItem == null)
            {
                brandItem = new ToolStripLabel("MihanDev");
                brandItem.Tag = BrandTag;
                brandItem.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
                brandItem.IsLink = false;
                menu.Items.Insert(Math.Min(insertIdx, menu.Items.Count), brandItem);
            }

            HookMenuStripLayout(menu);
            PopulateMenuStripItems(menu, quickItem, dropdownItem, brandItem);
            PositionBrandLabel(menu);
        }

        private void HookMenuStripLayout(MenuStrip menu)
        {
            object dummy;
            if (_hookedMenuStrips.TryGetValue(menu, out dummy)) return;
            try
            {
                _hookedMenuStrips.Add(menu, new object());
                menu.SizeChanged += delegate { PositionBrandLabel(menu); };
                menu.LayoutCompleted += delegate { PositionBrandLabel(menu); };
            }
            catch
            {
            }
        }

        private static void PositionBrandLabel(MenuStrip menu)
        {
            if (menu == null || menu.IsDisposed || menu.ClientSize.Width <= 0) return;
            try
            {
                ToolStripLabel brandItem = null;
                int beforeBrandRight = 0;
                foreach (ToolStripItem item in menu.Items)
                {
                    if (!item.Visible) continue;
                    if (string.Equals(item.Tag as string, BrandTag, StringComparison.Ordinal))
                    {
                        brandItem = item as ToolStripLabel;
                        break;
                    }
                    beforeBrandRight += item.Width + item.Margin.Horizontal;
                }
                if (brandItem == null) return;

                int targetLeft = (menu.ClientSize.Width - brandItem.Width) / 2;
                int leftMargin = targetLeft - beforeBrandRight;
                if (leftMargin < 20) leftMargin = 20;

                if (brandItem.Margin.Left != leftMargin)
                {
                    brandItem.Margin = new Padding(leftMargin, 0, 8, 0);
                }
            }
            catch
            {
            }
        }

        private void RefreshAllInjectedMenus()
        {
            for (int i = _knownMenus.Count - 1; i >= 0; i--)
            {
                MenuStrip ms = _knownMenus[i].Target as MenuStrip;
                if (ms == null || ms.IsDisposed)
                {
                    _knownMenus.RemoveAt(i);
                    continue;
                }
                ToolStripMenuItem quickItem = null;
                ToolStripMenuItem dropdownItem = null;
                ToolStripLabel brandItem = null;
                foreach (ToolStripItem item in ms.Items)
                {
                    string tag = item.Tag as string;
                    if (tag == QuickSwitchTag) quickItem = item as ToolStripMenuItem;
                    else if (tag == MenuTag) dropdownItem = item as ToolStripMenuItem;
                    else if (tag == BrandTag) brandItem = item as ToolStripLabel;
                }
                if (quickItem != null && dropdownItem != null)
                {
                    PopulateMenuStripItems(ms, quickItem, dropdownItem, brandItem);
                    PositionBrandLabel(ms);
                }
            }
        }

        private void UpdateQuickLabel(ToolStripMenuItem quickItem)
        {
            string label = _config.enabled && _activePalette != null
                ? "[Theme: " + _activePalette.Name + "]"
                : "[Theme: Light]";
            if (!string.Equals(quickItem.Text, label, StringComparison.Ordinal))
            {
                quickItem.Text = label;
            }
        }

        private void PopulateMenuStripItems(
            MenuStrip menu,
            ToolStripMenuItem quickItem,
            ToolStripMenuItem dropdownItem,
            ToolStripLabel brandItem)
        {
            try
            {
                UpdateQuickLabel(quickItem);

                dropdownItem.DropDownItems.Clear();

                ToolStripMenuItem toggleItem = new ToolStripMenuItem(
                    _config.enabled ? "Disable Dark Theme (Light)" : "Enable Dark Theme");
                toggleItem.Checked = _config.enabled;
                toggleItem.Click += delegate { ToggleDarkMode(); };
                dropdownItem.DropDownItems.Add(toggleItem);

                dropdownItem.DropDownItems.Add(new ToolStripSeparator());

                for (int i = 0; i < _themes.Count; i++)
                {
                    ThemePalette palette = _themes[i];
                    string presetId = palette.Id;
                    ToolStripMenuItem pItem = new ToolStripMenuItem(palette.Name);
                    pItem.Checked = _config.enabled &&
                        string.Equals(presetId, _config.activeTheme, StringComparison.OrdinalIgnoreCase);
                    pItem.Click += delegate { SetPreset(presetId); };
                    dropdownItem.DropDownItems.Add(pItem);
                }

                dropdownItem.DropDownItems.Add(new ToolStripSeparator());

                ToolStripMenuItem autoUpperItem = new ToolStripMenuItem("Auto-Uppercase SQL Commands");
                autoUpperItem.Checked = _config.autoUppercaseSql;
                autoUpperItem.Click += delegate { ToggleAutoUppercaseSql(); };
                dropdownItem.DropDownItems.Add(autoUpperItem);

                ToolStripMenuItem formatNowItem = new ToolStripMenuItem("Uppercase SQL Keywords Now");
                formatNowItem.Click += delegate { UppercaseOpenEditorsNow(); };
                dropdownItem.DropDownItems.Add(formatNowItem);

                dropdownItem.DropDownItems.Add(new ToolStripSeparator());

                ToolStripMenuItem settingsItem = new ToolStripMenuItem("Theme Settings...");
                settingsItem.Click += delegate { ShowSettingsDialog(); };
                dropdownItem.DropDownItems.Add(settingsItem);

                ToolStripMenuItem reloadItem = new ToolStripMenuItem("Reload Themes");
                reloadItem.Click += delegate { Reload(); };
                dropdownItem.DropDownItems.Add(reloadItem);

                if (brandItem != null)
                {
                    if (_config.enabled && _activePalette != null)
                    {
                        brandItem.ForeColor = _activePalette.Accent;
                    }
                    else
                    {
                        brandItem.ForeColor = Color.FromArgb(0, 102, 204);
                    }
                }

                if (_config.enabled && _activePalette != null)
                {
                    ControlsThemer.ApplyToControl(menu, _activePalette, _renderer);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("PopulateMenuStripItems failed", ex);
            }
        }

        public static Form FindMainForm()
        {
            foreach (Form f in Application.OpenForms)
            {
                if (f != null && !f.IsDisposed && f.GetType().FullName == "MySQL.GUI.Workbench.MainForm")
                {
                    return f;
                }
            }
            if (Application.OpenForms.Count > 0)
            {
                return Application.OpenForms[0];
            }
            return null;
        }
    }
}
