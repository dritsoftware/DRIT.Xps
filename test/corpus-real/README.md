# Files from other producers

`test/corpus` holds small packages that the library's authors made. This folder holds files that other software wrote, so that the conformance gate
(`ConformanceGateTests`) judges the round trip of a package the library did not shape itself. Only files that may be redistributed belong here.

| File | Producer | Licence |
|---|---|---|
| `apache-poi/testPPT.xps` | Apache POI, `test-data/slideshow/testPPT.xps` (<https://github.com/apache/poi>) | Apache License 2.0: `apache-poi/LICENSE.txt`, `apache-poi/NOTICE.txt` |

Files of other producers that were used for the review (a commercial converter, Excel's XPS printer, a Windows 8 OpenXPS print) are not here: they are not ours to
redistribute. See `tools/probes/README.md` for how to run the probes on them.
