// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Field.Forms;

/// <summary>Downloads server-hosted form packages and maps them to portable SDK form definitions.</summary>
public sealed class FormPackageClient
{
    private readonly HttpClient _httpClient;

    /// <summary>Creates a form package client over an injected HTTP client.</summary>
    public FormPackageClient(HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        _httpClient = httpClient;
    }

    /// <summary>Downloads a FormServer package for a service and maps it to a form definition.</summary>
    public async Task<FormDefinition> DownloadAsync(
        string serviceId,
        string formId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(formId);

        var uri = BuildUri(
            $"rest/services/{Uri.EscapeDataString(serviceId)}/FormServer/{Uri.EscapeDataString(formId)}?f=json");

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await _httpClient.SendOrFailAsync(request, cancellationToken).ConfigureAwait(false);
        var json = await ReadAnswerAsync(response, cancellationToken).ConfigureAwait(false);

        return ParseFormDefinition(json);
    }

    /// <summary>Downloads the current published form version without writing a local cache file.</summary>
    public async Task<PublishedFormPackage> DownloadPublishedAsync(
        string formId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(formId);

        var uri = BuildUri($"api/v1/forms/{Uri.EscapeDataString(formId)}");
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await _httpClient.SendOrFailAsync(request, cancellationToken).ConfigureAwait(false);
        var json = await ReadAnswerAsync(response, cancellationToken).ConfigureAwait(false);
        return PublishedFormPackage.Parse(formId, json);
    }

    /// <summary>Downloads the current published form version and updates its offline cache file.</summary>
    public async Task<PublishedFormPackage> DownloadPublishedAsync(
        string formId,
        string cachePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(formId);
        ArgumentException.ThrowIfNullOrWhiteSpace(cachePath);

        var uri = BuildUri($"api/v1/forms/{Uri.EscapeDataString(formId)}");
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await _httpClient.SendOrFailAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone
            or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            RemovePublishedCache(cachePath);
        }

        var json = await ReadAnswerAsync(response, cancellationToken).ConfigureAwait(false);
        var package = PublishedFormPackage.Parse(formId, json);
        if (!package.OfflineEnabled)
        {
            RemovePublishedCache(cachePath);
            return package;
        }

