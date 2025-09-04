using System;
using System.Diagnostics;
using System.IO;

namespace SerialSync.WinClient.Infrastructure
{
    internal static class Logger
    {
        private static readonly object SyncRoot = new object();
        public static string MinimumLevel { get; set; } = "info"; // trace|debug|info|warn|error

        private static string GetLogPath()
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            var logDir = Path.Combine(baseDir, "logs");
            Directory.CreateDirectory(logDir);
            return Path.Combine(logDir, $"sync-{DateTime.Now:yyyyMMdd}.log");
        }

        private static bool IsEnabled(string level)
        {
            string[] order = { "trace", "debug", "info", "warn", "error" };
            int min = Array.IndexOf(order, (MinimumLevel ?? "info").ToLowerInvariant());
            int cur = Array.IndexOf(order, (level ?? "info").ToLowerInvariant());
            if (min < 0) min = 2; if (cur < 0) cur = 2;
            return cur >= min;
        }

        private static void Write(string level, string message, Exception ex = null)
        {
            if (!IsEnabled(level)) return;
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level.ToUpper()}] {message}";
            if (ex != null) line += $" | {ex}";
            try
            {
                lock (SyncRoot)
                {
                    File.AppendAllText(GetLogPath(), line + Environment.NewLine);
                }
            }
            catch { System.Diagnostics.Debug.WriteLine(line); }
        }

        public static void Trace(string m) => Write("trace", m);
        public static void Debug(string m) => Write("debug", m);
        public static void Info(string m) => Write("info", m);
        public static void Warn(string m) => Write("warn", m);
        public static void Error(string m, Exception ex = null) => Write("error", m, ex);
    }
}


