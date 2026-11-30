using PadBridge.Core;
using Xunit;

namespace PadBridge.Tests;

public sealed class AppConfigTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "padbridge-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private string PathIn(string name) => Path.Combine(_dir, name);

    [Fact]
    public void Default_ValidatesClean()
    {
        var cfg = AppConfig.CreateDefault();
        Assert.Empty(cfg.Validate());
        Assert.Equal("LeftStickUp", cfg.Bindings["W"]);
        Assert.Equal("LeftStickUp", cfg.Bindings["w"]); // case-insensitive keys
        Assert.Equal("RT", cfg.Bindings["MouseLeft"]);
        Assert.Equal("LT", cfg.Bindings["MouseRight"]);
        Assert.Equal("A", cfg.Bindings["Space"]);
        Assert.Equal("F8", cfg.ToggleKey);
        Assert.Equal("F7", cfg.MouseToggleKey);
    }

    [Fact]
    public void Load_MissingFile_CreatesDefaultThenReloadsEqual()
    {
        var path = PathIn(Path.Combine("sub", "config.json"));
        Assert.False(File.Exists(path));

        var first = AppConfig.Load(path);
        Assert.True(File.Exists(path));

        var second = AppConfig.Load(path);
        Assert.Equal(first.Bindings.Count, second.Bindings.Count);
        foreach (var (k, v) in first.Bindings)
            Assert.Equal(v, second.Bindings[k]);
        Assert.Equal(first.ToggleKey, second.ToggleKey);
        Assert.Equal(first.MouseToggleKey, second.MouseToggleKey);
        Assert.Equal(first.WalkScale, second.WalkScale);
        Assert.Equal(first.TickRateHz, second.TickRateHz);
        Assert.Equal(first.BlockMappedInput, second.BlockMappedInput);
        Assert.Equal(first.Mouse.Sensitivity, second.Mouse.Sensitivity);
        Assert.Equal(first.Mouse.AntiDeadzone, second.Mouse.AntiDeadzone);
        Assert.Equal(first.Mouse.SmoothingMs, second.Mouse.SmoothingMs);
        Assert.Empty(second.Validate());
    }

    [Fact]
    public void Save_WritesCamelCaseAndKeepsKeyNames()
    {
        var path = PathIn("config.json");
        var cfg = AppConfig.CreateDefault();
        cfg.Save(path);
        var json = File.ReadAllText(path);
        Assert.Contains("\"bindings\"", json);
        Assert.Contains("\"toggleKey\"", json);
        Assert.Contains("\"mouse\"", json);
        Assert.Contains("\"antiDeadzone\"", json);
        Assert.Contains("\"MouseLeft\"", json); // dictionary keys are not camel-cased
        Assert.Contains("\"LShift\"", json);
    }

    [Fact]
    public void Load_AllowsCommentsTrailingCommasAndCaseInsensitiveBindings()
    {
        var path = PathIn("config.json");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(path, """
        {
          // comment
          "bindings": { "space": "A", "MOUSELEFT": "RT", },
          "toggleKey": "F9",
          "targetProcesses": ["RobloxPlayerBeta.exe"],
          "mouse": { "sensitivity": 2.5, "invertY": true },
        }
        """);
        var cfg = AppConfig.Load(path);
        Assert.Equal("A", cfg.Bindings["Space"]);
        Assert.Equal("RT", cfg.Bindings["MouseLeft"]);
        Assert.Equal("F9", cfg.ToggleKey);
        Assert.Equal("F7", cfg.MouseToggleKey); // default kept
        Assert.Equal(2.5, cfg.Mouse.Sensitivity);
        Assert.True(cfg.Mouse.InvertY);
        Assert.Equal(new[] { "RobloxPlayerBeta.exe" }, cfg.TargetProcesses);
        Assert.Empty(cfg.Validate());
    }

    [Fact]
    public void Load_MalformedJson_ThrowsConfigException()
    {
        var path = PathIn("bad.json");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(path, "{\n  \"bindings\": { \"W\": \"LeftStickUp\" \n  \"toggleKey\": \n}");
        var ex = Assert.Throws<ConfigException>(() => AppConfig.Load(path));
        Assert.Contains("dòng", ex.Message);
    }

    [Fact]
    public void Load_NullSubObjects_GetDefaults()
    {
        var cfg = AppConfig.Parse("""{ "bindings": null, "mouse": null, "targetProcesses": null, "toggleKey": null }""");
        Assert.NotNull(cfg.Bindings);
        Assert.Empty(cfg.Bindings);
        Assert.NotNull(cfg.Mouse);
        Assert.Equal(1.0, cfg.Mouse.Sensitivity);
        Assert.NotNull(cfg.TargetProcesses);
        Assert.Equal("F8", cfg.ToggleKey);
    }

    [Fact]
    public void Load_ClampsNumericSettings()
    {
        var high = AppConfig.Parse("""
        { "walkScale": 5, "tickRateHz": 99999,
          "mouse": { "sensitivity": 100, "fullSpeedCountsPerSecond": 1e9, "antiDeadzone": 2, "curve": 50, "smoothingMs": 5000 } }
        """);
        Assert.Equal(1.0, high.WalkScale);
        Assert.Equal(1000, high.TickRateHz);
        Assert.Equal(20, high.Mouse.Sensitivity);
        Assert.Equal(50000, high.Mouse.FullSpeedCountsPerSecond);
        Assert.Equal(0.9, high.Mouse.AntiDeadzone);
        Assert.Equal(5, high.Mouse.Curve);
        Assert.Equal(200, high.Mouse.SmoothingMs);

        var low = AppConfig.Parse("""
        { "walkScale": 0, "tickRateHz": 1,
          "mouse": { "sensitivity": 0, "fullSpeedCountsPerSecond": 1, "antiDeadzone": -1, "curve": 0, "smoothingMs": -10 } }
        """);
        Assert.Equal(0.1, low.WalkScale);
        Assert.Equal(60, low.TickRateHz);
        Assert.Equal(0.05, low.Mouse.Sensitivity);
        Assert.Equal(100, low.Mouse.FullSpeedCountsPerSecond);
        Assert.Equal(0, low.Mouse.AntiDeadzone);
        Assert.Equal(0.2, low.Mouse.Curve);
        Assert.Equal(0, low.Mouse.SmoothingMs);
    }

    [Fact]
    public void Validate_ReportsUnknownKeysAndTargets()
    {
        var cfg = AppConfig.CreateDefault();
        cfg.Bindings["Foo"] = "A";
        cfg.Bindings["G"] = "Jump";
        var problems = cfg.Validate();
        Assert.Contains(problems, p => p.Contains("'Foo'"));
        Assert.Contains(problems, p => p.Contains("'Jump'"));
        Assert.Equal(2, problems.Count);
    }

    [Fact]
    public void Validate_ReportsBoundToggleKeys()
    {
        var cfg = AppConfig.CreateDefault();
        cfg.Bindings["F8"] = "A";
        cfg.Bindings["F7"] = "B";
        var problems = cfg.Validate();
        Assert.Contains(problems, p => p.Contains("'F8'") && p.Contains("toggleKey"));
        Assert.Contains(problems, p => p.Contains("'F7'") && p.Contains("mouseToggleKey"));
    }

    [Fact]
    public void Validate_ReportsBadOrDuplicateToggleKeys()
    {
        var cfg = AppConfig.CreateDefault();
        cfg.ToggleKey = "Nope";
        Assert.Contains(cfg.Validate(), p => p.Contains("'Nope'"));

        cfg = AppConfig.CreateDefault();
        cfg.ToggleKey = "F9";
        cfg.MouseToggleKey = "f9";
        Assert.Contains(cfg.Validate(), p => p.Contains("trùng"));
    }

    [Fact]
    public void Validate_ReportsPathInTargetProcesses()
    {
        var cfg = AppConfig.CreateDefault();
        cfg.TargetProcesses.Add(@"C:\Games\RobloxPlayerBeta.exe");
        Assert.Single(cfg.Validate());
    }

    [Fact]
    public void HoldToPauseKey_DefaultsToLAlt_AndCannotBeBound()
    {
        var cfg = AppConfig.CreateDefault();
        Assert.Equal("LAlt", cfg.HoldToPauseKey);
        cfg.Bindings["LAlt"] = "A";
        Assert.Contains(cfg.Validate(), p => p.Contains("holdToPauseKey"));
        Assert.False(new InputMapper(cfg).IsMapped(0xA4)); // LAlt stays unbound
    }

    [Fact]
    public void HoldToPauseKey_EmptyIsAllowed_InvalidIsReported()
    {
        var cfg = AppConfig.Parse("{ \"holdToPauseKey\": \"\" }");
        Assert.Equal("", cfg.HoldToPauseKey);
        Assert.Empty(cfg.Validate());

        cfg = AppConfig.Parse("{ \"holdToPauseKey\": \"NotAKey\" }");
        Assert.Contains(cfg.Validate(), p => p.Contains("holdToPauseKey"));

        cfg = AppConfig.Parse("{ \"holdToPauseKey\": \"MouseLeft\" }");
        Assert.Contains(cfg.Validate(), p => p.Contains("holdToPauseKey"));
    }
}
