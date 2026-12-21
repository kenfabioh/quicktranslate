using QuickTranslate.Core.Security;
using QuickTranslate.Core.Settings;

namespace QuickTranslate.Tests;

public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "qt-tests-" + Guid.NewGuid().ToString("N"));
    public TempDir() => Directory.CreateDirectory(Path);
    public string File(string name) => System.IO.Path.Combine(Path, name);
    public void Dispose() { try { Directory.Delete(Path, true); } catch { } }
}

public class SettingsStoreTests
{
    [Fact]
    public void Missing_file_loads_defaults()
    {
        using var dir = new TempDir();
        var store = new SettingsStore(dir.File("settings.json"));
        var s = store.Load();
        Assert.Equal("pt", s.Languages.OutgoingSource);
        Assert.Equal("en", s.Languages.OutgoingTarget);
        Assert.Equal("Ctrl+Alt+T", s.Hotkeys.TranslateReplace);
        Assert.False(s.Hotkeys.TranslateAndSendEnabled);
        Assert.True(s.Hotkeys.TranslateIncomingEnabled);
        Assert.Equal("Ctrl+Alt+R", s.Hotkeys.TranslateIncoming);
        Assert.True(s.Apps.RestrictToApps);
        Assert.Contains("Discord", s.Apps.AllowedProcesses);
        Assert.Empty(s.Privacy.ConsentedEngines);
        Assert.False(store.RecoveredFromCorruption);
    }

    [Fact]
    public void Save_then_load_round_trips()
    {
        using var dir = new TempDir();
        var path = dir.File("sub/settings.json");
        var store = new SettingsStore(path);
        store.Load();
        store.Current.General.Theme = ThemeMode.Dark;
        store.Current.Languages.OutgoingTarget = "es";
        store.Current.Glossary.ProtectedTerms.Add("Kubernetes");
        store.Current.Privacy.ConsentedEngines.Add("google-unofficial");
        store.Save();

        var loaded = new SettingsStore(path).Load();
        Assert.Equal(ThemeMode.Dark, loaded.General.Theme);
        Assert.Equal("es", loaded.Languages.OutgoingTarget);
        Assert.Equal(new[] { "Kubernetes" }, loaded.Glossary.ProtectedTerms);
        Assert.Equal(new[] { "google-unofficial" }, loaded.Privacy.ConsentedEngines);
        Assert.Contains("\"theme\"", File.ReadAllText(path).ToLowerInvariant());
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void Corrupt_file_falls_back_to_defaults_and_keeps_a_copy()
    {
        using var dir = new TempDir();
        var path = dir.File("settings.json");
        File.WriteAllText(path, "{ isto não é json");

        var store = new SettingsStore(path);
        var s = store.Load();

        Assert.True(store.RecoveredFromCorruption);
        Assert.Equal("en", s.Languages.OutgoingTarget);
        Assert.True(File.Exists(path + ".corrompido"));
    }

    [Fact]
    public void Normalize_repairs_invalid_values()
    {
        using var dir = new TempDir();
        var path = dir.File("settings.json");
        File.WriteAllText(path, """
            { "hotkeys": { "translateReplace": "lixo", "translateIncoming": "x" },
              "languages": { "outgoingTarget": "" },
              "advanced": { "pasteDelayMs": 999999, "maxTextLength": 1 },
              "apps": { "allowedProcesses": ["Discord.exe", "discord", " Telegram ", ""] },
              "glossary": { "protectedTerms": ["  API ", "api", ""] } }
            """);

        var s = new SettingsStore(path).Load();

        Assert.Equal(HotkeySettings.DefaultTranslateReplace, s.Hotkeys.TranslateReplace);
        Assert.Equal(HotkeySettings.DefaultTranslateIncoming, s.Hotkeys.TranslateIncoming);
        Assert.Equal("en", s.Languages.OutgoingTarget);
        Assert.Equal(2000, s.Advanced.PasteDelayMs);
        Assert.Equal(100, s.Advanced.MaxTextLength);
        Assert.Equal(new[] { "Discord", "Telegram" }, s.Apps.AllowedProcesses);
        Assert.Equal(new[] { "API" }, s.Glossary.ProtectedTerms);
    }

    [Fact]
    public void Json_with_unknown_and_missing_properties_is_accepted()
    {
        using var dir = new TempDir();
        var path = dir.File("settings.json");
        File.WriteAllText(path, """{ "futuro": 1, "general": { "theme": "Light" } }""");
        var s = new SettingsStore(path).Load();
        Assert.Equal(ThemeMode.Light, s.General.Theme);
        Assert.NotEmpty(s.Engines);
    }
}

public class DpapiSecretStoreTests
{
    [Fact]
    public void Stores_encrypted_and_reads_back()
    {
        using var dir = new TempDir();
        var path = dir.File("secrets.dat");
        var store = new DpapiSecretStore(path);

        store.Set("deepl", "chave-super-secreta:fx");

        Assert.Equal("chave-super-secreta:fx", store.Get("deepl"));
        Assert.Equal("chave-super-secreta:fx", new DpapiSecretStore(path).Get("deepl"));
        Assert.DoesNotContain("chave-super-secreta", File.ReadAllText(path));
        Assert.Null(store.Get("inexistente"));
    }

    [Fact]
    public void Remove_deletes_the_secret_and_corrupt_values_return_null()
    {
        using var dir = new TempDir();
        var path = dir.File("secrets.dat");
        var store = new DpapiSecretStore(path);
        store.Set("a", "1");
        store.Set("b", "2");
        store.Remove("a");
        Assert.Null(store.Get("a"));
        Assert.Equal("2", store.Get("b"));

        File.WriteAllText(path, """{ "b": "AAAA" }""");
        Assert.Null(new DpapiSecretStore(path).Get("b"));
    }
}
