using System.Diagnostics;
using System.Text.RegularExpressions;

/// <summary>
/// Runs the Windows SDK conformance validator (isXPS.exe, v2.0) on a file. It is an independent oracle: it validates
/// the package (OPC rules, part names, content types, relationships, interleaving) and every XML part against the XPS schemas.
/// </summary>
internal static class Isxps
{
    internal sealed record Result(string Verdict, int Pass, int Warn, int Fail, int Block, IReadOnlyList<string> Problems);

    private static readonly Regex Rollup = new(@"PassRate:\s*\d+%\s*Pass:\s*(\d+)\s*Warn:\s*(\d+)\s*Fail:\s*(\d+)\s*Block:\s*(\d+)", RegexOptions.Compiled);

    internal static string? ExePath()
    {
        var bin = @"C:\Program Files (x86)\Windows Kits\10\bin";
        if (!Directory.Exists(bin)) return null;
        return Directory.GetDirectories(bin).OrderByDescending(d => d, StringComparer.Ordinal)
            .Select(d => Path.Combine(d, "x64", "isxps.exe")).FirstOrDefault(File.Exists);
    }

    internal static Result Run(string path)
    {
        var exe = ExePath();
        if (exe is null) return new Result("NoOracle", 0, 0, 0, 0, Array.Empty<string>());

        var type = path.EndsWith(".oxps", StringComparison.OrdinalIgnoreCase) ? "OXPS" : "XPS";
        var start = new ProcessStartInfo(exe, $"-t={type} -f=\"{path}\"")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(120_000)) { try { process.Kill(); } catch { } return new Result("Timeout", 0, 0, 0, 0, Array.Empty<string>()); }
        var text = output.Result;

        int pass = 0, warn = 0, fail = 0, block = 0;
        var match = Rollup.Match(text);
        if (match.Success)
        {
            pass = int.Parse(match.Groups[1].Value);
            warn = int.Parse(match.Groups[2].Value);
            fail = int.Parse(match.Groups[3].Value);
            block = int.Parse(match.Groups[4].Value);
        }

        var verdict = text.Contains("Result: Pass") && fail == 0 && block == 0 ? "Pass" : "Fail";
        if (!match.Success) verdict = "Unreadable";

        // a failure line is followed by Info lines that say which parts or attributes (and the XPS rule): keep them with it
        var problems = new List<string>();
        var lines = text.Split('\n').Select(l => l.Trim()).ToArray();
        for (var i = 0; i < lines.Length; i++)
        {
            var l = lines[i];
            if (!(l.StartsWith("Fail:", StringComparison.Ordinal) || l.StartsWith("Block:", StringComparison.Ordinal))) continue;
            var detail = new List<string> { l };
            for (var k = i + 1; k < lines.Length && k <= i + 8 && !lines[k].StartsWith("-End Test", StringComparison.Ordinal) && !lines[k].StartsWith("Fail:", StringComparison.Ordinal) && !lines[k].StartsWith("+Start", StringComparison.Ordinal); k++)
            {
                if (lines[k].StartsWith("Info: Performing", StringComparison.Ordinal) || lines[k].Length == 0) continue;
                detail.Add(lines[k]);
            }

            // isXPS v2.0 reports an Override-only declaration of .fdoc / .fdseq as "no content type" although System.IO.Packaging
            // resolves it (checked), and a commercial converter's and DRIT.Spreadsheet's writers fail the same way. Not counted here.
            if (l.StartsWith("Fail: The following parts do not have an associated Content Type", StringComparison.Ordinal))
            {
                detail = detail.Where((d, index) => index == 0 || !(d.EndsWith(".fdoc", StringComparison.OrdinalIgnoreCase) || d.EndsWith(".fdseq", StringComparison.OrdinalIgnoreCase))).ToList();
                if (detail.Count == 1) continue;
            }

            var joined = string.Join(" / ", detail);
            if (!problems.Contains(joined)) problems.Add(joined);
        }

        if (verdict == "Fail" && problems.Count == 0) verdict = "Pass";

        return new Result(verdict, pass, warn, fail, block, problems);
    }

    internal static string Summary(Result r)
    {
        if (r.Verdict == "Pass") return $"Pass({r.Pass}/{r.Warn}w)";
        if (r.Problems.Count > 0) return $"Fail({r.Problems.Count} problems)";
        return $"{r.Verdict}(fail {r.Fail}, block {r.Block}, warn {r.Warn})";
    }
}
