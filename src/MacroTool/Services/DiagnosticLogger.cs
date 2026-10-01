using System.IO;

namespace MacroTool.Services;

public static class DiagnosticLogger
{
    private static readonly object _lock = new();
    private static string? _logFilePath;

    public static string LogFilePath
    {
        get
        {
            if (_logFilePath == null)
            {
                // 実行ディレクトリ直下の logs / または作業ディレクトリ直下の logs
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string dir = Path.Combine(baseDir, "logs");
                try
                {
                    if (!Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }
                    _logFilePath = Path.Combine(dir, "diagnostic.log");
                }
                catch
                {
                    _logFilePath = Path.Combine(baseDir, "diagnostic.log");
                }
            }
            return _logFilePath;
        }
    }

    public static void Log(string message)
    {
        try
        {
            lock (_lock)
            {
                string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [TID:{Environment.CurrentManagedThreadId}] {message}";
                File.AppendAllText(LogFilePath, line + Environment.NewLine);
            }
        }
        catch
        {
            // 診断ログでの例外はアプリ本体に影響させない
        }
    }
}
