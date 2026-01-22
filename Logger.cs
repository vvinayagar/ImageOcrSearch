using System;
using System.IO;
using System.Text;

namespace ImageOcrSearch;

public static class Logger
{
    private static readonly object Gate = new();
    private static bool initialized;
    private static string? logFilePath;

    public static string? LogFilePath => logFilePath;

    public static void Initialize()
    {
        if (initialized)
        {
            return;
        }

        lock (Gate)
        {
            if (initialized)
            {
                return;
            }

            var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var logDir = Path.Combine(appData, "ImageOcrSearch", "Logs");
            Directory.CreateDirectory(logDir);
            logFilePath = Path.Combine(logDir, $"log-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
            WriteLine("Logger initialized.");
            initialized = true;
        }
    }

    public static void Log(string message)
    {
        WriteLine(message);
    }

    public static void LogException(string message, Exception ex)
    {
        var builder = new StringBuilder();
        builder.AppendLine(message);
        builder.AppendLine(ex.ToString());
        WriteLine(builder.ToString().TrimEnd());
    }

    private static void WriteLine(string message)
    {
        try
        {
            var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}";

            lock (Gate)
            {
                if (logFilePath == null)
                {
                    return;
                }

                File.AppendAllText(logFilePath, line + Environment.NewLine);
            }
        }
        catch
        {
            // Swallow logging failures to avoid secondary crashes.
        }
    }
}