        await WritePublishedCacheAsync(cachePath, json, cancellationToken).ConfigureAwait(false);
        return package;
    }

    /// <summary>Maps a FormServer package JSON payload into a portable form definition.</summary>
    public static FormDefinition ParseFormDefinition(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new FormPackageException("The form package response was empty.");
        }

        ThrowIfServerErrorBody(json);
        var package = DeserializePackage(json);
        var validFields = (package.Fields ?? [])
            .Where(f => f is not null && !string.IsNullOrWhiteSpace(f.FieldId))
            .ToList();

        var sections = BuildSections(package.Sections, validFields);
        return new FormDefinition
        {
            FormId = package.FormId!,
            Name = string.IsNullOrWhiteSpace(package.Title) ? package.FormId! : package.Title,
            Version = string.IsNullOrWhiteSpace(package.Version) ? null : package.Version,
            Sections = sections,
        };
    }

    internal static FormFieldType MapType(string? type)
        => (type ?? string.Empty).Trim().ToUpperInvariant() switch
        {
            "TEXT" => FormFieldType.Text,
            "INTEGER" or "DECIMAL" or "NUMBER" => FormFieldType.Numeric,
            "DATE" => FormFieldType.Date,
            "TIME" => FormFieldType.Time,
            "DATETIME" => FormFieldType.DateTime,
            "YESNO" or "BOOLEAN" => FormFieldType.YesNo,
            "SELECT_ONE" => FormFieldType.SingleChoice,
            "SELECT_MULTIPLE" => FormFieldType.MultipleChoice,
            "IMAGE" or "PHOTO" => FormFieldType.Photo,
            "VIDEO" => FormFieldType.Video,
            "AUDIO" => FormFieldType.Audio,
            "SIGNATURE" => FormFieldType.Signature,
            "BARCODE" => FormFieldType.Barcode,
            "GEOPOINT" or "LOCATION" => FormFieldType.Location,
            "CALCULATE" => FormFieldType.Calculated,
            "FILE" => FormFieldType.File,
            _ => FormFieldType.Text,
        };

    private static async Task<string> ReadAnswerAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        return response.IsSuccessStatusCode
            ? body
            : throw new FormPackageException(
                HttpProblemResponse.Explain(response, body, "The form request failed."),
                HonuaHttpFailure.FromResponse(response, body));
    }

    private Uri BuildUri(string route)
        => _httpClient.BaseAddress is { } server
            ? new Uri(server.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/" + route, UriKind.Absolute)
            : new Uri(route, UriKind.Relative);

    private static async Task WritePublishedCacheAsync(string cachePath, string json, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(cachePath))!;
        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Join(directory, Path.GetRandomFileName());
        try
        {
            await File.WriteAllTextAsync(temporaryPath, json, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, cachePath, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    private static void RemovePublishedCache(string cachePath)
    {
        if (File.Exists(cachePath))
        {
            File.Delete(cachePath);
        }
    }

    private static void ThrowIfServerErrorBody(string json)
    {
        try
        {
            using var probe = JsonDocument.Parse(json);
            if (probe.RootElement.ValueKind != JsonValueKind.Object
                || !probe.RootElement.TryGetProperty("error", out var error)
                || !ServerExplanation.IsError(error))
            {
                return;
            }

            var message = ServerExplanation.OfError(error) ?? "unspecified error";
            int? code = error.ValueKind == JsonValueKind.Object && error.TryGetProperty("code", out var c)
                && c.ValueKind == JsonValueKind.Number && c.TryGetInt32(out var cv) ? cv : null;
            var codeSuffix = code is { } k ? $" ({k.ToString(CultureInfo.InvariantCulture)})" : string.Empty;
            throw new FormPackageException(
                $"The form server returned an error{codeSuffix}: {message.TrimEnd('.')}.",
                new HonuaHttpFailure
                {
                    ResponseBody = json,
                    Receipt = HonuaFailureReceiptFactory.FromHttpStatus((int)HttpStatusCode.OK, json, code?.ToString(CultureInfo.InvariantCulture))
                        with { TransportStatus = null },
                })
            {
                ErrorCode = code,
            };
        }
        catch (JsonException ex)
        {
            throw new FormPackageException("The form package response was not valid JSON.", ex);
        }
    }

    private static FormPackageDto DeserializePackage(string json)
    {
        FormPackageDto? package;
        try
        {
            package = JsonSerializer.Deserialize(json, FormPackageJsonContext.Default.FormPackageDto);
        }
        catch (JsonException ex)
        {
            throw new FormPackageException("The form package response was not valid JSON.", ex);
        }

        if (package is null || string.IsNullOrWhiteSpace(package.FormId))
        {
            throw new FormPackageException("The form package response did not contain a form definition.");
        }

        return package;
    }

    private static List<FormSection> BuildSections(List<FormSectionDto>? sectionDtos, List<FormFieldDto> validFields)
    {
        var fieldsBySection = validFields
            .GroupBy(f => f.SectionId ?? string.Empty, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var fieldsById = new Dictionary<string, FormFieldDto>(StringComparer.Ordinal);
        foreach (var field in validFields)
        {
            fieldsById[field.FieldId!] = field;
        }

        var sections = new List<FormSection>();
        foreach (var section in sectionDtos ?? [])
        {
            if (section is null || string.IsNullOrWhiteSpace(section.SectionId))
            {
                continue;
            }

            var fields = ResolveSectionFields(section, fieldsById, fieldsBySection);
            sections.Add(new FormSection
            {
                SectionId = section.SectionId,
                Label = string.IsNullOrWhiteSpace(section.Label) ? section.SectionId : section.Label,
                Repeatable = section.Repeatable,
                Fields = fields,
            });
        }

        return sections;
    }

    private static List<FormField> ResolveSectionFields(
        FormSectionDto section,
        Dictionary<string, FormFieldDto> fieldsById,
        Dictionary<string, List<FormFieldDto>> fieldsBySection)
    {
        if (section.FieldIds is not { Count: > 0 } fieldIds)
        {
            return fieldsBySection.TryGetValue(section.SectionId!, out var sectionFields)
                ? sectionFields.Select(MapField).ToList()
                : [];
        }

        var fields = new List<FormField>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fieldId in fieldIds)
        {
            if (string.IsNullOrWhiteSpace(fieldId)
                || !seen.Add(fieldId)
                || !fieldsById.TryGetValue(fieldId, out var dto))
            {
                continue;
            }

            fields.Add(MapField(dto));
        }

        return fields;
    }

    private static FormField MapField(FormFieldDto dto)
    {
        var choices = (dto.Domain?.Choices ?? [])
            .Where(c => c is not null && !string.IsNullOrWhiteSpace(c.Code))
            .Select(c => new FieldChoice { Value = c.Code!, Label = c.Label })
            .ToList();

        return new FormField
        {
            FieldId = dto.FieldId!,
            Label = string.IsNullOrWhiteSpace(dto.Label) ? dto.FieldId! : dto.Label,
            Type = MapType(dto.Type),
            Required = dto.Required,
            Choices = choices,
        };
    }

    internal sealed record FormPackageDto
    {
        [JsonPropertyName("formId")]
        public string? FormId { get; init; }

        [JsonPropertyName("title")]
        public string? Title { get; init; }

        [JsonPropertyName("version")]
        public string? Version { get; init; }

        [JsonPropertyName("sections")]
        public List<FormSectionDto>? Sections { get; init; }

        [JsonPropertyName("fields")]
        public List<FormFieldDto>? Fields { get; init; }
    }

    internal sealed record FormSectionDto
    {
        [JsonPropertyName("sectionId")]
        public string? SectionId { get; init; }

        [JsonPropertyName("label")]
        public string? Label { get; init; }

        [JsonPropertyName("repeatable")]
        public bool Repeatable { get; init; }

        [JsonPropertyName("minInstances")]
        public int? MinInstances { get; init; }

        [JsonPropertyName("maxInstances")]
        public int? MaxInstances { get; init; }

        [JsonPropertyName("fieldIds")]
        public List<string>? FieldIds { get; init; }
    }

    internal sealed record FormFieldDto
    {
        [JsonPropertyName("fieldId")]
        public string? FieldId { get; init; }

        [JsonPropertyName("label")]
        public string? Label { get; init; }

        [JsonPropertyName("type")]
        public string? Type { get; init; }

        [JsonPropertyName("required")]
        public bool Required { get; init; }

        [JsonPropertyName("sectionId")]
        public string? SectionId { get; init; }

        [JsonPropertyName("domain")]
        public FieldDomainDto? Domain { get; init; }
    }

    internal sealed record FieldDomainDto
    {
        [JsonPropertyName("choices")]
        public List<FieldChoiceDto>? Choices { get; init; }
    }

    internal sealed record FieldChoiceDto
    {
        [JsonPropertyName("code")]
        public string? Code { get; init; }

        [JsonPropertyName("label")]
        public string? Label { get; init; }
    }
}

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(FormPackageClient.FormPackageDto))]
internal sealed partial class FormPackageJsonContext : JsonSerializerContext;
