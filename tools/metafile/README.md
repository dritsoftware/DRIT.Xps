# Metafile conversion tools

Measure EMF, EMF+ and WMF handling against independent oracles, and stop it from getting worse. Windows only for the oracles; Python 3 with `numpy`, `pillow`
(and `olefile` for the corpus, `pywin32` for PowerPoint).

| File | What it is |
|---|---|
| `collect.py` | builds the corpus `test/corpus-metafile/` (ignored by Git: generated, never committed): every distinct metafile in the given folders and archives, including the media of OOXML/ODF packages and the blips of `.ppt` files (a WMF blip gets the placeable header PowerPoint derives from the blip), at most N per record-set signature and group |
| `metafile_records.py`, `scan.py` | an independent reader of the record types (no DRIT code); `scan.py FOLDER` counts distinct files and signatures |
| `ledger_status.py` | fills the `status`, `diagnostic` and `note` columns of the ledger from a rule table (what the players do with each record); run it after `ledger.py`, then `ledger.py --check` |
| `ledger.py` | generates `tools/metafile/metafile-record-ledger.tsv`: every record of [MS-EMF], [MS-EMFPLUS] and [MS-WMF] with what the reader and the `DRIT.Drawing` player do with it (the Presentation draws the scene of that player, so it has no cases of its own), and how many corpus files hold it. `--check` fails when a record of the corpus has no `status` |
| `MetafileProbe/`, `render-corpus.ps1`, `compare_render.py` | plays every corpus file with GDI+ (the oracle) and with `DRIT.Drawing`, compares the pixels, and checks the ratchet `baseline/render-baseline.tsv` (`-Update` accepts the numbers) |
| `xps-corpus.ps1`, `compare_xps.py`, `isxps-corpus.ps1` | phase 2: converts every corpus file with `XpsMetafileImporter` (`MetafileProbe xps`), renders the page with `XpsRenderer`, compares it with what `DRIT.Drawing` draws of the same metafile and checks the ratchet `baseline/xps-baseline.tsv` (`-Update` accepts the numbers; `-Isxps` also judges every package with isXPS.exe of the Windows SDK). A file is `complete` when the diagnostics name no text, image or brush that was left out; the others are `partial` until the phases for them are done |
| `roundtrip-corpus.ps1`, `compare_roundtrip.py` | phase 6, the way back: converts every corpus file to XPS and writes the page as an EMF and as a WMF (`MetafileProbe roundtrip`), draws the original and both results with `DRIT.Drawing` at the same size and compares them, with the ratchet `baseline/roundtrip-baseline.tsv` (`-Update` accepts the numbers). The difference is what the two conversions add together. Environment variables for experiments: `ROUNDTRIP_TEXT=1` (`TextAsText`), `ROUNDTRIP_EMFPLUS=1` (`EmfPlus`) |
| `MetafileProbe play`, `MetafileProbe emfplus` | `play FILE PREFIX WIDTH` draws one metafile with GDI+ (the oracle) and with `DRIT.Drawing`; `emfplus FOLDER` writes small scenes as classic and as EMF+ EMF and plays each with both players (how the EMF+ defects of the writer were found) |
| `xps-writer-oracle.ps1` | prints metafiles to "Microsoft XPS Document Writer": the XPS that Windows makes of a metafile (verified unattended on 2026-12-23) |
| `xps-writer-synthetic.ps1`, `xps_writer_strokes.py` | the same for the synthetic pen-width files; the effective stroke widths of the result |
| `powerpoint/` | the PowerPoint oracle: `synth_wmf.py`, `synth_emf.py` write synthetic metafiles with `meta.json`; `powerpoint_export.py OUT.xps [wmf|emf]` inserts each in a slide through COM and saves XPS; `xps_strokes.py OUT.xps` reads the effective stroke widths (canvas transforms applied). It refuses to run while PowerPoint is open and closes only the PowerPoint it started |

## Build the corpus and run

```
python tools/metafile/collect.py --out test/corpus-metafile --max-per-signature 3 ^
  --group "poi=<Apache POI>/test-data" --group "zint=<zint>/backend/tests/data/emf" --group "excel=<Test Files>/DRIT.Spreadsheet/drawing_import_xml_12_emf/Interop" ...
python tools/metafile/ledger.py --repo <folder with the DRIT.* repositories> --corpus test/corpus-metafile --ledger tools/metafile/metafile-record-ledger.tsv
pwsh tools/metafile/render-corpus.ps1            # check against the baseline; -Update to accept
```

The groups used for the first baseline (2026-12-23) are in `baseline/corpus-groups.txt`.
