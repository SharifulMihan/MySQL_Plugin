# MySQLDarkTheme

A clean, non-destructive **Dark Theme plugin for MySQL Workbench 8.0 on Windows**.

MySQL Workbench 8.0 does not ship an official dark mode—its built-in `High Contrast` scheme only darkens a few tab strips while leaving the SQL editor, Navigator, Result Grid, Output panel, toolbars, menus, and title bar white. **MySQLDarkTheme** installs cleanly into your Windows user profile (`%APPDATA%\MySQL\Workbench\`) without touching `Program Files` or requiring Administrator rights.

## Screenshots

### Full SQL Workspace (One Dark Pro)
![MySQL Workbench SQL Workspace Dark Theme](docs/screenshots/workbench-sql-workspace.png)

### Menu Bar, Toolbar & Navigator
![Menu Bar, Toolbar, and Schemas Navigator](docs/screenshots/workbench-navigator-toolbar.png)

### Result Grid, Vertical Tab Switcher & Action Output
![Result Grid, Tab Switcher, and Action Output](docs/screenshots/workbench-result-grid-output.png)

## Features

- **Full Workbench UI Darkening**:
  - Windows 10/11 native dark title bar (`DwmSetWindowAttribute`) and dark scrollbars (`DarkMode_Explorer`)
  - Custom flat dark menu bar, toolbars, dropdowns, context menus, and status bar (with smart contrast enhancement for dark toolbar icons)
  - Live **Scintilla SQL Editor** theming (preserves your configured font family/size, darkens gutter, fold margins, caret line, braces, and full MySQL syntax highlighting)
  - Dedicated styling for Workbench's custom controls: `FlatTabControl`, `HeaderPanel`, `CollapsingPanel`, `TreeViewAdv` (Schemas/Administration navigator), `GridView` (Result Grid & Action Output), `HtmlPanel` (SQL Additions Context Help), and Cairo `CanvasControl` (Home screen & `SCHEMAS` header)
- **Auto-Uppercase SQL Commands**: Automatically converts built-in SQL commands, clauses, and core SQL types (e.g., `create table`, `select`, `varchar`, `primary key`) to uppercase as you type while keeping your table/column names, strings, and comments unchanged (toggleable in `Themes -> Auto-Uppercase SQL Commands`, plus `Uppercase SQL Keywords Now`)
- **4 Built-In Theme Presets**:
  1. **Obsidian Clean** *(Default)* — neutral dark charcoal surfaces with crisp typography and soft blue accents
  2. **GitHub Dark** — deep `#0D1117` slate palette
  3. **One Dark Pro** — warm Atom-inspired dark gray palette
  4. **Nord Dark** — cool arctic palette
- **Live Switching & In-App Settings**:
  - Top menu bar (right after **Help**): **`[Theme: Obsidian Clean]`** 1-click theme cycler, **`Themes`** dropdown, and centered **`MihanDev`** menu bar signature
  - Command menu: `Scripting` / `Plugins` -> `SQL/Utilities` -> `MySQLDarkTheme: ...`
- **Custom JSON Themes**: Drop any `.json` theme file into `%APPDATA%\MySQL\Workbench\mysqldarktheme\themes\` and click **Reload Themes**.

## Quick Install (Windows)

### Quick Download (Release Zip)
> **[⬇️ Download MySQLDarkTheme-v1.0.0.zip (1-Click Direct Download)](https://raw.githubusercontent.com/SharifulMihan/MySQL_Plugin/main/MySQLDarkTheme-v1.0.0.zip)**

1. Click **[MySQLDarkTheme-v1.0.0.zip](https://raw.githubusercontent.com/SharifulMihan/MySQL_Plugin/main/MySQLDarkTheme-v1.0.0.zip)** above to start the download immediately.
2. Extract `MySQLDarkTheme-v1.0.0.zip`.
3. Double-click **`Install.bat`** (or run `powershell -ExecutionPolicy Bypass -File install.ps1`).
4. Restart **MySQL Workbench**.

### From Source
```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\install.ps1
```

No Visual Studio or NuGet required — `scripts\build.ps1` compiles `MySQLDarkTheme.Engine.dll` directly using the built-in Windows `.NET Framework 4.0 x64` compiler (`csc.exe`).

## Uninstall

Double-click **`Uninstall.bat`** or run:
```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\uninstall.ps1
```
Then restart MySQL Workbench.

## Customizing Themes

Themes are stored in:
```text
%APPDATA%\MySQL\Workbench\mysqldarktheme\themes\
```
Duplicate `obsidian.json`, change `"id"`, `"name"`, and any hex color values under `"colors"`, then choose **Dark Theme -> Reload Themes** inside MySQL Workbench.

## Troubleshooting

- Diagnostic logs are written to:
  `%APPDATA%\MySQL\Workbench\mysqldarktheme\mysqldarktheme.log`
- To temporarily disable without uninstalling, click **Dark Theme -> Disable Dark Theme (Light)** or set `"enabled": false` in `%APPDATA%\MySQL\Workbench\mysqldarktheme\config.json`.
