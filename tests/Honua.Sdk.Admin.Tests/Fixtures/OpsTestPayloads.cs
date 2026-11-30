// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;

namespace Honua.Sdk.Admin.Tests.Fixtures;

internal static class OpsTestPayloads
{
    public static HttpResponseMessage RawJson(string json, HttpStatusCode statusCode = HttpStatusCode.OK)
        => new(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    public const string OperateStatusJson = """
        {
          "schemaVersion": "1.0",
          "generatedAt": "2026-11-29T12:00:00Z",
          "status": "degraded",
          "reasons": ["One warning finding is active."],
          "domains": {
            "deploys": {
              "source": "GET /api/v1/admin/deploy/operations",
              "available": true,
              "active": 1,
              "parked": 0,
              "awaitingApproval": 1,
              "byStatus": { "AwaitingApproval": 1 },
              "lastOutcome": "Succeeded"
            },
            "jobs": {
              "source": "GET /api/v1/admin/observability/ops-health",
              "available": true,
              "totalActive": 2,
              "queued": 1,
              "running": 1,
              "backends": ["local"],
              "byStatusBackend": [{ "status": "Running", "backend": "local", "count": 1 }],
              "substrate": { "evaluated": true, "profile": "docker", "compatible": true, "note": "ok" }
            },
            "alerts": {
              "source": "GET /api/v1/admin/observability/ops-health",
              "enabled": true,
              "dispatcherRunning": true,
              "storagePollFailing": false,
              "open": 3,
              "deadLettered": 0,
              "lastPollAt": "2026-11-29T11:59:50Z",
              "channelCircuits": [{ "channel": "webhook", "state": "closed" }]
            },
            "migrations": {
              "source": "GET /api/v1/admin/observability/migrations",
              "pending": 0,
              "pendingContract": 0,
              "upgradeRequired": false,
              "classification": "current"
            },
            "findings": {
              "source": "GET /api/v1/admin/observability/findings",
              "total": 1,
              "bySeverity": { "Warning": 1 },
              "top": [{ "id": "finding-1", "rule": "alert.backlog", "severity": "Warning", "title": "Backlog elevated" }]
            },
            "telemetryBackends": {
              "source": "GET /api/v1/admin/observability/telemetry",
              "configured": 1,
              "backends": [{ "connectionId": "otlp-1", "provider": "otlp", "reachabilityPosture": "reachable" }]
            }
          },
          "slo": {
            "configured": true,
            "reason": null,
            "availability": {
              "target": 0.999,
              "windowSeconds": 2592000,
              "requestCount": 10000,
              "errorCount": 2,
              "observed": 0.9998,
              "burnRate": 0.2,
              "errorBudgetRemaining": 0.8,
              "evaluationSource": "prometheus"
            },
            "nodeLocalRetainedTail": {
              "scope": "replica-local",
              "isPlatformSli": false,
              "configuredTarget": 0.999,
              "configuredWindowSeconds": 3600,
              "retentionWindowSeconds": 3600,
              "oldestRetainedSampleAgeSeconds": 3590,
              "newestRetainedSampleAgeSeconds": 1,
              "retainedRequestCount": 500,
              "retainedHttpServerErrorCount": 1,
              "retainedHttpSuccessRatio": 0.998,
              "totalRecordedSinceReset": 500,
              "overwrittenSampleCount": 0,
              "includesInBandErrors": false,
              "resetBehavior": "resets-on-restart",
              "source": "GET /api/v1/admin/observability/ops-health",
              "protocols": [{ "protocol": "rest", "retainedRequestCount": 500, "retentionCapacity": 1000, "totalRecordedSinceReset": 500, "overwrittenSampleCount": 0, "oldestRetainedSampleAgeSeconds": 3590, "newestRetainedSampleAgeSeconds": 1 }]
            }
          }
        }
        """;

    public const string OpsHealthSnapshotJson = """
        {
          "taskId": "replica-a",
          "evidencePosture": {
            "schemaVersion": "1.0",
            "status": "fresh",
            "sources": [{
              "sourceId": "honua_ops_health",
              "backendKind": "composite",
              "backendId": "ops-health-composer",
              "observedAt": "2026-11-29T12:00:00Z",
              "lastSuccessfulAt": "2026-11-29T12:00:00Z",
              "completeness": "complete",
              "reasonCodes": [],
              "coverage": { "observedReplicaCount": 2, "expectedReplicaCount": 2 },
              "maximumAgeSeconds": 60,
              "validUntil": "2026-11-29T12:01:00Z"
            }]
          },
          "generatedAt": "2026-11-29T12:00:00Z",
          "overallStatus": "Healthy",
          "health": {
            "status": "Healthy",
            "totalDurationMs": 12.5,
            "entries": [{ "name": "postgres", "status": "Healthy", "description": "ok", "durationMs": 4.2, "outputStoreAttestation": { "mode": "verified" } }]
          },
          "servingLatency": {
            "windowSeconds": 300,
            "clusterReplicaCount": 2,
            "protocols": [{ "protocol": "ogc-features", "requestCount": 400, "errorCount": 1, "errorRate": 0.0025, "p50Ms": 8.1, "p95Ms": 22.4, "p99Ms": 41.0, "maxMs": 88.0 }]
          },
          "geoprocessing": {
            "totalActive": 2,
            "available": true,
            "buckets": [{ "status": "Running", "backend": "local", "count": 2 }]
          },
          "alertDispatch": {
            "dispatcherRunning": true,
            "dispatcherEnabled": true,
            "storagePollFailing": false,
            "lastPollAt": "2026-11-29T11:59:55Z",
            "backlogObservedAt": "2026-11-29T11:59:55Z",
            "pendingCount": 4,
            "deadLetteredCount": 0,
            "retryingCount": 1,
            "oldestItemAgeSeconds": 18,
            "channels": [{ "channel": "webhook", "paused": false, "pendingCount": 4, "retryingCount": 1, "deadLetteredCount": 0, "oldestItemAgeSeconds": 18 }]
          },
          "deploy": {
            "status": "ready",
            "readyForCoordinatedDeploy": true,
            "pendingMigrationsCount": 0,
            "pendingContractScriptsCount": 0,
            "platformRelease": { "releaseVersion": "2026.1.0", "releaseDeclared": true, "isCoVersioned": true, "skewedIds": [] }
          },
          "managedTargets": [{
            "targetId": "ecs-prod",
            "available": true,
            "observedAt": "2026-11-29T11:59:58Z",
            "status": "Healthy",
            "runningImage": "ghcr.io/honua-io/honua-server:2026.1.0",
            "imageId": "sha256:abc",
            "serverVersion": "2026.1.0",
            "services": [{ "name": "api", "status": "Healthy", "durationMs": 3.1 }]
          }],
          "database": {
            "connectionPoolUtilization": 0.35,
            "hasConnectionPoolData": true,
            "activeConnections": 7,
            "connectionAcquisitionTimeouts": 0,
            "connectionAcquisitionFailures": 0,
            "cacheHitRatio": 0.992,
            "errorRate": 0.0
          }
        }
        """;

    public const string OpsHealthHistoryJson = """
        {
          "generatedAt": "2026-11-29T12:00:00Z",
          "resolution": "5m",
          "windowSeconds": 21600,
          "from": "2026-11-29T06:00:00Z",
          "to": "2026-11-29T12:00:00Z",
          "perReplica": true,
          "latency": [{
            "protocol": "grpc",
            "replicaId": "replica-a",
            "points": [{ "bucketStart": "2026-11-29T11:55:00Z", "requestCount": 120, "errorCount": 0, "errorRate": 0.0, "p50Ms": 4.0, "p95Ms": 12.0, "p99Ms": 20.0, "maxMs": 31.0 }]
          }],
          "vitals": [{
            "bucketStart": "2026-11-29T11:55:00Z",
            "replicaId": "replica-a",
            "overallStatus": "Healthy",
            "gpQueueTotal": 1,
            "gpQueueBreakdown": { "Running|local": 1 },
            "alertPending": 2,
            "alertDeadLettered": 0,
            "dbPoolUtilization": 0.25,
            "dbActiveConnections": 5,
            "cacheHitRatio": 0.99,
            "errorRate": 0.0
          }]
        }
        """;

    public const string OpsFindingsListJson = """
        {
          "evidencePosture": { "schemaVersion": "1.0", "status": "fresh", "sources": [] },
          "generatedAt": "2026-11-29T12:00:00Z",
          "findings": [{
            "requiredSourceIds": ["honua_ops_findings"],
            "id": "finding-1",
            "rule": "alert.backlog",
            "severity": "Warning",
            "title": "Alert backlog elevated",
            "explanation": "Pending webhook alerts exceeded threshold.",
            "detectedAt": "2026-11-29T11:55:00Z",
            "subject": { "targetId": "ecs-prod", "channel": "webhook" },
            "evidenceRefs": ["GET /api/v1/admin/observability/ops-health"],
            "recommendedAction": { "kind": "PauseChannel", "summary": "Pause webhook", "reason": "Stop retry storm", "autoSafe": true, "blastRadius": 1 }
          }]
        }
        """;

    public const string OpsFindingProposeJson = """
        {
          "findingId": "finding-1",
          "status": "ProposalCreated",
          "proposalId": "prop-42",
          "executionOperationId": null,
          "message": "Created proposal prop-42.",
          "rootProvisioningOperationId": "root-op-9"
        }
        """;

    public const string OpsAutonomyPolicyJson = """
        {
          "rule": "alert.backlog",
          "isPersisted": true,
          "mode": "AutoApply",
          "maxAutoActionsPerWindow": 2,
          "windowSeconds": 3600,
          "maxBlastRadius": 1,
          "updatedAt": "2026-11-29T11:00:00Z",
          "updatedBy": "operator@honua.io",
          "previousMode": "ProposeOnly",
          "auditEntryId": "audit-7",
          "auditEntryHash": "sha256:def",
          "auditChainVerified": true,
          "trackRecord": {
            "proposalsRaised": 5,
            "proposalsApproved": 4,
            "proposalsRejected": 1,
            "autoApplied": 2,
            "rolledBack": 0,
            "failed": 0,
            "firstActivityAt": "2026-11-01T00:00:00Z",
            "lastActivityAt": "2026-11-29T11:00:00Z"
          }
        }
        """;

    public const string OpsAutonomyPolicyListJson = """
        {
          "generatedAt": "2026-11-29T12:00:00Z",
          "policies": [{
            "rule": "alert.backlog", "isPersisted": false, "mode": "ProposeOnly",
            "maxAutoActionsPerWindow": 1, "windowSeconds": 3600, "maxBlastRadius": 1,
            "updatedAt": null, "updatedBy": null,
            "trackRecord": { "proposalsRaised": 0, "proposalsApproved": 0, "proposalsRejected": 0, "autoApplied": 0, "rolledBack": 0, "failed": 0 }
          }]
        }
        """;

    public const string OpsAutonomySettingsJson = """
        { "killSwitchEnabled": true, "updatedAt": "2026-11-29T11:30:00Z", "updatedBy": "operator@honua.io" }
        """;

    public const string OpsProposalListJson = """
        {
          "proposals": [{
            "proposalId": "prop-42", "kind": "AlertControl", "status": "PendingApproval",
            "requestedBy": "operator@honua.io", "requestedByAgent": "ops-copilot",
            "findingId": "finding-1", "autonomyRule": "alert.backlog", "actionDiscriminator": "pause-channel",
            "summary": "Pause webhook channel", "riskLevel": "Low",
            "createdAt": "2026-11-29T11:56:00Z", "updatedAt": "2026-11-29T11:56:00Z"
          }]
        }
        """;

    public const string OpsProposalDetailJson = """
        {
          "proposalId": "prop-42", "operationId": "ops.alert.pause-channel", "version": 3,
          "planHash": "sha256:plan123", "initiation": "Finding", "approvalChannel": "console",
          "requiresReproposal": false, "kind": "AlertControl", "status": "Approved",
          "requestedBy": "operator@honua.io", "findingId": "finding-1", "autonomyRule": "alert.backlog",
          "actionDiscriminator": "pause-channel", "summary": "Pause webhook channel",
          "diff": ["- paused: false", "+ paused: true"], "dryRun": ["Would pause webhook channel"],
          "executionPayload": "{\"channel\":\"webhook\",\"secret\":\"[REDACTED]\"}",
          "riskLevel": "Low", "blockingReasons": [], "warnings": ["Backlog will queue while paused"],
          "guardrailTier": "Standard", "resolvedBy": "approver@honua.io",
          "resolutionReason": "Verified in review", "executionOperationId": "exec-99",
          "createdAt": "2026-11-29T11:56:00Z", "updatedAt": "2026-11-29T11:58:00Z", "resolvedAt": "2026-11-29T11:58:00Z"
        }
        """;

    public const string OpsProposalHumanReviewJson = """
        {
          "proposal": {
            "proposalId": "prop-42", "version": 3, "planHash": "sha256:plan123",
            "kind": "AlertControl", "status": "PendingApproval", "summary": "Pause webhook channel",
            "diff": [], "dryRun": [], "riskLevel": "Low", "blockingReasons": [], "warnings": [],
            "createdAt": "2026-11-29T11:56:00Z", "updatedAt": "2026-11-29T11:56:00Z"
          },
          "review": {
            "tenantId": "default", "proposalId": "prop-42", "proposalVersion": 3,
            "planHash": "sha256:plan123", "expiresAt": "2026-11-29T12:05:00Z", "capability": "cap-transient-token"
          }
        }
        """;

    public const string OperateEventPageJson = """
        {
          "evidencePosture": { "schemaVersion": "1.0", "status": "fresh", "sources": [] },
          "partialResult": true,
          "sourceErrors": { "audit": "timeout" },
          "items": [{
            "eventId": "evt-1", "kind": "Deploy", "severity": "Warning",
            "occurredAt": "2026-11-29T11:57:00Z", "title": "Proposal approved", "summary": "Approved prop-42",
            "serviceId": "parcels", "layerId": 2, "objectId": 99, "actor": "approver@honua.io",
            "correlationId": "corr-1", "traceId": "trace-1", "requestId": "req-1", "operationId": "exec-99",
            "releaseId": "rel-2026-1", "replicaId": "replica-a", "changeSetId": "cs-7",
            "resourceRef": "proposal:prop-42",
            "providerLinks": [{ "provider": "grafana", "label": "Trace", "url": "https://obs.example/trace/1" }],
            "detailsJson": "{\"proposalId\":\"prop-42\"}"
          }]
        }
        """;
}
