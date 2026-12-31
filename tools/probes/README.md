# DRIT.Xps review probes

Probes that run scenarios through the public API (conformance, round trips, rendering). Everything here is reproducible on a Windows machine with the .NET 8 SDK; the conformance oracle needs the Windows SDK (`isxps.exe`).

| Path | What it is |
|---|---|
| `Probe/` | net8.0 console that references `DRIT.Xps.csproj`. `Probe scn <name> [args]` runs one scenario (list below). `Isxps.cs` runs the Windows SDK validator (`isXPS.exe` v2.0, `-t=XPS` or `-t=OXPS`) and keeps the failure lines together with the detail lines that follow them. |
| `ProbeNet48/` | net48 console that references the netstandard2.0 build of the library. It only runs the decompression-bomb probe: a .NET Framework application loads this asset, and `System.IO.Compression` there does not stop an entry at the size its central directory declares. `ProbeNet48.exe 200` (central directory lies), `ProbeNet48.exe 300 honest`. |

Build and run:

```
dotnet build Probe/Probe.csproj -c Release
dotnet Probe/bin/Release/net8.0/Probe.dll scn <name> [args]
```

## Scenarios

| Scenario | What it shows | Finding |
|---|---|---|
| `corpus <dir> <outDir>` | for every `.xps`/`.oxps` in `<dir>`: isXPS on the source, `XpsPackageReader.Read`, `XpsPackageWriter.Write`, isXPS on the output, the problems the output has that the source did not; writes `corpus.tsv` | X-01..X-06 |
| `reread <dir>` | reads every output of `corpus` again with the library | X-01 |
| `render <outDir> <width> <file-or-dir>...` | one PNG per page of every `.xps`/`.oxps` through the public renderer (`XpsRenderer`) and `manifest.tsv` (with what the renderer reported it did not draw); `tools/rendering/compare.py` reads both | rendering plan |
| `mapcorpus <dir> <outDir>` | every page through the DTO reader (package-aware: remote dictionaries are loaded), the mapper and the graphics writer; the rewritten page is put back and judged by isXPS | X-19, X-20 |
| `generated [outDir]` | a package built from nothing but the model, judged by isXPS | X-26 |
| `isxps <file>` | isXPS verdict and failure details of one file | |
| `unknownparts <file> <outDir>` | the unknown parts, entries and `[Content_Types].xml` of one round trip | X-02, X-03 |
| `bomb`, `bomb-lying [MB]`, `bomb-many` | size guards: honest 300 MB entry, central directory that claims 1,000 bytes, 9,990 parts | X-07 |
| `dtd`, `laughs` | DOCTYPE with internal entities in the sequence and in a page; entity expansion bomb | X-08 |
| `disposed`, `nonseekable`, `openfile` | stream ownership, non-seekable input, `ZipPackage.Open(path)` | X-09 |
| `folders` | an archive with folder entries, written back | X-10 |
| `determinism` | two writes 2.1 s apart | X-11 |
| `writer-edge` | no documents, two documents with one `PartUri`, unusual page part names, page width edits | X-12 |
| `uri` | `ResolvePartUri` / `GetRelativeUri` against the standard's rules | X-13 |
| `rels` | duplicate relationship id, non-`rId` id, id counter, no save on `ZipPackage` | X-14 |
| `readopts` | `ValidateRelationships` / `ThrowOnInvalidStructure` | X-16 |
| `geom <data>` | abbreviated path data through the mapper (use `timeout`: incomplete data hangs) | X-17 |
| `deep <n>` | n nested canvases (4,000 kills the process) | X-18 |
| `graphics` | writer output for an image brush, a gradient, `IsFilled=false`, judged by isXPS | X-19, X-22 |
| `resources` | the standard's resource dictionary shape, the writer's own dictionary read back, relative `m` | X-20, X-24 |
| `glyphlang` | `Glyphs` with a language, `{}` escape | X-21, X-23 |
| `parsers` | colour, point and path-data parsers on edge input | X-24 |
| `utf16` | a UTF-16 page, round trip | X-05 |
| `api` | public surface counts, XML documentation file, assembly attributes | X-27, X-30 |

## The corpus

The scenarios take a folder of XPS and OpenXPS files. The maintainers ran them on files from other producers (Excel's XPS printer, Apache POI's `testPPT.xps`, converters); those are third-party samples and are not committed. The committed files are in `test/corpus` and `test/corpus-real`.

## Two oracle notes

* isXPS v2.0 reports a part whose content type is declared only by an `Override` (`.fdoc`, `.fdseq`) as having none. `System.IO.Packaging` resolves it, and Microsoft's own writer uses `Default` elements. `Isxps.cs` leaves that one message out; X-03 recommends `Default` elements anyway.
* isXPS needs a path with forward slashes (`C:/dir/file.xps`); a backslash path is reported as "no files processed".
