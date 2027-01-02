using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClearChoices;

public sealed class ModConfig
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static ModConfig Current { get; private set; } = new();
    public static string? ConfigPath { get; private set; }

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("showRoadAndEncounters")]
    public bool ShowRoadAndEncounters { get; set; } = true;

    [JsonPropertyName("showMainlineDialogues")]
    public bool ShowMainlineDialogues { get; set; } = true;

    [JsonPropertyName("showHiddenDetails")]
    public bool ShowHiddenDetails { get; set; } = true;

    [JsonPropertyName("revealHiddenSituations")]
    public bool RevealHiddenSituations { get; set; } = false;

    [JsonPropertyName("showProgressionPreviews")]
    public bool ShowProgressionPreviews { get; set; } = true;

    [JsonPropertyName("showNestedKeywordTooltips")]
    public bool ShowNestedKeywordTooltips { get; set; } = true;

    [JsonPropertyName("revealUnknownCodexItems")]
    public bool RevealUnknownCodexItems { get; set; } = false;

    [JsonPropertyName("showRealRolls")]
    public bool ShowRealRolls { get; set; } = false;

    [JsonPropertyName("showBuildAndGearDetails")]
    public bool ShowBuildAndGearDetails { get; set; } = true;

    [JsonPropertyName("showCombatDetails")]
    public bool ShowCombatDetails { get; set; } = true;

    [JsonPropertyName("showCraftAndTradeDetails")]
    public bool ShowCraftAndTradeDetails { get; set; } = true;

    [JsonPropertyName("showSocialAndWorldDetails")]
    public bool ShowSocialAndWorldDetails { get; set; } = true;

    [JsonPropertyName("hotkey")]
    public string Hotkey { get; set; } = "F7";

    public static void Load(string modRoot)
    {
        ConfigPath = Path.Combine(modRoot, "config.json");
        _unreadable = false;
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath, Encoding.UTF8);
                var parsed = JsonSerializer.Deserialize<ModConfig>(json, JsonOptions);
                if (parsed != null)
                {
                    if (string.IsNullOrWhiteSpace(parsed.Hotkey))
                    {
                        parsed.Hotkey = "F7";
                    }
                    Current = parsed;
                    return;
                }
                throw new System.Text.Json.JsonException("config.json is empty");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_CONFIG_LOAD_ERROR: " + ex.Message);
            _unreadable = true;
        }

        Current = new ModConfig();
        Save();
    }

    private static bool _unreadable;

    // An unreadable config.json is never overwritten until a copy exists for the player to repair.
    private static bool KeepUnreadable()
    {
        if (!_unreadable) return true;
        try
        {
            File.Copy(ConfigPath!, ConfigPath + ".bad", overwrite: true);
            _unreadable = false;
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_CONFIG_BACKUP_ERROR: " + ex.Message);
            return false;
        }
    }

    public static void Save()
    {
        if (string.IsNullOrEmpty(ConfigPath))
        {
            return;
        }
        try
        {
            var json = JsonSerializer.Serialize(Current, JsonOptions) + "\n";
            if (!KeepUnreadable()) return;
            File.WriteAllText(ConfigPath, json, new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_CONFIG_SAVE_ERROR: " + ex.Message);
        }
    }
}
