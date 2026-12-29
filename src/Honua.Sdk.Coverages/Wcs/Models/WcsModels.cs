// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Geometry;

namespace Honua.Sdk.Coverages.Wcs.Models;

/// <summary>Optional parameters for a WCS 2.0 <c>GetCapabilities</c> request.</summary>
public sealed record WcsCapabilitiesRequest
{
    /// <summary>Preferred WCS versions in priority order (<c>ACCEPTVERSIONS</c>).</summary>
    public IReadOnlyList<string>? AcceptVersions { get; init; }

    /// <summary>Accepted XML response formats (<c>ACCEPTFORMATS</c>).</summary>
    public IReadOnlyList<string>? AcceptFormats { get; init; }

    /// <summary>Specific capabilities sections to include (<c>SECTIONS</c>).</summary>
    public IReadOnlyList<string>? Sections { get; init; }
}

/// <summary>Parsed WCS 2.0 <c>GetCapabilities</c> document.</summary>
public sealed record WcsCapabilities
{
    /// <summary>Negotiated WCS version.</summary>
    public string? Version { get; init; }

    /// <summary>Service title from <c>ows:ServiceIdentification</c>.</summary>
    public string? Title { get; init; }

    /// <summary>Service abstract from <c>ows:ServiceIdentification</c>.</summary>
    public string? Abstract { get; init; }

    /// <summary>Provider name from <c>ows:ServiceProvider</c>.</summary>
    public string? ProviderName { get; init; }

    /// <summary>Coverage media types advertised in <c>wcs:ServiceMetadata</c>.</summary>
    public IReadOnlyList<string> FormatsSupported { get; init; } = [];

    /// <summary>CRS URIs advertised in <c>wcs:ServiceMetadata</c>.</summary>
    public IReadOnlyList<string> SupportedCrs { get; init; } = [];

    /// <summary>Operations advertised in <c>ows:OperationsMetadata</c>.</summary>
    public IReadOnlyList<string> Operations { get; init; } = [];

    /// <summary>Coverage summaries listed under <c>wcs:Contents</c>.</summary>
    public IReadOnlyList<WcsCoverageSummary> Coverages { get; init; } = [];
}

/// <summary>Coverage entry from <c>wcs:Contents/wcs:CoverageSummary</c>.</summary>
public sealed record WcsCoverageSummary
{
    /// <summary>Coverage identifier (<c>wcs:CoverageId</c>).</summary>
    public required string CoverageId { get; init; }

    /// <summary>Human-readable title (<c>ows:Title</c>).</summary>
    public string? Title { get; init; }

    /// <summary>Human-readable description (<c>ows:Abstract</c>).</summary>
    public string? Abstract { get; init; }

    /// <summary>Coverage subtype.</summary>
    public string? CoverageSubtype { get; init; }

    /// <summary>WGS84 bounding box when advertised.</summary>
    public WcsBoundingBox? Wgs84BoundingBox { get; init; }
}

/// <summary>Two-dimensional bounding box used by WCS capabilities and coverage descriptions.</summary>
public sealed record WcsBoundingBox
{
    /// <summary>Minimum X coordinate.</summary>
    public double MinX { get; init; }

    /// <summary>Minimum Y coordinate.</summary>
    public double MinY { get; init; }

    /// <summary>Maximum X coordinate.</summary>
    public double MaxX { get; init; }

    /// <summary>Maximum Y coordinate.</summary>
    public double MaxY { get; init; }

    /// <summary>CRS URI or identifier associated with the bounding box, when known.</summary>
    public string? Crs { get; init; }
}

/// <summary>Detailed coverage metadata returned by WCS 2.0 <c>DescribeCoverage</c>.</summary>
public sealed record WcsCoverageDescription
{
    /// <summary>Coverage identifier (<c>wcs:CoverageId</c>).</summary>
    public required string CoverageId { get; init; }

