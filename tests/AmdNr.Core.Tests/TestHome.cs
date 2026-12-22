using System.Reflection;
using System.Runtime.CompilerServices;
using Xunit.Abstractions;
using Xunit.Sdk;

[assembly: Xunit.TestFramework("AmdNr.Core.Tests.CleanFramework", "AmdNr.Core.Tests")]

namespace AmdNr.Core.Tests;

internal static class TestHome
{
    /// <summary>The one folder a run writes in, %TEMP% to everything in it. <see cref="CleanFramework"/> takes it out: each
    /// run left some 700 folders behind.</summary>
    internal static string Temp { get; private set; } = "";

    /// <summary>Runs before any test touches AppPaths, which reads AMDNR_HOME once and caches it.
    /// Without this the download tests write into the real %AppData% cache -- which they did, once,
    /// and left five folders behind.</summary>
    [ModuleInitializer]
    internal static void Redirect()
    {
        var run = Guid.NewGuid().ToString("N");
        Temp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "amdnr-run-" + run[..8])).FullName;
        Environment.SetEnvironmentVariable("TMP", Temp);
        Environment.SetEnvironmentVariable("TEMP", Temp);
        Environment.SetEnvironmentVariable("AMDNR_HOME", Path.Combine(Temp, "home"));
        // The same for the Vulkan layers: a key of this run's, never the loader's own.
        Environment.SetEnvironmentVariable("AMDNR_LAYER_KEY", $@"SOFTWARE\AmdNrTests\{run}\ImplicitLayers");
        // An RTSS on the machine running the tests is no part of any folder's report.
        Environment.SetEnvironmentVariable("AMDNR_NO_RTSS", "1");
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            using var tests = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"SOFTWARE\AmdNrTests", writable: true);
            tests?.DeleteSubKeyTree(run, throwOnMissingSubKey: false);
            if (tests?.SubKeyCount == 0) Microsoft.Win32.Registry.CurrentUser.DeleteSubKey(@"SOFTWARE\AmdNrTests", false);
        };
    }
}

/// <summary>xunit's own, that takes the run's folder out once the last test is done: at the process's exit the test host
/// is given 100 ms.</summary>
public sealed class CleanFramework(IMessageSink sink) : XunitTestFramework(sink)
{
    protected override ITestFrameworkExecutor CreateExecutor(AssemblyName name) =>
        new Executor(name, SourceInformationProvider, DiagnosticMessageSink);

    private sealed class Executor(AssemblyName name, ISourceInformationProvider sources, IMessageSink sink)
        : XunitTestFrameworkExecutor(name, sources, sink)
    {
        protected override async void RunTestCases(IEnumerable<IXunitTestCase> cases, IMessageSink results, ITestFrameworkExecutionOptions options)
        {
            using var runner = new Runner(TestAssembly, cases, DiagnosticMessageSink, results, options);
            await runner.RunAsync();
        }
    }

    private sealed class Runner(ITestAssembly assembly, IEnumerable<IXunitTestCase> cases, IMessageSink sink, IMessageSink results,
        ITestFrameworkExecutionOptions options) : XunitTestAssemblyRunner(assembly, cases, sink, results, options)
    {
        protected override async Task BeforeTestAssemblyFinishedAsync()
        {
            await base.BeforeTestAssemblyFinishedAsync();
            // Never into a junction, which some tests make. One whose target went first fails the first pass, and is gone.
            var all = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
            for (var pass = 0; pass < 2 && Directory.Exists(TestHome.Temp); pass++)
                try
                {
                    foreach (var file in Directory.EnumerateFiles(TestHome.Temp, "*", all)) File.SetAttributes(file, FileAttributes.Normal);
                    Directory.Delete(TestHome.Temp, recursive: true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a file still held stays */ }
        }
    }
}
