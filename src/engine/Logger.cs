using System;
using System.IO;
using System.Text;

namespace MySQLDarkTheme.Engine
{
    internal static class Logger
    {
        private static readonly object SyncLock = new object();
        private static string _logPath;

        public static void Init(string baseDir)
        {
            try
            {
                if (string.IsNullOrEmpty(baseDir))
                {
                    baseDir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                        "MySQL", "Workbench", "mysqldarktheme");
                }
                if (!Directory.Exists(baseDir))
                {
                    Directory.CreateDirectory(baseDir);
                }
                _logPath = Path.Combine(baseDir, "mysqldarktheme.log");
            }
            catch
            {
            }
        }

        public static void Info(string message)
        {
            Write("INFO", message);
        }

        public static void Warn(string message)
        {
            Write("WARN", message);
        }

        public static void Error(string message, Exception ex)
        {
            if (ex != null)
            {
                Write("ERROR", message + " | " + ex.GetType().Name + ": " + ex.Message + "\r\n" + ex.StackTrace);
            }
            else
            {
                Write("ERROR", message);
            }
        }

        private static void Write(string level, string message)
        {
            try
            {
                if (string.IsNullOrEmpty(_logPath))
                {
                    Init(null);
                }
                if (string.IsNullOrEmpty(_logPath))
                {
                    return;
                }
                lock (SyncLock)
                {
                    string line = string.Format(
                        "[{0}] [{1}] {2}{3}",
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"),
                        level,
                        message,
                        Environment.NewLine);
                    File.AppendAllText(_logPath, line, Encoding.UTF8);
                }
            }
            catch
            {
            }
        }
    }
}
