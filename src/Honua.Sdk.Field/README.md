# Honua.Sdk.Field

> Requires .NET 11 (`net11.0`) — all Honua .NET SDK packages target `net11.0` only to match the pinned toolchain in `global.json`.

Contracts and pure-.NET helpers for field-data-capture apps built on the Honua
SDK: form definitions and sections, field types and validation rules, calculated
expressions, duplicate detection, and a record-state-machine workflow.
`WorkTaskClient` reads assigned tasks and submits worker commands on servers
that expose the work-task API. Submit independent captured `FieldRecord`s
through the SDK's feature-edit clients.

Part of the [Honua .NET SDK](https://github.com/honua-io/honua-sdk-dotnet) — see the
repo README for the full package catalog, browser/WASM support, authentication, and
release policy.

## Install

Stable releases are on [nuget.org](https://www.nuget.org/packages/Honua.Sdk.Field/) and install anonymously. An unversioned add resolves to the newest stable release (the current SDK version is in the [repo README](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/README.md#status)). Prereleases stay on the authenticated GitHub Packages feed; see [INSTALL.md](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/INSTALL.md).

```bash
dotnet add package Honua.Sdk.Field
```

## Quick usage

```csharp
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

var form = new FormDefinition
{
    FormId = "inspection",
    Name = "Pole inspection",
    Sections =
    [
        new FormSection
        {
            SectionId = "main",
            Label = "Asset",
            Fields =
            [
                new FormField
                {
                    FieldId = "asset_id",
                    Label = "Asset ID",
                    Type = FormFieldType.Text,
                    Required = true,
                },
                new FormField
                {
                    FieldId = "height_m",
                    Label = "Height (m)",
                    Type = FormFieldType.Numeric,
                    Validation = new FieldValidationRule { MinNumericValue = 0 },
                },
            ],
        },
    ],
};

var record = new FieldRecord
{
    RecordId = Guid.NewGuid().ToString(),
    FormId = form.FormId,
    Values = { ["asset_id"] = "P-1024", ["height_m"] = 12.5 },
};

var result = FormValidator.Validate(form, record);
if (result.IsValid)
{
    RecordWorkflow.Transition(record, RecordStatus.Submitted);
}
```

## Unanswered fields and visibility

A missing field, null and empty text are the same: no answer. In an expression each of them equals `''`, and a
visibility rule treats each of them as empty. Visibility rules of a published form package can use `equals`,
`notEquals`, `gt`, `gte`, `lt`, `lte`, `in`, `isEmpty`, `isNotEmpty` and `contains`. A package with another operator
throws `FormPackageException`. A calculated field is applied after the calculated fields that it reads.

## Local project packages

`Honua.Sdk.Field.Projects.FieldProjectPackage` is the portable no-cloud
handoff model for field project packages. It groups SDK source descriptors,
forms, source/form bindings, offline artifact references, media policy, record
lifecycle policy, and local task packets so mobile or desktop runtimes can
import a project from local files without cloud discovery or a hosted designer.

```csharp
using Honua.Sdk.Field.Projects;

var package = FieldProjectPackage.ParseJson(File.ReadAllText("field-project.json"));
var validation = package.Validate();

if (!validation.IsValid)
{
    foreach (var issue in validation.Issues)
    {
        Console.WriteLine($"{issue.Path}: {issue.Message}");
    }
}
```

## Record exports

A form field can have the name of a column the record already has, such as
`status`. The record keeps the name, the field is exported as `status_answer`
(`status1` in a shapefile), and a warning says so. In `ToMappedCsv` such a name selects the form field; set
`IsRecordColumn` on the `ExportColumn` to select the record's own column. When two
mapped columns have one header, the first keeps it.

Every export returns the content and a list of warnings. A warning names the
record and field when the format cannot hold an answer unchanged, for example
text over 254 bytes in a Shapefile.

```csharp
using Honua.Sdk.Field.Export;

var export = RecordExporter.ToCsv(form, records);
File.WriteAllText("records.csv", export.Content);
foreach (var table in export.ChildTables)
{
    File.WriteAllText($"{table.SectionId}.csv", table.Content);
}

foreach (var warning in export.Warnings)
{
    Console.WriteLine($"{warning.RecordId} {warning.FieldId}: {warning.Message}");
}
```

| Format | Rows of a repeatable section |
| --- | --- |
| CSV and mapped CSV | One child table per section, keyed by `record_id` |
| Excel | One sheet per section, keyed by `record_id` |
| Shapefile | One `.dbf` table per section, keyed by `record_id` |
| GeoJSON | A nested array named after the section |
| KML | `Data` entries named `section[row].field` |

Shapefile text is UTF-8. The `.cpg` file next to each table states the encoding, and the `.prj` file next to the shapes
states their coordinate system, WGS 84.

## XLSForm workbooks

`Honua.Sdk.Field.Forms.Authoring` reads and writes `.xlsx` files and converts
between worksheet rows and `FormDefinition`. Conversion returns a complete
value only when there are no diagnostics. Each diagnostic identifies a sheet,
one-based row and column so an author can correct the workbook.

```csharp
using Honua.Sdk.Field.Forms.Authoring;

using var input = File.OpenRead("inspection.xlsx");
var workbook = XlsFormWorkbookIO.Read(input);
if (workbook.Value is null)
{
    throw new InvalidDataException(workbook.Diagnostics[0].Message);
}

var imported = XlsFormConverter.Import(workbook.Value);
if (imported.Value is null)
{
    foreach (var issue in imported.Diagnostics)
    {
        Console.WriteLine($"{issue.Sheet}:{issue.RowNumber}:{issue.Column}: {issue.Message}");
    }
}
else
{
    var exported = XlsFormConverter.Export(imported.Value);
    if (exported.Value is not null)
    {
        using var output = File.Create("inspection-export.xlsx");
        XlsFormWorkbookIO.Write(output, exported.Value);
    }
}
```

The settings sheet requires `form_id` and `form_title`; `version` is optional.
Supported survey types are text, integer, decimal, date, time, dateTime,
select_one, select_multiple, geopoint, geotrace, geoshape, image, audio, video,
barcode and calculate. Flat groups and repeats become form sections. Static
required values, labels, hints, choice lists, relevance, constraints and
calculations are preserved. Expressions use the field expression syntax,
including `${field_name}` references and the `concat`, `if`, `floor` and
`selected` functions. For example, `selected(${hazards}, 'fire')` matches
the exact, case-sensitive choice code in a multi-select answer. Expressions also accept
XLSForm `div` and `mod`, `true()` and `false()`, and either quote style for string literals. Integer
questions retain an integer constraint when exported as
decimal questions.

Unsupported nonempty columns, dynamic required expressions, nested groups or
repeats, cross-repeat or unknown references and unsupported expression functions produce
diagnostics. Export also reports SDK behavior that has no supported XLSForm
representation, such as provider field bindings, media policies and hierarchical
choices. Service and layer targets are deployment bindings managed by the
caller, separately from the workbook.

Workbook IO treats cell text literally and rejects Excel formulas, external
workbook relationships, duplicate cells and invalid row references. Reads are
bounded to 8 MiB compressed, 32 MiB uncompressed, 128 archive entries, 10,000
rows per sheet, 64 columns and 100,000 cells per sheet. Invalid workbooks return
a workbook diagnostic; stream IO failures propagate to the caller. Writes
validate and buffer the workbook before writing to the caller's stream.

## Portable field modules

- `Honua.Sdk.Field.Forms`: `FormPackageClient`, `PublishedFormPackage`, `PublishedXlsFormExpressions`, `FormFieldTypes`, `RepeatBounds`, and `FormPackageException` alongside `PublishedFormSubmissionClient`.
- `Honua.Sdk.Field.Measurement`: `CameraScale`, `ReferenceScale`, and `PixelPoint` for pure-math image-scale calculations.
- `Honua.Sdk.Field.Migration`: `Survey123LayerImporter`, `FulcrumImporter`, `MigratedForm`, and `MigrationImportException`.
- `Honua.Sdk.Field.Provenance`: `Ed25519Signing`, `ContentHash`, `CaptureProvenance`, `ProvenanceSigner`, `ProvenanceVerifier`, `ProvenanceChain`, `ProvenanceChainBuilder`, and `ProvenanceChainVerifier`. A signed user, actor, device or content identifier must not contain control characters: signing throws, and verification reports `Malformed`.
- `Honua.Sdk.Field.Export`: `RecordExporter` (CSV, field-mapped CSV, GeoJSON, KML), `ExcelExporter` (`.xlsx`), and `ShapefileExporter` (`.shp`/`.shx`/`.dbf`/`.prj`/`.cpg` zip).

## Documentation

- [Quickstart](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/quickstart.md)
- [Authentication](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/authentication.md)
- [Troubleshooting](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/troubleshooting.md)
- [Feature edits](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/feature-edits.md)

## License

[Apache 2.0](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/LICENSE)

Calculated fields may depend on earlier calculated fields in the same scope; forward and cyclic calculated dependencies are rejected.


## Assigned work

Use `WorkTaskClient` with an authenticated `HttpClient` configured for the
server. Supply the current viewer's exact assignee handle and service ID to
`ListAssignedAsync`. Pass the returned `NextCursor` to read the next page.
Keep local assignment data partitioned by server, service, and signed-in
account. If the viewer's assignee handle is unavailable, skip the listing.

Use `CreateAssetRequestAsync` to request work for a known asset. Persist the
client-generated task ID, command ID, and original request before sending.
Supply `WorkTaskAssetRequest.Notes` when the server supports request notes.
The SDK checks the notes returned in accepted and duplicate receipts. If a
server accepts the task but omits or changes the supplied notes, the call
throws `HonuaHttpException`. Keep the original IDs when reconciling that
request to avoid creating a second task.

Persist each transition or completion with its command ID, expected version,
and request payload before attempting offline replay. Reuse those values on
retries. The server decides which actions are permitted and returns an
`accepted` or `duplicate` receipt. A `WorkTaskVersionConflictException`
indicates a stale version. Reload before composing a new command.
