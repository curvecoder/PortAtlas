using System.Diagnostics;
using System.Text;
using AwesomeAssertions;
using PortAtlas.Tests.Documentation;

namespace PortAtlas.Tests.Release;

/// <summary>
/// The check that a release holds no path or word of the machine that built it (<c>scripts/Test-ReleaseTraces.ps1</c>,
/// run by <c>scripts/publish-release.ps1</c> before any archive is written).
/// </summary>
public sealed class ReleaseTraceScriptTests : IDisposable
{
    private const string BuildFolder = @"X:\Build\Someone\PortAtlas";

    private static readonly TimeSpan ScriptTimeout = TimeSpan.FromMinutes(2);

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("portatlas-traces-");

    [Fact]
    public async Task Scan_WhenNoFileHoldsATerm_ExitsWithZero()
    {
        await WriteAsync("PortAtlas.exe", Encoding.UTF8.GetBytes("/_/PortAtlas.Cli/Program.cs"));

        var result = await RunAsync(BuildFolder);

        result.ExitCode.Should().Be(0, result.Errors);
    }

    [Fact]
    public async Task Scan_WhenABinaryHoldsTheTermInUtf8_ExitsWithOneAndNamesTheFile()
    {
        await WriteAsync("lib/PortAtlas.Gui.dll", [0, 1, .. Encoding.UTF8.GetBytes(@"X:\Build\Someone\PortAtlas\PortAtlas.Gui\obj\PortAtlas.Gui.pdb"), 0]);

        var result = await RunAsync(BuildFolder);

        result.ExitCode.Should().Be(1);
        result.Errors.Should().Contain("lib/PortAtlas.Gui.dll holds");
    }

    [Fact]
    public async Task Scan_WhenABinaryHoldsTheTermInUtf16WithOtherCaseAndSlashes_ExitsWithOne()
    {
        await WriteAsync("PortAtlas.exe", Encoding.Unicode.GetBytes("x:/build/someone/portatlas/PortAtlas.Cli/Program.cs"));

        var result = await RunAsync(BuildFolder);

        result.ExitCode.Should().Be(1);
        result.Errors.Should().Contain("PortAtlas.exe holds");
    }

    [Fact]
    public async Task Scan_WhenADocumentHoldsAGivenWord_NamesTheFileAndThatWord()
    {
        await WriteAsync("README.md", Encoding.UTF8.GetBytes("The copy lives under Someone's folder."));

        var result = await RunAsync(BuildFolder, "someone");

        result.ExitCode.Should().Be(1);
        result.Errors.Should().Contain("README.md holds someone");
    }

    [Fact]
    public async Task Scan_WhenOnlyABlankTermIsGiven_ExitsWithTwoInsteadOfLettingTheReleasePass()
    {
        await WriteAsync("PortAtlas.exe", Encoding.UTF8.GetBytes(BuildFolder));

        var result = await RunAsync(" ");

        result.ExitCode.Should().Be(2);
    }

    public void Dispose() => directory.Delete(recursive: true);

    private Task WriteAsync(string relativePath, byte[] content)
    {
        var path = Path.Combine(directory.FullName, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? directory.FullName);
        return File.WriteAllBytesAsync(path, content);
    }

    private async Task<ScriptResult> RunAsync(params string[] terms)
    {
        var script = Path.Combine(DocumentationPageProvider.RepositoryRoot, "scripts", "Test-ReleaseTraces.ps1");
        var start = new ProcessStartInfo("powershell.exe")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        // The terms are separate arguments after -File: a list joined by commas would reach the script as one term.
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script, directory.FullName }.Concat(terms))
        {
            start.ArgumentList.Add(argument);
        }

        using var timeout = new CancellationTokenSource(ScriptTimeout);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("powershell.exe did not start.");
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var errors = process.StandardError.ReadToEndAsync(timeout.Token);
        await process.WaitForExitAsync(timeout.Token);
        await output;
        return new ScriptResult(process.ExitCode, await errors);
    }

    private sealed record ScriptResult(int ExitCode, string Errors);
}
