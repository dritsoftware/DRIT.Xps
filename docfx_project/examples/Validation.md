# Validation

## Check a package against the standard

```csharp
using DRIT.Xps.Model;
using DRIT.Xps.Validation;

var package = XpsPackage.Load("in.xps");
ValidationResult result = new XpsValidator().Validate(package);

Console.WriteLine(result.IsValid ? "valid" : "not valid");
foreach (var issue in result.Issues)
{
    Console.WriteLine($"{issue.Severity} {issue.Code}: {issue.Message}");
}
```

`XpsValidator` checks the model. The Windows SDK's `isxps.exe` checks the package as it is written, with the schemas; the test suite of DRIT.Xps runs it over a corpus of packages (see [The standard and conformance](../handbook/STANDARD.md)).
