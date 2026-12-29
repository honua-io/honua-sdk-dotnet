// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Processes.Authoring;

/// <summary>
/// Fluent builder for authoring a Honua geoprocessing <see cref="HonuaProcessDefinition"/>
/// in C#. Create one with <see cref="HonuaProcessAuthoring.DefineProcess(string)"/>, declare
/// inputs and outputs, then call <see cref="Build"/>.
/// </summary>
public sealed class HonuaProcessBuilder
{
    private readonly string _processId;
    private readonly List<HonuaProcessParameter> _parameters = [];
    private readonly List<HonuaProcessOutput> _outputs = [];
    private string _title;
    private string _description = string.Empty;
    private string _version = "1.0.0";
    private string? _category;
    private string _runtimeProfile = "managed";
    private List<string>? _jobControlOptions;
    private List<string>? _outputTransmission;

    internal HonuaProcessBuilder(string processId)
    {
        if (string.IsNullOrWhiteSpace(processId))
        {
            throw new ArgumentException("Process id must be supplied.", nameof(processId));
        }

        _processId = processId;
        _title = processId;
    }

    /// <summary>
    /// Sets the operator-facing title.
    /// </summary>
    public HonuaProcessBuilder WithTitle(string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        _title = title;
        return this;
    }

    /// <summary>
    /// Sets the process description.
    /// </summary>
    public HonuaProcessBuilder WithDescription(string description)
    {
        _description = description ?? string.Empty;
        return this;
    }

    /// <summary>
    /// Sets the process version.
    /// </summary>
    public HonuaProcessBuilder WithVersion(string version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        _version = version;
        return this;
    }

    /// <summary>
    /// Sets the process category.
    /// </summary>
    public HonuaProcessBuilder WithCategory(string category)
    {
        _category = category;
        return this;
    }

    /// <summary>
    /// Sets the runtime profile the process executes under.
    /// </summary>
    public HonuaProcessBuilder WithRuntimeProfile(string runtimeProfile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runtimeProfile);
        _runtimeProfile = runtimeProfile;
        return this;
    }

    /// <summary>
    /// Overrides the advertised job control options.
    /// </summary>
    public HonuaProcessBuilder WithJobControlOptions(params string[] jobControlOptions)
    {
        ArgumentNullException.ThrowIfNull(jobControlOptions);
        _jobControlOptions = [.. jobControlOptions];
        return this;
    }

    /// <summary>
    /// Overrides the advertised output transmission options.
    /// </summary>
    public HonuaProcessBuilder WithOutputTransmission(params string[] outputTransmission)
    {
        ArgumentNullException.ThrowIfNull(outputTransmission);
        _outputTransmission = [.. outputTransmission];
        return this;
    }

    /// <summary>
    /// Declares an input parameter.
    /// </summary>
    public HonuaProcessBuilder AddInput(
        string name,
        HonuaProcessParameterValueType valueType,
        Action<HonuaProcessParameterBuilder>? configure = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (_parameters.Exists(p => string.Equals(p.Name, name, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"Input '{name}' is already declared.");
        }

        var parameterBuilder = new HonuaProcessParameterBuilder(name, valueType);
        configure?.Invoke(parameterBuilder);
        _parameters.Add(parameterBuilder.Build());
        return this;
    }

    /// <summary>
    /// Declares an output artifact.
    /// </summary>
    public HonuaProcessBuilder AddOutput(
        string name,
        HonuaProcessArtifactKind artifactKind,
        Action<HonuaProcessOutputBuilder>? configure = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (_outputs.Exists(o => string.Equals(o.Name, name, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"Output '{name}' is already declared.");
        }

        var outputBuilder = new HonuaProcessOutputBuilder(name, artifactKind);
        configure?.Invoke(outputBuilder);
        _outputs.Add(outputBuilder.Build());
        return this;
    }

    /// <summary>
    /// Builds the immutable process definition.
    /// </summary>
    public HonuaProcessDefinition Build() => new()
    {
        ProcessId = _processId,
        Title = _title,
        Description = _description,
        Version = _version,
        Category = _category,
        RuntimeProfile = _runtimeProfile,
        JobControlOptions = _jobControlOptions ?? ["async-execute"],
        OutputTransmission = _outputTransmission ?? ["value"],
        Parameters = [.. _parameters],
        Outputs = [.. _outputs]
    };
}

/// <summary>
/// Fluent builder for a single process input parameter.
/// </summary>
public sealed class HonuaProcessParameterBuilder
{
    private readonly string _name;
    private readonly HonuaProcessParameterValueType _valueType;
    private string? _displayName;
    private string _description = string.Empty;
    private bool _required;
    private string? _defaultValue;
    private List<string>? _allowedValues;

    internal HonuaProcessParameterBuilder(string name, HonuaProcessParameterValueType valueType)
    {
        _name = name;
        _valueType = valueType;
    }

    /// <summary>Sets the operator-facing display name.</summary>
    public HonuaProcessParameterBuilder WithDisplayName(string displayName)
    {
        _displayName = displayName;
        return this;
    }

    /// <summary>Sets the parameter description.</summary>
    public HonuaProcessParameterBuilder WithDescription(string description)
    {
        _description = description ?? string.Empty;
        return this;
    }

    /// <summary>Marks the parameter as required.</summary>
    public HonuaProcessParameterBuilder Required(bool required = true)
    {
        _required = required;
        return this;
    }

    /// <summary>Sets a default value.</summary>
    public HonuaProcessParameterBuilder WithDefault(string defaultValue)
    {
        _defaultValue = defaultValue;
        return this;
    }

    /// <summary>Restricts the parameter to an enumeration of allowed values.</summary>
    public HonuaProcessParameterBuilder WithAllowedValues(params string[] allowedValues)
    {
        ArgumentNullException.ThrowIfNull(allowedValues);
        _allowedValues = [.. allowedValues];
        return this;
    }

    internal HonuaProcessParameter Build()
    {
        var parameter = new HonuaProcessParameter
        {
            Name = _name,
            ValueType = _valueType,
            DisplayName = _displayName,
            Description = _description,
            Required = _required,
            DefaultValue = _defaultValue,
            AllowedValues = _allowedValues is null ? null : [.. _allowedValues]
        };
        _ = parameter.ToSchema();
        return parameter;
    }
}

/// <summary>
/// Fluent builder for a single process output.
/// </summary>
public sealed class HonuaProcessOutputBuilder
{
    private readonly string _name;
    private readonly HonuaProcessArtifactKind _artifactKind;
    private string? _displayName;
    private string _description = string.Empty;

    internal HonuaProcessOutputBuilder(string name, HonuaProcessArtifactKind artifactKind)
    {
        _name = name;
        _artifactKind = artifactKind;
    }

    /// <summary>Sets the operator-facing display name.</summary>
    public HonuaProcessOutputBuilder WithDisplayName(string displayName)
    {
        _displayName = displayName;
        return this;
    }

    /// <summary>Sets the output description.</summary>
    public HonuaProcessOutputBuilder WithDescription(string description)
    {
        _description = description ?? string.Empty;
        return this;
    }

    internal HonuaProcessOutput Build() => new()
    {
        Name = _name,
        ArtifactKind = _artifactKind,
        DisplayName = _displayName,
        Description = _description
    };
}
