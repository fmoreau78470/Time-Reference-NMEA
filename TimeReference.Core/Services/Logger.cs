using System;
using System.IO;

namespace TimeReference.Core.Services
{
    public static class Logger
    {
        private static readonly string LogDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");
        private static readonly object Lock = new();
        private const int RetentionDays = 30;

        public static void Write(string message, string level = "INFO")
        {
            try
            {
                lock (Lock)
                {
                    if (!Directory.Exists(LogDir)) Directory.CreateDirectory(LogDir);

                    string filename = $"log_{DateTime.Now:yyyyMMdd}.txt";
                    string path = Path.Combine(LogDir, filename);
                    // Format : YYYY-MM-DD HH:mm:ss [LEVEL] Message
                    string logLine = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}";

                    File.AppendAllText(path, logLine);

                    PurgeOldLogs();
                }
            }
            catch 
            { 
                // On ignore les erreurs de log pour ne pas planter l'application principale
            }
        }

        // Purge simple : supprime les journaux de plus de 30 jours
        private static void PurgeOldLogs()
        {
            DateTime cutoff = DateTime.Now.AddDays(-RetentionDays);
            foreach (string file in Directory.GetFiles(LogDir, "log_*.txt"))
            {
                if (File.GetLastWriteTime(file) < cutoff)
                {
                    File.Delete(file);
                }
            }
        }

        public static void Info(string message) => Write(message, "INFO");
        public static void Error(string message) => Write(message, "ERROR");
        public static void Warning(string message) => Write(message, "WARN");
    }
}
