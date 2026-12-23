using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Tests;

public sealed class RecordWorkflowTests
{
    [Fact]
    public void Transition_AllowsValidStatusFlow_AndTracksDuration()
    {
        var createdAt = DateTimeOffset.UtcNow.AddMinutes(-30);
        var submittedAt = createdAt.AddMinutes(10);
        var completedAt = createdAt.AddMinutes(25);

        var record = new FieldRecord
        {
            RecordId = "record-1",
            FormId = "inspection",
            CreatedAtUtc = createdAt,
        };

        RecordWorkflow.Transition(record, RecordStatus.Submitted, submittedAt);
        RecordWorkflow.Transition(record, RecordStatus.Approved, completedAt);

        Assert.Equal(RecordStatus.Approved, record.Status);
        Assert.Equal(submittedAt, record.SubmittedAtUtc);
        Assert.Equal(completedAt, record.CompletedAtUtc);
        Assert.Equal(TimeSpan.FromMinutes(25), record.Duration);
    }

    [Fact]
    public void DuplicateDetector_FindsNearbyMatchingRecords()
    {
        var existing = new List<FieldRecord>
        {
            new()
            {
                RecordId = "r-1",
                FormId = "inspection",
                Location = new FieldGeoPoint(21.3069, -157.8583),
                Values = { ["asset_id"] = "A-100" },
            },
            new()
            {
                RecordId = "r-2",
                FormId = "inspection",
                Location = new FieldGeoPoint(21.3100, -157.8600),
                Values = { ["asset_id"] = "A-200" },
            },
        };

        var candidate = new FieldRecord
        {
            RecordId = "r-new",
            FormId = "inspection",
            Location = new FieldGeoPoint(21.30691, -157.85831),
            Values = { ["asset_id"] = "A-100" },
        };

        var duplicates = new DuplicateDetector().FindPotentialDuplicates(existing, candidate, new DuplicateDetectionOptions
        {
            MaxDistanceMeters = 50,
            MatchFieldIds = ["asset_id"],
        });

        Assert.Single(duplicates);
        Assert.Equal("r-1", duplicates[0].RecordId);
    }

    public static TheoryData<object?> CapturedAnswers => new()
    {
        new DateTime(2026, 3, 10, 9, 0, 0, DateTimeKind.Unspecified),
        new DateTimeOffset(2026, 3, 10, 23, 0, 0, TimeSpan.FromHours(-10)),
        new DateOnly(2026, 3, 10),
        new TimeOnly(7, 30),
        12.50m,
        9007199254740993L,
        true,
        "A-100",
        new[] { "koa", "ohia" },
        new FieldBarcodeValue { Value = "HI-3", ScannedAtUtc = DateTimeOffset.UnixEpoch },
        new Dictionary<string, object?> { ["Note"] = "pier" },
    };

    [Theory]
    [MemberData(nameof(CapturedAnswers))]
    public void DuplicateDetector_MatchesAReloadedAnswerWithTheSameFreshAnswer(object? answer)
        => Assert.True(IsDuplicate(FormRuleTestSupport.Reload(Located(answer)), Located(answer)));

    public static TheoryData<object?, object?, bool> AnswerPairs => new()
    {
        { new DateOnly(2026, 3, 10), new DateTime(2026, 3, 10, 0, 0, 0, DateTimeKind.Unspecified), true },
        { new DateTimeOffset(2026, 3, 10, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 3, 9, 14, 0, 0, TimeSpan.FromHours(-10)), true },
        { new DateOnly(2026, 3, 10), new DateOnly(2026, 3, 11), false },
        { 7, 7.0m, true },
        { 7, "7.0", true },
        { 9007199254740993L, 9007199254740992L, false },
        { 1e-30, 1e-29, false },
        { "007", "7", false },
        { 7, "007", false },
        { -7, "-007", false },
        { 7, " 7 ", false },
        { 0.5, "0.5", true },
        { decimal.MaxValue, "79228162514264337593543950336", false },
        { -5, "(5)", false },
        { 1000, "1,000", false },
        { "a-100", "A-100", true },
        { new[] { "koa" }, new List<string> { "ohia" }, false },
        { new[] { "a b" }, new[] { "a", "b" }, false },
        { new[] { "a" }, "a", false },
        { null, "", false },
        { true, "yes", false },
    };

    [Theory]
    [MemberData(nameof(AnswerPairs))]
    public void DuplicateDetector_ComparesTypedAnswers(object? existing, object? candidate, bool isMatch)
        => Assert.Equal(isMatch, IsDuplicate(Located(existing), Located(candidate)));

    private static FieldRecord Located(object? answer)
        => new() { RecordId = Guid.NewGuid().ToString(), FormId = "inspection", Location = new FieldGeoPoint(21.3, -157.8), Values = { ["answer"] = answer } };

    private static bool IsDuplicate(FieldRecord existing, FieldRecord candidate)
        => new DuplicateDetector().FindPotentialDuplicates([existing], candidate, new DuplicateDetectionOptions { MatchFieldIds = ["answer"] }).Count == 1;

    [Fact]
    public void Transition_Resubmission_ClearsCompletedTimestamp()
    {
        var createdAt = DateTimeOffset.UtcNow.AddMinutes(-40);
        var completedAt = createdAt.AddMinutes(20);
        var resubmittedAt = createdAt.AddMinutes(35);

        var record = new FieldRecord
        {
            RecordId = "record-2",
            FormId = "inspection",
            CreatedAtUtc = createdAt,
            Status = RecordStatus.Rejected,
            SubmittedAtUtc = createdAt.AddMinutes(10),
            CompletedAtUtc = completedAt,
        };

        RecordWorkflow.Transition(record, RecordStatus.Submitted, resubmittedAt);

        Assert.Equal(RecordStatus.Submitted, record.Status);
        Assert.Equal(resubmittedAt, record.SubmittedAtUtc);
        Assert.Null(record.CompletedAtUtc);
        Assert.Null(record.Duration);
    }

    [Fact]
    public void Transition_AllowsDraftRecordDelete()
    {
        var createdAt = DateTimeOffset.UtcNow.AddMinutes(-10);
        var deletedAt = createdAt.AddMinutes(5);
        var record = new FieldRecord
        {
            RecordId = "record-draft-delete",
            FormId = "inspection",
            CreatedAtUtc = createdAt,
        };

        RecordWorkflow.Transition(record, RecordStatus.Deleted, deletedAt);

        Assert.Equal(RecordStatus.Deleted, record.Status);
        Assert.Equal(deletedAt, record.CompletedAtUtc);
        Assert.True(RecordWorkflow.CanTransition(RecordStatus.Draft, RecordStatus.Deleted));
    }
}
