# Packages, documents and pages

An XPS or OpenXPS file is a ZIP package in the Open Packaging Conventions format. It holds a *fixed document sequence*, which lists *fixed documents*, which list *fixed pages*. Each page is an XML part; fonts, images and resource dictionaries are further parts that the pages refer to.

## The model

`XpsPackage` is the root of the model:

- `Documents` is the list of documents; each `XpsFixedDocument` has `Pages`.
- `XpsFixedPage` has `Width`, `Height`, `Language` and `RawXml`, the page's XML.
- `Format` says whether the package is XPS (namespace `http://schemas.microsoft.com/xps/2005/06`) or OpenXPS (`http://schemas.openxps.org/oxps/v1.0`, `.oxps`). Both are read the same way.
- `UnknownParts`, `PartContentTypes` and `PartRelationships` hold what the library does not interpret (fonts, images, PrintTickets, vendor parts).
- `Issues` lists problems that did not stop the read, with the part they belong to: a missing page, a page that is not well-formed, a relationship to a part that is not there, an invalid part name.

`XpsPackage` is not `System.Windows.Xps.Packaging.XpsDocument`, so a WPF project can use both.

`XpsPackage.Load` and `XpsPackage.Save` take a path or a stream, and optionally `XpsReadOptions` or `XpsWriteOptions`. `XpsPackageReader` and `XpsPackageWriter` are what they call.

## What a write keeps

The writer writes the package from the model:

- the start part under the name it had, and one start relationship that points to it;
- every part with the content type and the relationships it was read with (`[Content_Types].xml` declares each XPS part type as a `Default`, and an `Override` for a part whose type differs from its extension's);
- the XML of the sequence and of the documents, with the page and document references brought in line with the model; the attributes and children of a `PageContent`, such as its size and link targets, stay with it;
- a page that was not changed, byte for byte, with its encoding. A changed `Width`, `Height` or `Language` is applied to the page's XML; a changed `RawXml` is written as UTF-8;
- a fixed entry time, `[Content_Types].xml` and `_rels/.rels` first, then the parts by name: **two writes of the same model give the same bytes.**

Part names that are not valid OPC part names, and two parts with the same name, make `Save` throw `InvalidDataException`.

## Signed packages

A digital signature cannot survive a rewrite. A signed package is refused for rewriting unless `XpsWriteOptions.AllowSignedPackageRewrite` is set; the signature origin and the signature parts are then not written. Signatures are not verified.

## What a producer left out

The library carries the relationships it finds and does not add missing ones. A package whose producer left out the required-resource relationships of its pages is written back as it was.

## Not read

OpenXPS pages in the [graphics layer](graphics-layer.md): the pages are carried and written back, but the typed model reads the 2005 namespace only.

See the [package examples](../examples/Packages.md).
