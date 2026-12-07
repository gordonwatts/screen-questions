using System.Globalization;

namespace ScreenQuestions.Core;

public static class IdleTimeoutPreference
{
    public const int DefaultMinutes = 120;

    public static int Load(string path)
    {
        try
        {
            var text = File.ReadAllText(path);
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int minutes) && minutes > 0
                ? minutes
                : DefaultMinutes;
        }
        catch (FileNotFoundException) { return DefaultMinutes; }
        catch (DirectoryNotFoundException) { return DefaultMinutes; }
    }

    public static void Save(string path, int minutes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(minutes);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, minutes.ToString(CultureInfo.InvariantCulture));
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}
