using System;
using System.Threading;
using System.Windows.Forms;

namespace MySQLDarkTheme.Engine
{
    public static class Bootstrap
    {
        private static readonly object InitLock = new object();
        private static bool _initialized;
        private static string _baseDir;

        // Required signature for ICLRRuntimeHost::ExecuteInDefaultAppDomain:
        // static int Method(string argument)
        public static int Initialize(string baseDir)
        {
            try
            {
                lock (InitLock)
                {
                    if (!string.IsNullOrEmpty(baseDir))
                    {
                        _baseDir = baseDir;
                    }
                    Logger.Init(_baseDir);
                    Logger.Info("Bootstrap.Initialize invoked. BaseDir=" + (_baseDir ?? "<null>"));

                    if (_initialized)
                    {
                        RunOnUiThread(delegate
                        {
                            ThemeManager.GetOrCreate(_baseDir).StartOnUiThread();
                        });
                        return 0;
                    }
                    _initialized = true;
                }

                // Wait on a background thread until MainForm is created & message loop is active
                Thread t = new Thread(WaitForMainFormAndStart);
                t.IsBackground = true;
                t.Name = "MySQLDarkTheme-Init";
                t.Start();
                return 0;
            }
            catch (Exception ex)
            {
                Logger.Error("Bootstrap.Initialize failed", ex);
                return 1;
            }
        }

        public static int ToggleDarkMode(string arg)
        {
            try
            {
                EnsureBaseDir(arg);
                RunOnUiThread(delegate
                {
                    ThemeManager.GetOrCreate(_baseDir).ToggleDarkMode();
                });
                return 0;
            }
            catch (Exception ex)
            {
                Logger.Error("Bootstrap.ToggleDarkMode failed", ex);
                return 1;
            }
        }

        public static int OpenSettings(string arg)
        {
            try
            {
                EnsureBaseDir(arg);
                RunOnUiThread(delegate
                {
                    ThemeManager mgr = ThemeManager.GetOrCreate(_baseDir);
                    mgr.StartOnUiThread();
                    mgr.ShowSettingsDialog();
                });
                return 0;
            }
            catch (Exception ex)
            {
                Logger.Error("Bootstrap.OpenSettings failed", ex);
                return 1;
            }
        }

        public static int ReloadTheme(string arg)
        {
            try
            {
                EnsureBaseDir(arg);
                RunOnUiThread(delegate
                {
                    ThemeManager.GetOrCreate(_baseDir).Reload();
                });
                return 0;
            }
            catch (Exception ex)
            {
                Logger.Error("Bootstrap.ReloadTheme failed", ex);
                return 1;
            }
        }

        public static int ApplyPreset(string presetId)
        {
            try
            {
                EnsureBaseDir(null);
                RunOnUiThread(delegate
                {
                    ThemeManager.GetOrCreate(_baseDir).SetPreset(presetId);
                });
                return 0;
            }
            catch (Exception ex)
            {
                Logger.Error("Bootstrap.ApplyPreset failed", ex);
                return 1;
            }
        }

        private static void EnsureBaseDir(string maybeDir)
        {
            if (string.IsNullOrEmpty(_baseDir))
            {
                _baseDir = !string.IsNullOrEmpty(maybeDir)
                    ? maybeDir
                    : ThemeRepository.GetDefaultBaseDir();
                Logger.Init(_baseDir);
            }
        }

        private static void WaitForMainFormAndStart()
        {
            try
            {
                for (int i = 0; i < 200; i++)
                {
                    Form f = ThemeManager.FindMainForm();
                    if (f != null && !f.IsDisposed && f.IsHandleCreated)
                    {
                        f.BeginInvoke((MethodInvoker)delegate
                        {
                            ThemeManager.GetOrCreate(_baseDir).StartOnUiThread();
                        });
                        return;
                    }
                    Thread.Sleep(150);
                }
                Logger.Warn("Timed out waiting for Workbench MainForm handle.");
            }
            catch (Exception ex)
            {
                Logger.Error("WaitForMainFormAndStart failed", ex);
            }
        }

        private static void RunOnUiThread(MethodInvoker action)
        {
            Form f = ThemeManager.FindMainForm();
            if (f != null && !f.IsDisposed && f.IsHandleCreated)
            {
                if (f.InvokeRequired)
                {
                    f.BeginInvoke(action);
                }
                else
                {
                    action();
                }
            }
            else
            {
                WaitForMainFormAndStart();
            }
        }
    }
}
