using StoneForge;
using StoneForge.Patcher;

public sealed class MslSandboxTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sf-sandbox-" + Guid.NewGuid().ToString("N"));
    public MslSandboxTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);

    private SmlRuntimeSelection Select(string? config)
    {
        var game = new GameFolder(_root);
        Directory.CreateDirectory(game.Dotnet);
        string path = Path.Combine(_root, "test.sml");
        File.WriteAllBytes(path, SmlEnhancedTests.Package(SmlEnhancedTests.Assembly("TestMod", "public class TestMod {}"), false));
        if (config != null) File.WriteAllText(Path.Combine(game.Dotnet, SmlRuntimeSelection.ConfigFile), config);
        return SmlRuntimeSelection.Select(game, new[] { new SmlPackage(SmlCatalog.Id(path), "test", path, SmlRuntimeSelection.Hash(path)) });
    }

    [Fact]
    public void Sandbox_is_on_and_scanning_off_unless_msl_runtime_json_says_otherwise()
    {
        Assert.Equal(new MslSandboxOptions(true, false, MslSandboxOptions.DefaultMemoryLimit), Select(null).Sandbox);
        Assert.Equal(new MslSandboxOptions(false, true, 2048UL << 20),
            Select("{\"Mode\":\"standard\",\"Sandbox\":false,\"DefenderScan\":true,\"SandboxMemoryLimitMB\":2048}").Sandbox);
        Assert.Throws<InvalidDataException>(() => Select("{\"SandboxMemoryLimitMB\":100}"));
        // (Not part of the key: it changes how packages run, not what they make - no repatch for it.)
        var selection = new SmlRuntimeSelection(false, null, new());
        Assert.Equal(selection.Key, (selection with { Sandbox = new(false) }).Key);
    }

    [Theory]
    [InlineData(@"C:\plain\path.json")]
    [InlineData(@"C:\with space\request.json")]
    [InlineData(@"C:\trailing slash\")]
    [InlineData("say \"hi\"")]
    [InlineData("")]
    public void Arguments_are_quoted_as_the_c_runtime_reads_them(string argument)
    {
        // (cmd's own parsing isn't the C runtime's: check the rules directly.)
        string quoted = HelperProcess.Quote(argument);
        Assert.Equal(argument, Unquote(quoted));
    }

    private static string Unquote(string text)
    {
        var result = new System.Text.StringBuilder();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            int slashes = 0;
            while (i < text.Length && text[i] == '\\') { slashes++; i++; }
            if (i < text.Length && text[i] == '"')
            {
                result.Append('\\', slashes / 2);
                if (slashes % 2 == 1) result.Append('"');
                else quoted = !quoted;
            }
            else
            {
                result.Append('\\', slashes);
                if (i < text.Length) result.Append(text[i]);
            }
        }
        Assert.False(quoted);
        return result.ToString();
    }

    private static (int ExitCode, string Output) Run(string command, string work, bool lowIntegrity, ulong? memoryLimit)
    {
        using var job = new KillOnExitJob(memoryLimit);
        using var token = lowIntegrity ? LowIntegrity.Token(out string? error) : null;
        Assert.True(!lowIntegrity || token != null);
        string cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        using var process = HelperProcess.Start(cmd, "/d /c " + command, work, null, token, job, out bool inJob);
        Assert.True(inJob);
        Assert.Equal(memoryLimit != null, job.Limited);
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        Assert.True(process.WaitForExit(30_000));
        return (process.ExitCode, output.Result + errors.Result);
    }

    [Fact]
    public void Low_integrity_helper_writes_only_its_labeled_work_folder()
    {
        string work = Path.Combine(_root, "work");
        string outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(work);
        Directory.CreateDirectory(outside);
        Assert.True(LowIntegrity.Label(work, out string? error), error);
        var (_, output) = Run($"echo in> \"{work}\\in.txt\" & echo out> \"{outside}\\out.txt\" & echo done", work, true, null);
        Assert.Contains("done", output);
        Assert.True(File.Exists(Path.Combine(work, "in.txt")), output);
        Assert.False(File.Exists(Path.Combine(outside, "out.txt")), output);
    }

    [Fact]
    public void Limited_job_keeps_the_helper_to_one_process()
    {
        string work = Path.Combine(_root, "work");
        Directory.CreateDirectory(work);
        // (cmd's echo is built in; a nested cmd is a second process, which the job refuses.)
        var (_, output) = Run($"cmd /d /c echo child> \"{work}\\child.txt\" & echo parent> \"{work}\\parent.txt\"", work, false, 1UL << 30);
        Assert.True(File.Exists(Path.Combine(work, "parent.txt")), output);
        // (The outer cmd opens the redirect itself, so the file may be there - empty: the nested cmd never ran.)
        string child = Path.Combine(work, "child.txt");
        Assert.False(File.Exists(child) && File.ReadAllText(child).Contains("child"), output);
        // (Without the limits the same nested command runs.)
        Run($"cmd /d /c echo child> \"{child}\"", work, false, null);
        Assert.Contains("child", File.ReadAllText(child));
    }

    [Theory]
    [InlineData(0, "Clean")]
    [InlineData(2, "Threat")]
    [InlineData(-2147024891, "Failed")]
    [InlineData(1, "Failed")]
    public void Defender_exit_codes_are_read_as_clean_threat_or_not_scanned(int exitCode, string expected) =>
        Assert.Equal(expected, DefenderScan.Interpret(exitCode).ToString());
}
