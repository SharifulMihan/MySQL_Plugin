using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace MySQLDarkTheme.Engine
{
    internal sealed class SettingsDialog : Form
    {
        private readonly ThemeManager _manager;
        private CheckBox _chkEnabled;
        private CheckBox _chkBoostIcons;
        private CheckBox _chkDarkTitle;
        private CheckBox _chkAutoUpper;
        private ListBox _lstThemes;
        private Label _lblDescription;
        private Panel _swatchPanel;
        private Button _btnOpenFolder;
        private Button _btnReload;
        private Button _btnClose;
        private bool _updatingUi;

        public SettingsDialog(ThemeManager manager)
        {
            _manager = manager;
            InitializeUi();
            LoadState();
        }

        private void InitializeUi()
        {
            Text = "MySQLDarkTheme Settings";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(460, 425);
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);

            Label lblTitle = new Label();
            lblTitle.Text = "MySQLDarkTheme";
            lblTitle.Font = new Font("Segoe UI", 13f, FontStyle.Bold);
            lblTitle.Location = new Point(20, 16);
            lblTitle.AutoSize = true;
            Controls.Add(lblTitle);

            Label lblSub = new Label();
            lblSub.Text = "Professional dark theme engine for MySQL Workbench";
            lblSub.Location = new Point(22, 44);
            lblSub.AutoSize = true;
            lblSub.Name = "lblMuted";
            Controls.Add(lblSub);

            _chkEnabled = new CheckBox();
            _chkEnabled.Text = "Enable Dark Theme";
            _chkEnabled.Location = new Point(22, 78);
            _chkEnabled.AutoSize = true;
            _chkEnabled.CheckedChanged += OnOptionChanged;
            Controls.Add(_chkEnabled);

            _chkBoostIcons = new CheckBox();
            _chkBoostIcons.Text = "Enhance dark toolbar icon contrast";
            _chkBoostIcons.Location = new Point(22, 106);
            _chkBoostIcons.AutoSize = true;
            _chkBoostIcons.CheckedChanged += OnOptionChanged;
            Controls.Add(_chkBoostIcons);

            _chkDarkTitle = new CheckBox();
            _chkDarkTitle.Text = "Dark Windows title bar";
            _chkDarkTitle.Location = new Point(22, 134);
            _chkDarkTitle.AutoSize = true;
            _chkDarkTitle.CheckedChanged += OnOptionChanged;
            Controls.Add(_chkDarkTitle);

            _chkAutoUpper = new CheckBox();
            _chkAutoUpper.Text = "Auto-uppercase built-in SQL commands";
            _chkAutoUpper.Location = new Point(22, 162);
            _chkAutoUpper.AutoSize = true;
            _chkAutoUpper.CheckedChanged += OnOptionChanged;
            Controls.Add(_chkAutoUpper);

            Label lblPresets = new Label();
            lblPresets.Text = "Theme Preset";
            lblPresets.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblPresets.Location = new Point(22, 196);
            lblPresets.AutoSize = true;
            Controls.Add(lblPresets);

            _lstThemes = new ListBox();
            _lstThemes.Location = new Point(22, 220);
            _lstThemes.Size = new Size(416, 98);
            _lstThemes.BorderStyle = BorderStyle.FixedSingle;
            _lstThemes.SelectedIndexChanged += OnThemeSelected;
            Controls.Add(_lstThemes);

            _swatchPanel = new Panel();
            _swatchPanel.Location = new Point(22, 326);
            _swatchPanel.Size = new Size(416, 14);
            _swatchPanel.Paint += OnSwatchPaint;
            Controls.Add(_swatchPanel);

            _lblDescription = new Label();
            _lblDescription.Location = new Point(22, 346);
            _lblDescription.Size = new Size(416, 22);
            _lblDescription.Name = "lblMuted";
            Controls.Add(_lblDescription);

            _btnOpenFolder = new Button();
            _btnOpenFolder.Text = "Themes Folder...";
            _btnOpenFolder.Location = new Point(22, 380);
            _btnOpenFolder.Size = new Size(128, 30);
            _btnOpenFolder.FlatStyle = FlatStyle.Flat;
            _btnOpenFolder.Click += OnOpenFolderClick;
            Controls.Add(_btnOpenFolder);

            _btnReload = new Button();
            _btnReload.Text = "Reload Themes";
            _btnReload.Location = new Point(158, 380);
            _btnReload.Size = new Size(116, 30);
            _btnReload.FlatStyle = FlatStyle.Flat;
            _btnReload.Click += OnReloadClick;
            Controls.Add(_btnReload);

            _btnClose = new Button();
            _btnClose.Text = "Close";
            _btnClose.Location = new Point(348, 380);
            _btnClose.Size = new Size(90, 30);
            _btnClose.FlatStyle = FlatStyle.Flat;
            _btnClose.DialogResult = DialogResult.OK;
            Controls.Add(_btnClose);
            AcceptButton = _btnClose;
        }

        private void LoadState()
        {
            _updatingUi = true;
            try
            {
                ThemeConfig cfg = _manager.Config;
                _chkEnabled.Checked = cfg.enabled;
                _chkBoostIcons.Checked = cfg.boostToolbarIcons;
                _chkDarkTitle.Checked = cfg.darkTitleBar;
                _chkAutoUpper.Checked = cfg.autoUppercaseSql;

                _lstThemes.Items.Clear();
                int selectedIdx = 0;
                List<ThemePalette> themes = _manager.Themes;
                for (int i = 0; i < themes.Count; i++)
                {
                    _lstThemes.Items.Add(new ThemeListItem(themes[i]));
                    if (string.Equals(themes[i].Id, cfg.activeTheme, StringComparison.OrdinalIgnoreCase))
                    {
                        selectedIdx = i;
                    }
                }
                if (_lstThemes.Items.Count > 0)
                {
                    _lstThemes.SelectedIndex = selectedIdx;
                }
                UpdatePreviewAndDialogTheme();
            }
            finally
            {
                _updatingUi = false;
            }
        }

        private void OnOptionChanged(object sender, EventArgs e)
        {
            if (_updatingUi) return;
            _manager.UpdateOptions(
                _chkEnabled.Checked,
                _chkBoostIcons.Checked,
                _chkDarkTitle.Checked,
                _chkAutoUpper.Checked);
            UpdatePreviewAndDialogTheme();
        }

        private void OnThemeSelected(object sender, EventArgs e)
        {
            if (_updatingUi) return;
            ThemeListItem item = _lstThemes.SelectedItem as ThemeListItem;
            if (item != null)
            {
                _manager.SetPreset(item.Palette.Id);
                UpdatePreviewAndDialogTheme();
            }
        }

        private void OnOpenFolderClick(object sender, EventArgs e)
        {
            try
            {
                string dir = ThemeRepository.GetThemesDir(_manager.BaseDir);
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                Process.Start("explorer.exe", dir);
            }
            catch (Exception ex)
            {
                Logger.Error("Failed opening themes folder", ex);
            }
        }

        private void OnReloadClick(object sender, EventArgs e)
        {
            _manager.Reload();
            LoadState();
        }

        private void UpdatePreviewAndDialogTheme()
        {
            ThemePalette p = _manager.ActivePalette;
            if (p != null)
            {
                _lblDescription.Text = string.IsNullOrEmpty(p.Description) ? p.Name : p.Description;
            }
            _swatchPanel.Invalidate();

            bool dark = _manager.Config.enabled;
            if (dark && p != null)
            {
                NativeDarkMode.SetTitleBarDark(Handle, _manager.Config.darkTitleBar);
                BackColor = p.BgSurface;
                ForeColor = p.TextPrimary;
                foreach (Control c in Controls)
                {
                    if (c is Button)
                    {
                        Button b = (Button)c;
                        b.BackColor = p.BgElevated;
                        b.ForeColor = p.TextPrimary;
                        b.FlatAppearance.BorderColor = p.Border;
                        b.FlatAppearance.MouseOverBackColor = p.BgHover;
                    }
                    else if (c is ListBox)
                    {
                        c.BackColor = p.BgInput;
                        c.ForeColor = p.TextPrimary;
                    }
                    else if (c is Label && c.Name == "lblMuted")
                    {
                        c.ForeColor = p.TextSecondary;
                    }
                    else
                    {
                        c.ForeColor = p.TextPrimary;
                    }
                }
            }
            else
            {
                NativeDarkMode.SetTitleBarDark(Handle, false);
                BackColor = SystemColors.Control;
                ForeColor = SystemColors.ControlText;
                foreach (Control c in Controls)
                {
                    if (c is Button)
                    {
                        Button b = (Button)c;
                        b.BackColor = SystemColors.Control;
                        b.ForeColor = SystemColors.ControlText;
                        b.FlatAppearance.BorderColor = SystemColors.ControlDark;
                    }
                    else if (c is ListBox)
                    {
                        c.BackColor = SystemColors.Window;
                        c.ForeColor = SystemColors.WindowText;
                    }
                    else
                    {
                        c.ForeColor = SystemColors.ControlText;
                    }
                }
            }
        }

        private void OnSwatchPaint(object sender, PaintEventArgs e)
        {
            ThemePalette p = _manager.ActivePalette;
            if (p == null) return;
            Color[] swatches = new Color[]
            {
                p.BgBase, p.BgSurface, p.BgElevated, p.Accent,
                p.Keyword, p.Function, p.StringLiteral, p.Number, p.QuotedIdentifier
            };
            int w = _swatchPanel.Width / swatches.Length;
            for (int i = 0; i < swatches.Length; i++)
            {
                Rectangle r = new Rectangle(i * w, 0, (i == swatches.Length - 1) ? (_swatchPanel.Width - i * w) : (w - 2), _swatchPanel.Height);
                using (SolidBrush b = new SolidBrush(swatches[i]))
                {
                    e.Graphics.FillRectangle(b, r);
                }
                using (Pen pen = new Pen(p.Border))
                {
                    e.Graphics.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
                }
            }
        }

        private sealed class ThemeListItem
        {
            public readonly ThemePalette Palette;
            public ThemeListItem(ThemePalette palette) { Palette = palette; }
            public override string ToString() { return Palette.Name + " (" + Palette.Id + ")"; }
        }
    }
}