    /// <summary>Coverage subtype.</summary>
    public string? CoverageSubtype { get; init; }

    /// <summary>Native coverage encoding media type.</summary>
    public string? NativeFormat { get; init; }

    /// <summary>Coverage spatial envelope from <c>gml:boundedBy/gml:Envelope</c>.</summary>
    public WcsBoundingBox? BoundedBy { get; init; }

    /// <summary>Ordered grid axis labels.</summary>
    public IReadOnlyList<string> AxisLabels { get; init; } = [];

    /// <summary>Grid low index coordinates from <c>gml:GridEnvelope/gml:low</c>.</summary>
    public IReadOnlyList<int> GridLow { get; init; } = [];

    /// <summary>Grid high index coordinates from <c>gml:GridEnvelope/gml:high</c>.</summary>
    public IReadOnlyList<int> GridHigh { get; init; } = [];

    /// <summary>Grid origin position from <c>gml:origin/gml:Point/gml:pos</c>.</summary>
    public IReadOnlyList<double> GridOrigin { get; init; } = [];

    /// <summary>Grid offset vectors from <c>gml:offsetVector</c>.</summary>
    public IReadOnlyList<IReadOnlyList<double>> OffsetVectors { get; init; } = [];

    /// <summary>Range type band descriptions from <c>gmlcov:rangeType/swe:DataRecord</c>.</summary>
    public IReadOnlyList<WcsRangeField> RangeFields { get; init; } = [];

    /// <summary>Derived raster width in cells from <see cref="GridLow"/> and <see cref="GridHigh"/>.</summary>
    public int? Width => CountCells(ColumnAxis);

    /// <summary>Derived raster height in cells from <see cref="GridLow"/> and <see cref="GridHigh"/>.</summary>
    public int? Height => CountCells(1 - ColumnAxis);

    /// <summary>Index of the grid axis that runs along longitude or easting. A grid may name its rows first.</summary>
    internal int ColumnAxis
    {
        get
        {
            var x = CrsName.TryParse(BoundedBy?.Crs, out var crs) && crs.IsNorthFirst ? 1 : 0;
            return OffsetVectors is [{ Count: >= 2 } first, { Count: >= 2 } second, ..] && Math.Abs(first[x]) < Math.Abs(second[x]) ? 1 : 0;
        }
    }

    private int? CountCells(int axis)
        => axis < GridLow.Count && axis < GridHigh.Count ? GridHigh[axis] - GridLow[axis] + 1 : null;
}

/// <summary>Range band descriptor from <c>swe:DataRecord/swe:field</c>.</summary>
public sealed record WcsRangeField
{
    /// <summary>Field name attribute.</summary>
    public required string Name { get; init; }

    /// <summary>Human-readable label (<c>swe:label</c>).</summary>
    public string? Label { get; init; }

    /// <summary>Field description (<c>swe:description</c>).</summary>
    public string? Description { get; init; }

    /// <summary>SWE quantity definition URI.</summary>
    public string? Definition { get; init; }

    /// <summary>Unit-of-measure code (<c>swe:uom/@code</c>).</summary>
    public string? UnitOfMeasure { get; init; }

    /// <summary>Scalar no-data value from <c>swe:nilValues</c>, when present.</summary>
    public double? NoDataValue { get; init; }
}

/// <summary>Parameters for a WCS 2.0 <c>GetCoverage</c> request.</summary>
public sealed record WcsGetCoverageRequest
{
    /// <summary>Optional service identifier substituted into <see cref="HonuaWcsClientOptions.EndpointPathTemplate"/>.</summary>
    public string? ServiceId { get; init; }

    /// <summary>Coverage identifier (<c>COVERAGEID</c>).</summary>
    public required string CoverageId { get; init; }

    /// <summary>Output coverage media type (<c>FORMAT</c>).</summary>
    public string Format { get; init; } = "image/tiff";

