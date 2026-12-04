using System.Diagnostics;
using System.Security;
using System.Text;
using GapSonar.Core.Shared.Infrastructure.Serialization;

namespace GapSonar.TransportLab.Tests;

/// <summary>Compiles consumer code to check owner lifetimes without executing an invalid memory access.</summary>
public sealed class FixedStringRefSafetyTests
{
    /// <summary>Valid borrows compile; escaping local copies and mutating readonly/temporary owners fail for all sizes.</summary>
    [Fact]
    public void BorrowedViews_EnforceOwnerLifetimesAtCompileTime()
    {
        string directory = Path.Combine(Path.GetTempPath(), "fixed-string-ref-safety-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string library = SecurityElement.Escape(typeof(FixedString8).Assembly.Location)!;
            string project = Path.Combine(directory, "Consumer.csproj");
            File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><NuGetAudit>false</NuGetAudit><RestoreSources>" + directory + "</RestoreSources></PropertyGroup><ItemGroup><Reference Include=\"ZeroAlloc.Json\"><HintPath>" + library + "</HintPath></Reference></ItemGroup></Project>");
            string source = Path.Combine(directory, "Consumer.cs");
            File.WriteAllText(source, ValidConsumers());
            var valid = Build(project, restore: true);
            Assert.True(valid.exitCode == 0, valid.output);
            var invalid = InvalidConsumers();
            File.WriteAllText(source, invalid.source);
            var rejected = Build(project, restore: false);
            Assert.NotEqual(0, rejected.exitCode);
            foreach (string marker in invalid.markers)
                Assert.Matches(System.Text.RegularExpressions.Regex.Escape(marker) + @"\(1,\d+\): error CS(?:8166|8168|8347|8329|0192|0206|8156|1510)", rejected.output);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static string ValidConsumers()
    {
        var code = new StringBuilder("using System; using GapSonar.Core.Shared.Infrastructure.Serialization;\n");
        foreach (int size in new[] { 8, 16, 32, 64, 128 })
        {
            string t = "FixedString" + size;
            code.AppendLine($"public static class Valid{size} {{ public sealed class Holder {{ public readonly {t} Field; public {t} Property => default; }}");
            code.AppendLine($"public static Span<byte> Mutable(ref {t} value) => {t}.AsSpan(ref value);");
            code.AppendLine($"public static Span<byte> Raw(ref {t} value) => {t}.AsRawSpan(ref value);");
            code.AppendLine($"public static ReadOnlySpan<byte> ReadOnly(in {t} value) => {t}.AsReadOnlySpan(in value);");
            code.AppendLine($"public static ReadOnlySpan<byte> ReadOnlyField(Holder holder) => {t}.AsReadOnlySpan(in holder.Field);");
            code.AppendLine("public static void CopyProperty(Holder holder, Span<byte> destination) => holder.Property.CopyTo(destination); }");
        }
        return code.ToString();
    }

    private static (string source, List<string> markers) InvalidConsumers()
    {
        var code = new StringBuilder("using System; using GapSonar.Core.Shared.Infrastructure.Serialization;\n");
        var markers = new List<string>();
        foreach (int size in new[] { 8, 16, 32, 64, 128 })
        {
            string t = "FixedString" + size;
            code.AppendLine($"public static class Invalid{size} {{ public sealed class Holder {{ public readonly {t} Field; public {t} Property => default; }}");
            string[] methods = [
                $"public static ReadOnlySpan<byte> EscapeCopy({t} value) => {t}.AsReadOnlySpan(in value);",
                $"public static Span<byte> EscapeMutableCopy({t} value) => {t}.AsSpan(ref value);",
                $"public static Span<byte> MutableIn(in {t} value) => {t}.AsSpan(ref value);",
                $"public static Span<byte> MutableReadonlyField(Holder holder) => {t}.AsSpan(ref holder.Field);",
                $"public static ReadOnlySpan<byte> EscapeProperty(Holder holder) => {t}.AsReadOnlySpan(holder.Property);",
                $"public static Span<byte> MutableProperty(Holder holder) => {t}.AsSpan(ref holder.Property);",
                $"public static ReadOnlySpan<byte> EscapeLocal() {{ {t} value = default; return {t}.AsReadOnlySpan(in value); }}",
                $"public static Span<byte> MutableTemporary() => {t}.AsSpan(ref new {t}());"
            ];
            for (int i = 0; i < methods.Length; i++)
            {
                string marker = t + "_Rejected" + i + ".cs";
                markers.Add(marker);
                code.AppendLine("#line 1 \"" + marker + "\"");
                code.AppendLine(methods[i]);
                code.AppendLine("#line default");
            }
            code.AppendLine("}");
        }
        return (code.ToString(), markers);
    }

    private static (int exitCode, string output) Build(string project, bool restore)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            WorkingDirectory = Path.GetDirectoryName(project)!, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (string argument in new[] { "build", project, "--nologo", "--verbosity", "quiet", "-p:UseSharedCompilation=false" }) start.ArgumentList.Add(argument);
        if (!restore) start.ArgumentList.Add("--no-restore");
        using var process = Process.Start(start)!;
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(60_000)) { process.Kill(entireProcessTree: true); throw new TimeoutException("Consumer compilation exceeded 60 seconds."); }
        return (process.ExitCode, stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult());
    }
}
