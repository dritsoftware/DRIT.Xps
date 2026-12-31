# Contributing to DRIT.Xps

Thank you for your interest in contributing to DRIT.Xps. This document covers the basics.

## Development model

DRIT.Xps is developed internally. The public GitHub repository receives filtered source releases. Contributions by pull request are welcome and are reviewed for inclusion in a later update.

## How to contribute

### Reporting bugs

1. Check the existing issues to avoid duplicates.
2. Open a new issue with a clear title and description.
3. Include what you did, what you expected and what happened. For a file that is read or written wrongly, attach the smallest XPS or OpenXPS package that shows it, or the part of it (the XML of the page) that matters. Do not attach files that are not yours to share.
4. A vulnerability is **not** reported in an issue: follow [SECURITY.md](SECURITY.md).

### Suggesting features

1. Open an issue with the `enhancement` label.
2. Describe the use case and the API you have in mind.
3. Name the part of the standard (ECMA-388 / OpenXPS, or the working draft) that the feature follows.

### Submitting pull requests

1. Fork the repository and create a branch from `main`.
2. Keep the change focused: one feature or fix per pull request.
3. Follow the existing code style (below).
4. Add or update tests in `test/` for what you change. A fix for a file that was read or written wrongly comes with a test that builds the package in code or uses a small file under `test/corpus`.
5. Make sure the build and the tests pass:
   ```bash
   dotnet build DRIT.Xps.sln -c Release
   dotnet test test/DRIT.Xps.UnitTests/DRIT.Xps.UnitTests.csproj
   dotnet test test/DRIT.Xps.Rendering.UnitTests/DRIT.Xps.Rendering.UnitTests.csproj
   ```
6. Write a clear commit message following [Conventional Commits](https://www.conventionalcommits.org/), for example `fix: keep the relationships of a page that has no resources` or `docs: explain the read limits`.

## The build

- Warnings are errors. That includes an undocumented public member (`CS1591`) and a known vulnerability in a dependency (NuGet audit).
- **The public API is a contract.** `DRIT.Xps/PublicAPI.Unshipped.txt` lists every public type and member. A public member that is not listed fails the build (`RS0016`), and so does a listed member that is gone (`RS0017`). Add the line when you add the member, and say in the pull request why the surface grows. `ApiContractTests` keeps the shape of the API.
- The conformance tests (`ConformanceGateTests`) judge written packages with the Windows SDK's `isxps.exe`. On a machine without the SDK they are inconclusive, not failed.

## Code style

- C# with `LangVersion` set to `latest`, nullable reference types on.
- XML documentation comments on all public types and members.
- Four spaces, no tabs; braces on new lines (Allman style).
- The reader and the writer do not depend on `DRIT.Drawing`; only `DRIT.Xps.Rendering` does (an architecture test checks this).
- Input from a package is untrusted: new code that reads it needs a limit (size, depth or count) and a test with a hostile input.

## Project structure

| Directory | Purpose |
|---|---|
| `DRIT.Xps/` | The library: model, reader and writer, validation, rendering. |
| `test/DRIT.Xps.UnitTests/` | Unit tests of the package model, the reader and the writer, the conformance gate and the hostile-input tests. |
| `test/DRIT.Xps.Rendering.UnitTests/` | Tests of the renderer. |
| `test/DRIT.Xps.NetStandardCompileContract/`, `test/DRIT.Xps.NetStandardRuntimeContract/` | Check that the `netstandard2.0` build compiles and runs where it is meant to. |
| `test/corpus/`, `test/corpus-real/` | Small packages used by the tests. |
| `tools/` | Probes (`tools/probes`), the comparison of the rendering with independent renderers and its baseline (`tools/rendering`), and the metafile tools (`tools/metafile`). |
| `docfx_project/` | The documentation site: articles, examples (every code block is compiled and run by the docs pipeline) and the API reference generated from the XML comments. |

## License

By contributing, you agree that your contributions will be licensed under the [MIT License](LICENSE).