    /// <summary>Named axis trims or slices sent as repeated <c>SUBSET</c> parameters.</summary>
    public IReadOnlyList<string>? Subsets { get; init; }

    /// <summary>CRS for <see cref="Subsets"/> or <see cref="Bbox"/> (<c>SUBSETTINGCRS</c>).</summary>
    public string? SubsettingCrs { get; init; }

    /// <summary>Requested output CRS (<c>OUTPUTCRS</c>).</summary>
    public string? OutputCrs { get; init; }

    /// <summary>Spatial bounding box as 4 (2D) or 6 (3D) coordinates (<c>BBOX</c>).</summary>
    public IReadOnlyList<double>? Bbox { get; init; }

    /// <summary>CRS for <see cref="Bbox"/> coordinates (<c>BBOXCRS</c>).</summary>
    public string? BboxCrs { get; init; }

    /// <summary>Band fields to select (<c>RANGESUBSET</c>).</summary>
    public IReadOnlyList<string>? RangeSubset { get; init; }

    /// <summary>Explicit <c>SCALESIZE</c> expression taking precedence over width and height.</summary>
    public string? ScaleSize { get; init; }

    /// <summary>Target output width in pixels when <see cref="ScaleSize"/> is not set.</summary>
    public int? ScaleWidth { get; init; }

    /// <summary>Target output height in pixels when <see cref="ScaleSize"/> is not set.</summary>
    public int? ScaleHeight { get; init; }

    /// <summary>Uniform scale factor (<c>SCALEFACTOR</c>).</summary>
    public double? ScaleFactor { get; init; }

    /// <summary>Per-axis scale factor expression (<c>SCALEAXES</c>).</summary>
    public string? ScaleAxes { get; init; }

    /// <summary>Target grid extent expression (<c>SCALEEXTENT</c>).</summary>
    public string? ScaleExtent { get; init; }

    /// <summary>Resampling interpolation method URI or token (<c>INTERPOLATION</c>).</summary>
    public string? Interpolation { get; init; }

    /// <summary>OGC API-style temporal filter alias (<c>DATETIME</c>).</summary>
    public string? DateTime { get; init; }

    /// <summary>Classic WCS temporal filter alias (<c>TIME</c>).</summary>
    public string? Time { get; init; }

    /// <summary>Optional query token (<c>token</c>).</summary>
    public string? Token { get; init; }

    /// <summary>Additional KVP parameters appended verbatim.</summary>
    public IReadOnlyDictionary<string, string?>? AdditionalParameters { get; init; }

    /// <summary>Describes this record without the values of its secrets.</summary>
    public override string ToString()
    {
        var text = new StringBuilder("WcsGetCoverageRequest { ");
        (this with { Token = HonuaAuthenticationSupport.RedactSecret(Token) }).PrintMembers(text);
        return text.Append(" }").ToString();
    }
}

/// <summary>Streaming response returned by a WCS 2.0 <c>GetCoverage</c> request.</summary>
public sealed class WcsCoverageResponse : IDisposable, IAsyncDisposable
{
    private readonly Stream _content;

    /// <summary>Initializes a new instance of <see cref="WcsCoverageResponse"/> owning <paramref name="content"/>.</summary>
    public WcsCoverageResponse(Stream content, string? contentType, long? contentLength = null)
    {
        _content = content ?? throw new ArgumentNullException(nameof(content));
        ContentType = contentType;
        ContentLength = contentLength;
    }

    /// <summary>Coverage payload stream owned by this response.</summary>
    public Stream Content => _content;

    /// <summary>Response media type.</summary>
    public string? ContentType { get; }

    /// <summary>Response content length in bytes, when reported by the server.</summary>
    public long? ContentLength { get; }

    /// <summary>Disposes the owned response stream.</summary>
    public void Dispose() => _content.Dispose();

    /// <summary>Asynchronously disposes the owned response stream.</summary>
    public ValueTask DisposeAsync() => _content.DisposeAsync();
}
