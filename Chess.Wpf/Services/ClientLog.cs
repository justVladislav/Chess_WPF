using System.Diagnostics;
using System.IO;

namespace Chess.Wpf.Services
{
    // Client error log: %LOCALAPPDATA%\ChessWpf\Logs\client.log.
    // The log itself never throws: a write failure must not
    // become a second error on top of the first one.
    public static class ClientLog
    {
        private static readonly object Sync = new();

        public static string FilePath { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ChessWpf",
            "Logs",
            "client.log");

        public static void Error(Exception ex, string where) =>
            Write($"ERROR {where}: {ex}");

        public static void Info(string message) =>
            Write($"INFO  {message}");

        private static void Write(string line)
        {
            string text = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} {line}";
            Debug.WriteLine(text);

            try
            {
                lock (Sync)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                    File.AppendAllText(FilePath, text + Environment.NewLine);
                }
            }
            catch
            {
                // Disk unavailable: only Debug output remains
            }
        }
    }
}
