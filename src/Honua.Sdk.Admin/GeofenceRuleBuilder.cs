// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>Fluent builder for creating enter, exit, and dwell <see cref="AlertRuleRequest"/> payloads.</summary>
public sealed class GeofenceRuleBuilder
{
    private const string EnterTrigger = "enter";
    private const string ExitTrigger = "exit";
    private const string DwellTrigger = "dwell";

    private readonly string _serviceId;
    private readonly int _layerId;
    private readonly string _ruleName;
    private readonly string _triggerType;
    private readonly List<string> _channels = [];
    private long? _zoneId;
    private int? _dwellSeconds;
    private int _cooldownSeconds;
    private string _severity = "warning";
    private string _editionRequired;
    private string _conditionsJson = "{}";
    private bool _isActive = true;

    private GeofenceRuleBuilder(GeofenceRuleTarget target, string triggerType, string defaultEdition)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target.ServiceId);
        ArgumentOutOfRangeException.ThrowIfNegative(target.LayerId);
        ArgumentException.ThrowIfNullOrWhiteSpace(target.RuleName);

        _serviceId = target.ServiceId.Trim();
        _layerId = target.LayerId;
        _ruleName = target.RuleName.Trim();
        _triggerType = triggerType;
        _editionRequired = defaultEdition;
    }

    /// <summary>Starts a fluent builder for a geofence enter alert rule.</summary>
    public static GeofenceRuleBuilder Enter(string serviceId, int layerId, string ruleName)
        => new(new GeofenceRuleTarget(serviceId, layerId, ruleName), EnterTrigger, "pro");

    /// <summary>Starts a fluent builder for a geofence exit alert rule.</summary>
    public static GeofenceRuleBuilder Exit(string serviceId, int layerId, string ruleName)
        => new(new GeofenceRuleTarget(serviceId, layerId, ruleName), ExitTrigger, "pro");

    /// <summary>Starts a fluent builder for a geofence dwell alert rule.</summary>
    public static GeofenceRuleBuilder Dwell(string serviceId, int layerId, string ruleName)
        => new(new GeofenceRuleTarget(serviceId, layerId, ruleName), DwellTrigger, "enterprise");

    /// <summary>Associates the rule with an existing server alert zone identifier.</summary>
    public GeofenceRuleBuilder ForZone(long zoneId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(zoneId);
        _zoneId = zoneId;
        return this;
    }

    /// <summary>Configures the positive dwell duration serialized into <c>conditionsJson.dwellSeconds</c>.</summary>
    public GeofenceRuleBuilder WithDwellDuration(TimeSpan duration)
    {
        var totalSeconds = Math.Ceiling(duration.TotalSeconds);
        if (duration <= TimeSpan.Zero || totalSeconds > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(duration), "Dwell duration must be positive and fit within 32-bit seconds.");
        }

        _dwellSeconds = (int)totalSeconds;
        return this;
    }

    /// <summary>Configures the minimum cooldown interval between consecutive alert triggers.</summary>
    public GeofenceRuleBuilder WithCooldown(TimeSpan cooldown)
    {
        if (cooldown < TimeSpan.Zero || cooldown.TotalSeconds > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(cooldown), "Cooldown must be non-negative and fit within 32-bit seconds.");
        }

        _cooldownSeconds = (int)Math.Ceiling(cooldown.TotalSeconds);
        return this;
    }

    /// <summary>Sets the alert severity level (for example <c>info</c>, <c>warning</c>, or <c>critical</c>).</summary>
    public GeofenceRuleBuilder WithSeverity(string severity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(severity);
        _severity = severity.Trim();
        return this;
    }

    /// <summary>Overrides the required server edition (for example <c>pro</c> or <c>enterprise</c>).</summary>
    public GeofenceRuleBuilder WithEditionRequired(string editionRequired)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(editionRequired);
        _editionRequired = editionRequired.Trim();
        return this;
    }

    /// <summary>Adds a single delivery channel identifier to this rule.</summary>
    public GeofenceRuleBuilder WithChannel(string channel)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channel);
        var trimmed = channel.Trim();
        if (!_channels.Contains(trimmed, StringComparer.Ordinal))
        {
            _channels.Add(trimmed);
        }

        return this;
    }

    /// <summary>Adds multiple delivery channel identifiers to this rule.</summary>
    public GeofenceRuleBuilder WithChannels(IEnumerable<string> channels)
    {
        ArgumentNullException.ThrowIfNull(channels);
        foreach (var channel in channels)
        {
            WithChannel(channel);
        }

        return this;
    }

    /// <summary>Sets custom JSON object conditions merged with any configured dwell duration.</summary>
    public GeofenceRuleBuilder WithConditionsJson(string conditionsJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(conditionsJson);
        using var document = JsonDocument.Parse(conditionsJson);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("Conditions JSON must be a JSON object.", nameof(conditionsJson));
        }

        _conditionsJson = conditionsJson;
        return this;
    }

    /// <summary>Marks the alert rule as active (the default).</summary>
    public GeofenceRuleBuilder Active()
    {
        _isActive = true;
        return this;
    }

    /// <summary>Marks the alert rule as initially inactive.</summary>
    public GeofenceRuleBuilder Inactive()
    {
        _isActive = false;
        return this;
    }

    /// <summary>Builds a validated <see cref="AlertRuleRequest"/> ready for <see cref="IHonuaAdminAlertsClient"/>.</summary>
    public AlertRuleRequest Build()
    {
        var conditionsJson = BuildConditionsJson();
        if (string.Equals(_triggerType, DwellTrigger, StringComparison.Ordinal) && !HasPositiveDwellSeconds(conditionsJson))
        {
            throw new InvalidOperationException("Dwell alert rules require a positive dwell duration via WithDwellDuration or conditionsJson.dwellSeconds.");
        }

        return new AlertRuleRequest
        {
            ServiceId = _serviceId,
            LayerId = _layerId,
            ZoneId = _zoneId,
            RuleName = _ruleName,
            TriggerType = _triggerType,
            ConditionsJson = conditionsJson,
            CooldownSeconds = _cooldownSeconds,
            Severity = _severity,
            EditionRequired = _editionRequired,
            Channels = _channels.Count == 0 ? null : _channels.ToArray(),
            IsActive = _isActive,
        };
    }

    private string BuildConditionsJson()
    {
        if (_dwellSeconds is not { } dwellSeconds)
        {
            return _conditionsJson;
        }

        using var document = JsonDocument.Parse(_conditionsJson);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            CopyNonDwellProperties(writer, document.RootElement);
            writer.WriteNumber("dwellSeconds", dwellSeconds);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static void CopyNonDwellProperties(Utf8JsonWriter writer, JsonElement root)
    {
        foreach (var property in root.EnumerateObject())
        {
            if (!string.Equals(property.Name, "dwellSeconds", StringComparison.Ordinal))
            {
                property.WriteTo(writer);
            }
        }
    }

    private static bool HasPositiveDwellSeconds(string conditionsJson)
    {
        using var document = JsonDocument.Parse(conditionsJson);
        return document.RootElement.TryGetProperty("dwellSeconds", out var property)
            && property.ValueKind == JsonValueKind.Number
            && property.TryGetInt32(out var seconds)
            && seconds > 0;
    }

    private readonly record struct GeofenceRuleTarget(string ServiceId, int LayerId, string RuleName);
}
