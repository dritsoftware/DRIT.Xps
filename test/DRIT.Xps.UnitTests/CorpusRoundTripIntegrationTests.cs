using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using DRIT.Xps.Options;
using DRIT.Xps.Serialization;

namespace DRIT.Xps.UnitTests;

[TestClass]
public sealed class CorpusRoundTripIntegrationTests
{
    [TestMethod]
    public void CorpusSamples_RoundTripWithExpectedMetadata()
    {
        var corpusRoot = FindCorpusRoot();
        var xpsFiles = Directory.GetFiles(corpusRoot, "*.xps", SearchOption.AllDirectories);

        Assert.AreEqual(14, xpsFiles.Length); // five hand-made samples and nine pages of the rendering corpus (paths, text, images, gradients, compositing)

        var reader = new XpsPackageReader();
        var writer = new XpsPackageWriter();

        foreach (var xpsPath in xpsFiles)
        {
            var snapshotPath = Path.ChangeExtension(xpsPath, ".snapshot.json");
            Assert.IsTrue(File.Exists(snapshotPath), "Missing snapshot for sample: " + xpsPath);

            var snapshot = JsonDocument.Parse(File.ReadAllText(snapshotPath)).RootElement;
            using var source = File.OpenRead(xpsPath);
            var model = reader.Read(source, new XpsReadOptions());

            var expectedDocuments = snapshot.GetProperty("documents").GetInt32();
            var expectedPages = snapshot.GetProperty("pages").GetInt32();
            var actualPages = model.Documents.Sum(d => d.Pages.Count);

            Assert.AreEqual(expectedDocuments, model.Documents.Count, "Document count mismatch for " + xpsPath);
            Assert.AreEqual(expectedPages, actualPages, "Page count mismatch for " + xpsPath);

            if (snapshot.TryGetProperty("unknownParts", out var expectedUnknownParts))
            {
                Assert.AreEqual(expectedUnknownParts.GetInt32(), model.UnknownParts.Count, "Unknown part count mismatch for " + xpsPath);
            }

            if (snapshot.TryGetProperty("expectedDiagnosticsContains", out var diagnosticsArray))
            {
                foreach (var expected in diagnosticsArray.EnumerateArray().Select(x => x.GetString()).Where(x => !string.IsNullOrWhiteSpace(x)))
                {
                    Assert.IsTrue(model.Diagnostics.Any(d => d.Contains(expected!, StringComparison.Ordinal)), "Expected diagnostic missing: " + expected);
                }
            }

            using var output = new MemoryStream();
            writer.Write(model, output, new XpsWriteOptions { DeterministicOutput = true, PreserveUnknownParts = true });
            output.Position = 0;
            var roundTripped = reader.Read(output, new XpsReadOptions());

            Assert.AreEqual(model.Documents.Count, roundTripped.Documents.Count, "Round-trip doc count mismatch for " + xpsPath);
            Assert.AreEqual(actualPages, roundTripped.Documents.Sum(d => d.Pages.Count), "Round-trip page count mismatch for " + xpsPath);
        }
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