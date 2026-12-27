// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.AI.Models;
using Honua.Sdk.AI.Safety;

namespace Honua.Sdk.AI.Tools;

internal static class HonuaParityToolSpecs
{
    internal static HonuaToolSpec[] CreateAll() =>
    [
        CreateListServicesSpec(),
        CreateListLayersSpec(),
        CreateLayerCountSpec(),
        CreateLayerStatisticsSpec(),
        CreateGetJobSpec(),
    ];

    private static HonuaToolSpec CreateListServicesSpec() => new()
    {
        Name = "honua_list_services",
        Title = "List services",
        Description = "List published Honua services from the GeoServices catalog (or native catalog discovery), optionally filtered by folder.",
        Effect = HonuaToolEffect.Read,
        Tags = ["catalog", "geoservices"],
        InputSchema = ParseSchema("""
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "folder_name": { "type": "string", "description": "Optional catalog folder name." }
          }
        }
        """),
    };

    private static HonuaToolSpec CreateListLayersSpec() => new()
    {
        Name = "honua_list_layers",
        Title = "List layers",
        Description = "List layers and tables published by a FeatureServer service with numeric ids and names.",
        Effect = HonuaToolEffect.Read,
        Tags = ["catalog", "geoservices", "metadata"],
        InputSchema = ParseSchema("""
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["service_id"],
          "properties": {
            "service_id": { "type": "string", "description": "FeatureServer service identifier." }
          }
        }
        """),
    };

    private static HonuaToolSpec CreateLayerCountSpec() => new()
    {
        Name = "honua_layer_count",
        Title = "Count layer features",
        Description = "Count features matching an optional SQL WHERE filter or bounding box without downloading rows.",
        Effect = HonuaToolEffect.Read,
        Tags = ["data", "geoservices"],
        InputSchema = ParseSchema("""
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["service_id", "layer_id"],
          "properties": {
            "service_id": { "type": "string", "description": "FeatureServer service identifier." },
            "layer_id": { "type": "integer", "minimum": 0, "maximum": 2147483647, "description": "Zero-based numeric layer index within the service." },
            "where": { "type": "string", "description": "Optional SQL WHERE predicate (defaults to '1=1')." },
            "bbox": {
              "type": "array",
              "description": "Optional bounding box [min_x, min_y, max_x, max_y] in WGS 84.",
              "items": { "type": "number" },
              "minItems": 4,
              "maxItems": 4
            }
          }
        }
        """),
    };

    private static HonuaToolSpec CreateLayerStatisticsSpec() => new()
    {
        Name = "honua_layer_statistics",
        Title = "Compute layer statistics",
        Description = "Compute server-side summary statistics (count, sum, min, max, avg, stddev, var) with optional group_by, filter, and bbox.",
        Effect = HonuaToolEffect.Read,
        Tags = ["data", "geoservices", "analytics"],
        InputSchema = ParseSchema("""
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["service_id", "layer_id", "stats"],
          "properties": {
            "service_id": { "type": "string", "description": "FeatureServer service identifier." },
            "layer_id": { "type": "integer", "minimum": 0, "maximum": 2147483647, "description": "Zero-based numeric layer index within the service." },
            "stats": {
              "type": "array",
              "description": "Statistic specs with field, statistic_type, and optional out_field.",
              "minItems": 1,
              "items": {
                "type": "object",
                "additionalProperties": false,
                "required": ["field", "statistic_type"],
                "properties": {
                  "field": { "type": "string", "description": "Attribute field to aggregate." },
                  "statistic_type": { "type": "string", "enum": ["count", "sum", "min", "max", "avg", "stddev", "var"], "description": "Aggregate function name." },
                  "out_field": { "type": "string", "description": "Optional output column name." }
                }
              }
            },
            "group_by": { "type": "array", "items": { "type": "string" }, "description": "Optional attribute fields to group statistics by." },
            "where": { "type": "string", "description": "Optional SQL WHERE predicate (defaults to '1=1')." },
            "bbox": {
              "type": "array",
              "description": "Optional bounding box [min_x, min_y, max_x, max_y] in WGS 84.",
              "items": { "type": "number" },
              "minItems": 4,
              "maxItems": 4
            }
          }
        }
        """),
    };

    private static HonuaToolSpec CreateGetJobSpec() => new()
    {
        Name = "honua_gp_get_job",
        Title = "Check geoprocessing job",
        Description = "Wait for a geoprocessing job that was already submitted and return its outputs. A job that outlasts the wait keeps running and can be checked again.",
        Effect = HonuaToolEffect.Read,
        Tags = ["geoprocessing", "ogc"],
        InputSchema = ParseSchema("""
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["job_id"],
          "properties": {
            "job_id": { "type": "string", "description": "The jobId that honua_gp_execute returned." },
            "timeout_seconds": { "type": "number", "minimum": 0.1, "maximum": 86400, "description": "Maximum seconds to wait for job completion (defaults to 120)." }
          }
        }
        """),
    };

    private static JsonElement ParseSchema(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }
}
