using System.IO.Compression;
using QuickTranslate.Core.Installation;
using QuickTranslate.Tests.Helpers;

namespace QuickTranslate.Tests;

public class InstallEngineTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeInstallEnv _env;
    private readonly InstallEngine _engine;
    private readonly string _setupExe;

    public InstallEngineTests()
    {
        _env = new FakeInstallEnv(_dir.File("start"), _dir.File("desktop"));
        Directory.CreateDirectory(_env.StartMenuDirectory);
        Directory.CreateDirectory(_env.DesktopDirectory);
        _engine = new InstallEngine(_env);
        _setupExe = _dir.File("Setup.exe");
        File.WriteAllText(_setupExe, "setup");
    }

    public void Dispose() => _dir.Dispose();

    private static MemoryStream Zip(params (string Name, string Content)[] files)
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                using var w = new StreamWriter(zip.CreateEntry(name).Open());
                w.Write(content);
            }
        }

        ms.Position = 0;
        return ms;
    }

    private string Target => _dir.File(Path.Combine("apps", "QuickTranslate"));

    private void Install(MemoryStream payload, bool desktop = false, string? version = "0.4.0") =>
        _engine.Install(payload, new InstallOptions(Target, version!, desktop), _setupExe);

    [Fact]
    public void Installs_files_shortcuts_setup_and_uninstall_entry()
    {
        Install(Zip(("QuickTranslate.exe", "exe"), ("lib/a.dll", "dll")), desktop: true);

        Assert.Equal("exe", File.ReadAllText(Path.Combine(Target, "QuickTranslate.exe")));
        Assert.Equal("dll", File.ReadAllText(Path.Combine(Target, "lib", "a.dll")));
        Assert.True(File.Exists(Path.Combine(Target, "Setup.exe")));
        Assert.Equal(2, _env.Shortcuts.Count);
        Assert.Contains(_env.Shortcuts, s => s.Path.StartsWith(_env.StartMenuDirectory));
        Assert.Contains(_env.Shortcuts, s => s.Path.StartsWith(_env.DesktopDirectory));
        Assert.All(_env.Shortcuts, s => Assert.Equal(Path.Combine(Target, "QuickTranslate.exe"), s.Target));

        var entry = Assert.IsType<UninstallEntry>(_env.Entry);
        Assert.Equal("0.4.0", entry.DisplayVersion);
        Assert.Equal(Target, entry.InstallLocation);
        Assert.EndsWith("Setup.exe\" /uninstall", entry.UninstallCommand);
        Assert.False(Directory.Exists(Target + ".novo"));
    }

    [Fact]
    public void Desktop_shortcut_is_optional()
    {
        Install(Zip(("QuickTranslate.exe", "exe")));
        Assert.Single(_env.Shortcuts);
    }

    [Fact]
    public void Upgrade_replaces_old_files_and_leaves_no_leftovers()
    {
        Install(Zip(("QuickTranslate.exe", "v1"), ("velho.dll", "x")));
        Install(Zip(("QuickTranslate.exe", "v2")), version: "0.5.0");

        Assert.Equal("v2", File.ReadAllText(Path.Combine(Target, "QuickTranslate.exe")));
        Assert.False(File.Exists(Path.Combine(Target, "velho.dll")));
        Assert.False(Directory.Exists(Target + ".antigo"));
        Assert.Equal("0.5.0", _env.Entry!.DisplayVersion);
    }

    [Fact]
    public void Refuses_to_install_while_the_app_is_running()
    {
        _env.Running = true;
        Assert.Throws<InstallException>(() => Install(Zip(("QuickTranslate.exe", "exe"))));
        Assert.False(Directory.Exists(Target));
    }

    [Fact]
    public void Zip_slip_entries_are_rejected_and_nothing_is_left_behind()
    {
        var evil = Zip(("QuickTranslate.exe", "exe"), ("../../fora.txt", "mal"));
        Assert.Throws<InstallException>(() => Install(evil));

        Assert.False(File.Exists(_dir.File("fora.txt")));
        Assert.False(Directory.Exists(Target));
        Assert.False(Directory.Exists(Target + ".novo"));
    }

    [Fact]
    public void Incomplete_package_is_rejected_and_keeps_the_previous_install()
    {
        Install(Zip(("QuickTranslate.exe", "bom")));
        Assert.Throws<InstallException>(() => Install(Zip(("outro.txt", "x"))));

        Assert.Equal("bom", File.ReadAllText(Path.Combine(Target, "QuickTranslate.exe")));
        Assert.False(Directory.Exists(Target + ".novo"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("relativa\\pasta")]
    [InlineData("C:\\")]
    [InlineData("C:\\Windows")]
    public void Dangerous_or_invalid_targets_are_refused(string target)
    {
        Assert.Throws<InstallException>(() =>
            _engine.Install(Zip(("QuickTranslate.exe", "exe")), new InstallOptions(target, "0.4.0", false), _setupExe));
    }

    [Fact]
    public void User_profile_and_appdata_roots_are_refused()
    {
        foreach (var f in new[] { Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.LocalApplicationData })
            Assert.Throws<InstallException>(() => InstallEngine.ValidateTarget(Environment.GetFolderPath(f)));
    }

    [Fact]
    public void Uninstall_removes_everything_except_the_running_setup_and_keeps_user_data_by_default()
    {
        Install(Zip(("QuickTranslate.exe", "exe"), ("lib/a.dll", "dll")), desktop: true);
        var data = _dir.File("dados");
        Directory.CreateDirectory(data);
        File.WriteAllText(Path.Combine(data, "settings.json"), "{}");

        var remaining = _engine.Uninstall(Target, removeUserData: false, data);

        Assert.Equal(Target, remaining);
        Assert.Equal(new[] { Path.Combine(Target, "Setup.exe") }, Directory.EnumerateFiles(Target, "*", SearchOption.AllDirectories));
        Assert.DoesNotContain(_env.Shortcuts, s => File.Exists(s.Path));
        Assert.Null(_env.Entry);
        Assert.True(_env.AutostartRemoved);
        Assert.True(File.Exists(Path.Combine(data, "settings.json")));
    }

    [Fact]
    public void Uninstall_can_also_remove_user_data()
    {
        Install(Zip(("QuickTranslate.exe", "exe")));
        var data = _dir.File("dados");
        Directory.CreateDirectory(data);
        File.WriteAllText(Path.Combine(data, "settings.json"), "{}");

        _engine.Uninstall(Target, removeUserData: true, data);

        Assert.False(Directory.Exists(data));
    }

    [Fact]
    public void Uninstall_refuses_while_running()
    {
        Install(Zip(("QuickTranslate.exe", "exe")));
        _env.Running = true;
        Assert.Throws<InstallException>(() => _engine.Uninstall(Target, false, _dir.File("dados")));
        Assert.True(File.Exists(Path.Combine(Target, "QuickTranslate.exe")));
    }
}

internal sealed class FakeInstallEnv : IInstallEnvironment
{
    public FakeInstallEnv(string startMenu, string desktop)
    {
        StartMenuDirectory = startMenu;
        DesktopDirectory = desktop;
    }

    public string StartMenuDirectory { get; }
    public string DesktopDirectory { get; }
    public bool Running { get; set; }
    public bool AutostartRemoved { get; private set; }
    public UninstallEntry? Entry { get; private set; }
    public List<(string Path, string Target)> Shortcuts { get; } = new();

    public bool IsAppRunning(string installDirectory) => Running;

    public void CreateShortcut(string shortcutPath, string targetPath, string workingDirectory, string description, string arguments = "")
    {
        File.WriteAllText(shortcutPath, "lnk");
        Shortcuts.Add((shortcutPath, targetPath));
    }

    public void WriteUninstallEntry(UninstallEntry entry) => Entry = entry;
    public void RemoveUninstallEntry() => Entry = null;
    public void RemoveAutostart() => AutostartRemoved = true;
}
