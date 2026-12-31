# The standard

DRIT.Xps follows the XML Paper Specification and its successor, **OpenXPS (ECMA-388)**.

- ECMA-388, *Open XML Paper Specification*: <https://ecma-international.org/publications-and-standards/standards/ecma-388/>
- The Open Packaging Conventions (the package format both are built on) are ECMA-376, part 2.

This repository does not contain a copy of the specification: the draft the library was developed against is marked "© Ecma International, all
rights reserved". Download it from Ecma. A copy named `XPS-Standard.pdf` is ignored by git wherever it sits, so a local one never gets committed.

`xps-graphics-xsd-map.md` maps the types of the graphics schema to the types of `DRIT.Xps.Model.Graphics`.

## How conformance is checked

The Windows SDK ships `isxps.exe`, a validator for XPS and OpenXPS packages (the package rules and every XML part against the schemas). The
conformance gate of the unit suite (`ConformanceGateTests`) and the probes in `tools/probes` run it: a package that is read and written again
must not have a problem that the package it came from did not have. Two notes about the tool are in `tools/probes/README.md`: it needs a
path with forward slashes, and it reports a part type declared only by an `Override` for `.fdoc` and `.fdseq` as missing, which
`System.IO.Packaging` accepts (the library writes `Default` elements for them, which satisfies both).
