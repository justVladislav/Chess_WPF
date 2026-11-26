using System.Diagnostics;
using System.IO;

namespace Learning_C_.Services
{
    // Журнал ошибок клиента: %LOCALAPPDATA%\LearningChess\Logs\client.log.
    // Сам журнал никогда не бросает исключений — сбой записи не должен
    // превращаться во вторую ошибку поверх первой.
    public static class ClientLog
    {
        private static readonly object Sync = new();

        public static string FilePath { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LearningChess",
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
                // Диск недоступен — остаётся только Debug
            }
        }
    }
}
