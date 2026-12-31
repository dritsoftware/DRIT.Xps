using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using DRIT.Xps.Options;
using DRIT.Xps.Serialization;

namespace DRIT.Xps.UnitTests;

[TestClass]
public sealed class PerformanceBaselineTests
{
    [TestMethod]
    public void CorpusReadWrite_CompletesWithinBaselineThreshold()
    {
        var corpusRoot = FindCorpusRoot();
        var xpsFiles = Directory.GetFiles(corpusRoot, "*.xps", SearchOption.AllDirectories);
        var reader = new XpsPackageReader();
        var writer = new XpsPackageWriter();

        var stopwatch = Stopwatch.StartNew();
        foreach (var sample in xpsFiles)
        {
            using var input = File.OpenRead(sample);
            var model = reader.Read(input, new XpsReadOptions());
            using var output = new MemoryStream();
            writer.Write(model, output, new XpsWriteOptions());
        }

        stopwatch.Stop();
        Assert.IsTrue(stopwatch.ElapsedMilliseconds < 15000, "Corpus read/write baseline exceeded 15 seconds.");
    }

    [TestMethod]
    public void CorpusReadWrite_StaysWithinMemoryBaseline()
    {
        var corpusRoot = FindCorpusRoot();
        var xpsFiles = Directory.GetFiles(corpusRoot, "*.xps", SearchOption.AllDirectories);
        var reader = new XpsPackageReader();
        var writer = new XpsPackageWriter();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var before = GC.GetTotalMemory(forceFullCollection: true);

        foreach (var sample in xpsFiles)
        {
            using var input = File.OpenRead(sample);
            var model = reader.Read(input, new XpsReadOptions());
            using var output = new MemoryStream();
            writer.Write(model, output, new XpsWriteOptions());
        }

        var after = GC.GetTotalMemory(forceFullCollection: true);
        var delta = after - before;

        Assert.IsTrue(delta < 128L * 1024L * 1024L, "Memory growth baseline exceeded 128 MB.");
    }

    private static string FindCorpusRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            var candidate = Path.Combine(current.FullName, "test", "corpus");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate test corpus directory.");
    }
}