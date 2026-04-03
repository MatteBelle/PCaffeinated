using System.Diagnostics;
using Xunit;

namespace PCaffeinated.Tests;

/// <summary>
/// Black-box process-level tests for pcaffeinated.exe.
///
/// These tests do NOT reference Program.cs — they operate purely via
/// Process.Start and filesystem checks.
///
/// Prerequisite: publish the app before running the Process-category tests:
///   dotnet publish -c Release -r win-x64 --self-contained true
///   (from PCaffeinated-1.0.0/)
/// </summary>
public class ProcessTests : IDisposable
{
    // -----------------------------------------------------------------------
    // Paths — resolved relative to the test DLL output directory.
    //
    // AppContext.BaseDirectory is:
    //   PCaffeinated.Tests/bin/<config>/net8.0-windows/
    // Four levels up reaches the solution root (PCaffeinated/),
    // then we descend into the app project.
    // -----------------------------------------------------------------------

    private static readonly string AppProjectRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "PCaffeinated-1.0.0"));

    private static readonly string ExePath = Path.Combine(
        AppProjectRoot,
        "bin", "Release", "net8.0-windows", "win-x64", "publish",
        "pcaffeinated.exe");

    private static readonly string IconPath = Path.Combine(
        AppProjectRoot, "assets", "PCaffeinated-logo.ico");

    // Processes spawned by tests — killed in Dispose().
    private Process? _proc1;
    private Process? _proc2;

    public ProcessTests()
    {
        // Kill any orphaned instances left by previous test runs.
        // Without this, the named mutex would already be held and every
        // launch would exit immediately (single-instance enforcement).
        foreach (var p in Process.GetProcessesByName("pcaffeinated"))
        {
            try { p.Kill(entireProcessTree: false); p.WaitForExit(2000); }
            catch { /* best-effort */ }
            finally { p.Dispose(); }
        }
    }

    // -----------------------------------------------------------------------
    // Helper
    // -----------------------------------------------------------------------

    private static Process StartApp()
    {
        var psi = new ProcessStartInfo(ExePath)
        {
            // UseShellExecute = true is required for WinForms tray apps;
            // without it the STA message loop may not initialize correctly.
            UseShellExecute = true,
            WindowStyle     = ProcessWindowStyle.Hidden,
        };
        return Process.Start(psi)
            ?? throw new InvalidOperationException("Process.Start returned null.");
    }

    // -----------------------------------------------------------------------
    // Asset integrity — no exe launch, pure filesystem.
    // -----------------------------------------------------------------------

    [Fact]
    [Trait("Category", "Assets")]
    public void IconFile_Exists()
    {
        Assert.True(File.Exists(IconPath),
            $"Icon not found at: {IconPath}");
    }

    [Fact]
    [Trait("Category", "Assets")]
    public void IconFile_IsNonZero()
    {
        Assert.True(new FileInfo(IconPath).Length > 0,
            $"Icon file is empty: {IconPath}");
    }

    [Fact]
    [Trait("Category", "Assets")]
    public void IconFile_HasValidIcoMagicBytes()
    {
        // ICO format: bytes 0-1 = 0x00 0x00 (reserved)
        //             bytes 2-3 = 0x01 0x00 (type = icon)
        using var fs = File.OpenRead(IconPath);
        var header = new byte[4];
        Assert.Equal(4, fs.Read(header, 0, 4));
        Assert.Equal(0x00, header[0]);
        Assert.Equal(0x00, header[1]);
        Assert.Equal(0x01, header[2]);
        Assert.Equal(0x00, header[3]);
    }

    // -----------------------------------------------------------------------
    // Build artifact — verifies publish output exists.
    // -----------------------------------------------------------------------

    [Fact]
    [Trait("Category", "Build")]
    public void PublishedExe_Exists()
    {
        Assert.True(File.Exists(ExePath),
            $"Published exe not found at: {ExePath}\n" +
            "Run from PCaffeinated-1.0.0/: dotnet publish -c Release -r win-x64 --self-contained true");
    }

    [Fact]
    [Trait("Category", "Build")]
    public void PublishedExe_IsNonZero()
    {
        Assert.True(new FileInfo(ExePath).Length > 0,
            $"Published exe is empty: {ExePath}");
    }

    // -----------------------------------------------------------------------
    // Process-level smoke tests.
    // These briefly display a tray icon — that is expected.
    // Do NOT run while an instance of PCaffeinated is already running.
    // -----------------------------------------------------------------------

    [Fact]
    [Trait("Category", "Process")]
    public void App_StartsAndRemainsRunning()
    {
        _proc1 = StartApp();

        // A healthy tray app must NOT exit on its own within 2 s.
        bool exitedEarly = _proc1.WaitForExit(2000);

        Assert.False(exitedEarly,
            "App exited within 2 s — expected it to stay running as a tray process.");
    }

    [Fact]
    [Trait("Category", "Process")]
    public void SecondInstance_ExitsImmediately_WhenFirstIsRunning()
    {
        _proc1 = StartApp();

        // Wait for the first instance to acquire its named mutex.
        Thread.Sleep(1500);
        Assert.False(_proc1.HasExited, "First instance exited prematurely.");

        // A second launch must detect the mutex and return immediately.
        _proc2 = StartApp();
        bool secondExited = _proc2.WaitForExit(3000);

        Assert.True(secondExited,
            "Second instance did not exit within 3 s — single-instance enforcement may be broken.");
    }

    [Fact]
    [Trait("Category", "Process")]
    public void App_ExitsCleanly_WhenKilled()
    {
        _proc1 = StartApp();
        Thread.Sleep(1500);
        Assert.False(_proc1.HasExited, "App exited before Kill() — test precondition not met.");

        _proc1.Kill(entireProcessTree: false);

        Assert.True(_proc1.WaitForExit(5000),
            "Process did not terminate within 5 s after Kill().");
    }

    // -----------------------------------------------------------------------
    // Cleanup — kills any process started by this test instance.
    // xUnit calls Dispose() after each test method.
    // -----------------------------------------------------------------------

    public void Dispose()
    {
        foreach (var p in new[] { _proc1, _proc2 })
        {
            try
            {
                if (p is { HasExited: false })
                    p.Kill(entireProcessTree: false);
                p?.WaitForExit(2000);
                p?.Dispose();
            }
            catch { /* best-effort */ }
        }
    }
}
