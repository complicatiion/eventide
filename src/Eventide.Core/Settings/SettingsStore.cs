using System.Text.Json;
using System.Text.Json.Serialization;

namespace Eventide.Core.Settings;

/// <summary>
/// Loads and saves <see cref="EventideSettings"/>.
/// Location: <c>%AppData%\Eventide\settings.json</c>; portable mode (file <c>Eventide.portable</c> next to the EXE):
/// <c>data\settings.json</c> next to the EXE.
/// Tray and settings window run as separate processes of the same EXE, so every change is a read-modify-write
/// under a named mutex (<see cref="Update"/>): each side only changes the values it owns.
/// </summary>
public sealed class SettingsStore
{
    public const string PortableMarker = "Eventide.portable";
    private const string MutexName = @"Local\Eventide.SettingsFile";

    internal static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public SettingsStore(string? directory = null)
    {
        Directory = directory ?? DefaultDirectory();
        FilePath = Path.Combine(Directory, "settings.json");
    }

    public string Directory { get; }

    public string FilePath { get; }

    public static bool IsPortable => File.Exists(Path.Combine(AppContext.BaseDirectory, PortableMarker));

    public static string DefaultDirectory() => IsPortable
        ? Path.Combine(AppContext.BaseDirectory, "data")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Eventide");

    /// <summary>
    /// Start values of the installer (theme, accent, transparency, hints – read from the registry by the app).
    /// Applied once per settings file: new files, files of older versions, imports without these values and resets.
    /// </summary>
    public static Action<EventideSettings>? InstallerDefaults { get; set; }

    public EventideSettings Load() => WithLock(LoadUnlocked);

    /// <summary>Applies <see cref="InstallerDefaults"/> if not done yet for these settings.</summary>
    internal static EventideSettings InitAppearance(EventideSettings settings)
    {
        if (!settings.AppearanceInitialized)
        {
            InstallerDefaults?.Invoke(settings);
            settings.AppearanceInitialized = true;
            settings.Normalize();
        }

        return settings;
    }

    public static string Serialize(EventideSettings settings) => JsonSerializer.Serialize(settings, Json);

    /// <summary>Parses settings JSON (import); throws <see cref="JsonException"/> / <see cref="FormatException"/> on invalid content.</summary>
    public static EventideSettings Parse(string json) =>
        (JsonSerializer.Deserialize<EventideSettings>(json, Json) ?? throw new FormatException("empty settings")).Normalize();

    /// <summary>
    /// Export file: everything except transient state (pause end, update check bookkeeping).
    /// </summary>
    public static string Export(EventideSettings settings)
    {
        var copy = settings.Clone();
        copy.PausedUntil = null;
        copy.LastUpdateCheck = null;
        copy.NotifiedVersion = null;
        copy.LatestVersion = null;
        copy.LatestReleaseUrl = null;
        return Serialize(copy);
    }

    /// <summary>Replaces the settings with an imported file (keeps the autostart marker and the running pause state).</summary>
    public EventideSettings Import(string json)
    {
        var imported = Parse(json);
        return WithLock(() =>
        {
            var current = LoadUnlocked();
            imported.AutostartInitialized = current.AutostartInitialized;
            imported.PausedUntil = current.PausedUntil;
            InitAppearance(imported);
            imported.Normalize();
            SaveUnlocked(imported);
            return imported;
        });
    }

    /// <summary>Back to defaults; "Start with Windows" (registry) is not touched and not switched on again.</summary>
    public EventideSettings Reset() => WithLock(() =>
    {
        var fresh = InitAppearance(new EventideSettings { AutostartInitialized = true }.Normalize());
        SaveUnlocked(fresh);
        return fresh;
    });

    /// <summary>Reads the current file, applies <paramref name="change"/> and writes it back – atomically for both processes.</summary>
    public EventideSettings Update(Action<EventideSettings> change) => WithLock(() =>
    {
        var settings = LoadUnlocked();
        change(settings);
        settings.Normalize();
        SaveUnlocked(settings);
        return settings;
    });

    private EventideSettings LoadUnlocked()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var json = File.ReadAllText(FilePath);
                var loaded = JsonSerializer.Deserialize<EventideSettings>(json, Json);
                if (loaded is not null)
                {
                    return InitAppearance(loaded.Normalize());
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            // Unreadable or damaged file: start with defaults, keep a copy for the user.
            TryBackupDamaged();
        }

        return InitAppearance(new EventideSettings().Normalize());
    }

    private void SaveUnlocked(EventideSettings settings)
    {
        System.IO.Directory.CreateDirectory(Directory);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, Json));
        File.Move(temp, FilePath, overwrite: true);
    }

    private void TryBackupDamaged()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                File.Copy(FilePath, FilePath + ".damaged", overwrite: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // best effort
        }
    }

    private static T WithLock<T>(Func<T> action)
    {
        using var mutex = new Mutex(false, MutexName);
        var owned = false;
        try
        {
            try
            {
                owned = mutex.WaitOne(TimeSpan.FromSeconds(3));
            }
            catch (AbandonedMutexException)
            {
                owned = true;
            }

            return action();
        }
        finally
        {
            if (owned)
            {
                mutex.ReleaseMutex();
            }
        }
    }
}
