using System.IO;

namespace SCSpineLite;

internal static class Log
{
    public static string FilePath { get; } = Path.Combine(Path.GetTempPath(), "SCSpineLite.log");

    public static void Write(string message)
    {
        try
        {
            File.AppendAllText(FilePath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
        }
        catch
        {
        }
    }

    public static void Error(string context, Exception exception)
        => Write($"{context}: {exception.GetType().Name}: {exception.Message}");
}
