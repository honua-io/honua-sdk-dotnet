// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Xml.Linq;
using Honua.Sdk.Field.Export;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Tests.Export;

public sealed class RecordExporterKmlTests
{
    private static readonly XNamespace Kml = "http://www.opengis.net/kml/2.2";

    private static FormDefinition Form() => new()
    {
        FormId = "field-site",
        Name = "Field Site",
        Sections =
        [
            new FormSection
            {
                SectionId = "details",
                Label = "Site details",
                Fields = [new FormField { FieldId = "site_name", Label = "Site name", Type = FormFieldType.Text }],
            },
        ],
    };

    private static FieldRecord Record(string id, string siteName, FieldGeoPoint? location) => new()
    {
        RecordId = id,
        FormId = "field-site",
        Status = RecordStatus.Submitted,
        Location = location,
        Values = { ["site_name"] = siteName },
    };

    [Fact]
    public void Produces_well_formed_kml_with_placemark_per_record()
    {
        var records = new[]
        {
            Record("r1", "Alpha", new FieldGeoPoint(21.31, -157.81)),
            Record("r2", "Beta", null),
        };

        var kml = RecordExporter.ToKml(Form(), records).Content;
        Assert.Contains("encoding=\"utf-8\"", kml, StringComparison.OrdinalIgnoreCase);

        var doc = XDocument.Parse(kml);
        var placemarks = doc.Descendants(Kml + "Placemark").ToList();

        Assert.Equal(2, placemarks.Count);
        Assert.Equal("r1", placemarks[0].Element(Kml + "name")?.Value);
        Assert.Equal("-157.81,21.31", placemarks[0].Descendants(Kml + "coordinates").Single().Value);
        Assert.Null(placemarks[1].Element(Kml + "Point"));

        var data = placemarks[0].Descendants(Kml + "Data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => e.Element(Kml + "value")?.Value);
        Assert.Equal("Alpha", data["site_name"]);
        Assert.Equal("Submitted", data["status"]);
    }
}
