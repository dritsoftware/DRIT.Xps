# Reading files you do not trust

XML read from a package is untrusted and is limited:

- a document type declaration (DTD) is refused with `InvalidDataException`, and nothing external is resolved;
- element nesting deeper than 256 levels is refused;
- sizes are counted on the bytes actually inflated, not on what the archive claims;
- malformed abbreviated geometry is reported as an issue and skipped; it cannot hang the parser.

## Limits

| `XpsReadOptions` property | Default | Limits |
|---|---|---|
| `MaxPartCount` | 10,000 | The number of parts. |
| `MaxPartBytes` | 128 MB | The inflated size of one part. |
| `MaxUncompressedPackageBytes` | 256 MB | The inflated size of all parts together. |
| `ThrowOnInvalidStructure` | off | When on, the problems that otherwise become `XpsPackage.Issues` throw `InvalidDataException`. |
| `ValidateRelationships` | on | A relationship to a missing part becomes an issue. |

A package that cannot be read at all (no start part, a start part that is not a fixed document sequence, a damaged archive) throws `InvalidDataException`.

## Streams

`XpsPackageReader.Read(Stream)` never closes the stream it is given. `Read(string path)` opens the file read-only and releases it. A stream that cannot seek is copied into memory first.

## Rendering untrusted pages

The renderer has limits of its own: `XpsImageSaveOptions.MaxPixels` refuses an image that is too large before any memory is allocated, and a page that has more layers than the limits allow is drawn with approximated opacity and reported as `OpacityApproximated`. Images inside a package are decoded by DRIT.Drawing within its decoding limits; an image over the limits is reported as `ImageUnavailable`.

The security policy, including how to report a vulnerability, is in `SECURITY.md` in the repository.
