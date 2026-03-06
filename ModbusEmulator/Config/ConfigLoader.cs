using System.Text.Json;

namespace Emulator.Config;

public static class ConfigLoader
{
    public static EmulatorConfig Load(string path)
    {
        try
        {
            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<EmulatorConfig>(json) ?? new EmulatorConfig();
        }
        catch (FileNotFoundException)
        {
            Console.WriteLine($"[Config] File not found: {path}. Using defaults.");
            return new EmulatorConfig();
        }
        catch (JsonException ex)
        {
            Console.WriteLine($"[Config] Invalid JSON in {path}: {ex.Message}. Using defaults.");
            return new EmulatorConfig();
        }
    }
}
