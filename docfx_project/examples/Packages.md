# Packages

## Load, inspect and save

```csharp
using DRIT.Xps.Model;

var package = XpsPackage.Load("in.xps");                 // or Load(stream); OpenXPS (.oxps) is read the same way
Console.WriteLine($"{package.Format}: {package.Documents.Count} document(s)");

foreach (var page in package.Documents[0].Pages)
{
    Console.WriteLine($"{page.Width} x {page.Height} ({page.Language})");
}

package.Save("copy.xps");                                // the parts and relationships it was read with, the unchanged pages byte for byte
```

## Remove a page

```csharp
using DRIT.Xps.Model;

var package = XpsPackage.Load("in.xps");
package.Documents[0].Pages.RemoveAt(0);                  // the document and sequence references are brought in line when it is saved
package.Save("without-first-page.xps");
```

## Read the problems that did not stop the load

```csharp
using DRIT.Xps.Model;

var package = XpsPackage.Load("in.xps");
foreach (var issue in package.Issues)
{
    Console.WriteLine(issue);                            // the problem and the part it belongs to
}
```

## Read a file you do not trust

```csharp
using DRIT.Xps.Model;
using DRIT.Xps.Options;

var options = new XpsReadOptions
{
    MaxPartCount = 2_000,
    MaxPartBytes = 32L * 1024 * 1024,
    MaxUncompressedPackageBytes = 128L * 1024 * 1024,
};

try
{
    using var stream = File.OpenRead("in.xps");          // the stream is not closed by the reader
    var package = XpsPackage.Load(stream, options);
    Console.WriteLine(package.Documents.Count);
}
catch (InvalidDataException ex)
{
    Console.WriteLine("Not a usable package, or over a limit: " + ex.Message);
}
```

## Write a signed package

A signature cannot survive a rewrite, so a signed package is refused unless you accept that the signature is dropped:

```csharp
using DRIT.Xps.Model;
using DRIT.Xps.Options;

var package = XpsPackage.Load("signed.xps");
package.Save("unsigned.xps", new XpsWriteOptions { AllowSignedPackageRewrite = true });
```
