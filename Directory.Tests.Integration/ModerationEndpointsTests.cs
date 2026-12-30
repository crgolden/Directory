namespace Directory.Tests.Integration;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Directory.Church;
using Directory.Entities;
using Directory.Enums;
using Directory.Moderation;
using Directory.Tests.Integration.TestSupport;
using Microsoft.Data.SqlClient;

[Trait("Category", "Integration")]
public sealed class ModerationEndpointsTests : IClassFixture<DirectoryWebApplicationFactory>
{
    private const string SeedCorrectionSql = """
        INSERT INTO [dbo].[UserCorrections]
            ([Id], [ChurchId], [UserId], [Field], [OldValue], [NewValue], [Status], [CreatedAt])
        VALUES
            (@Id, @ChurchId, @UserId, @Field, NULL, @NewValue, @Status, @CreatedAt)
        """;

    private const string SeedOneOfEachRecordSql = """
        INSERT INTO [dbo].[CrawlSources] ([Id], [ChurchId], [Url], [CreatedAt], [UpdatedAt])
        VALUES (NEWID(), @ChurchId, @Url, @CreatedAt, @CreatedAt);
        INSERT INTO [dbo].[ChurchAttributes] ([Id], [ChurchId], [Key], [Value], [Source], [CreatedAt], [UpdatedAt])
        VALUES (NEWID(), @ChurchId, @Name, @Name, @Name, @CreatedAt, @CreatedAt);
        INSERT INTO [dbo].[ServiceSchedules] ([Id], [ChurchId], [DayOfWeek], [StartTime], [CreatedAt], [UpdatedAt])
        VALUES (NEWID(), @ChurchId, @DayOfWeek, @Start, @CreatedAt, @CreatedAt);
        INSERT INTO [dbo].[Ministries] ([Id], [ChurchId], [Name], [CreatedAt], [UpdatedAt])
        VALUES (NEWID(), @ChurchId, @Name, @CreatedAt, @CreatedAt);
        INSERT INTO [dbo].[Campuses] ([Id], [ChurchId], [Name], [City], [State], [Zip], [Latitude], [Longitude], [CreatedAt], [UpdatedAt])
        VALUES (NEWID(), @ChurchId, @Name, @City, @State, @Zip, @Lat, @Lng, @CreatedAt, @CreatedAt);
        """;

    private const string OwnerOfEachRecordSql = """
        SELECT [ChurchId] FROM [dbo].[CrawlSources] WHERE [ChurchId] IN (@Surviving, @Absorbed)
        UNION ALL SELECT [ChurchId] FROM [dbo].[ChurchAttributes] WHERE [ChurchId] IN (@Surviving, @Absorbed)
        UNION ALL SELECT [ChurchId] FROM [dbo].[ServiceSchedules] WHERE [ChurchId] IN (@Surviving, @Absorbed)
        UNION ALL SELECT [ChurchId] FROM [dbo].[Ministries] WHERE [ChurchId] IN (@Surviving, @Absorbed)
        UNION ALL SELECT [ChurchId] FROM [dbo].[Campuses] WHERE [ChurchId] IN (@Surviving, @Absorbed)
        UNION ALL SELECT [ChurchId] FROM [dbo].[UserCorrections] WHERE [ChurchId] IN (@Surviving, @Absorbed)
        """;

    private const int FirstPage = 1;

    private const int OnePerPage = 1;

    private static readonly TimeSpan SubmissionGap = new(TimeSpan.TicksPerDay);

    private readonly DirectoryWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public ModerationEndpointsTests(DirectoryWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetCorrections_ReturnsOk()
    {
        var response = await _client.GetAsync("/corrections?page=1&pageSize=10", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetCorrections_ClampsPagination_WhenOutOfRange()
    {
        var response = await _client.GetAsync("/corrections?page=0&pageSize=200", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetCorrections_ListsTheNewestFirst()
    {
        var churchId = await CreateChurchAndGetIdAsync();
        var older = await SeedCorrectionAsync(churchId, DateTimeOffset.UtcNow - SubmissionGap);
        var newer = await SeedCorrectionAsync(churchId, DateTimeOffset.UtcNow + SubmissionGap);

        var body = await _client.GetFromJsonAsync<JsonElement>(
            CorrectionsUri(PageSizeBounds.Largest), TestContext.Current.CancellationToken);

        var ids = body.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).ToList();
        Assert.Contains(older, ids);
        Assert.Contains(newer, ids);
        Assert.True(ids.IndexOf(newer) < ids.IndexOf(older));
    }

    [Fact]
    public async Task GetCorrections_StatusFilter_ListsThatStatusOnly()
    {
        var churchId = await CreateChurchAndGetIdAsync();
        var pending = await SeedCorrectionAsync(churchId, DateTimeOffset.UtcNow, CorrectionStatus.Pending);
        var rejected = await SeedCorrectionAsync(churchId, DateTimeOffset.UtcNow, CorrectionStatus.Rejected);

        var body = await _client.GetFromJsonAsync<JsonElement>(
            $"{CorrectionsUri(PageSizeBounds.Largest)}&{nameof(CorrectionsRequest.Status)}={CorrectionStatus.Rejected}",
            TestContext.Current.CancellationToken);

        var items = body.GetProperty("items").EnumerateArray().ToList();
        Assert.All(items, item => Assert.Equal((int)CorrectionStatus.Rejected, item.GetProperty("status").GetInt32()));
        Assert.Contains(items, item => item.GetProperty("id").GetGuid() == rejected);
        Assert.DoesNotContain(items, item => item.GetProperty("id").GetGuid() == pending);
    }

    [Fact]
    public async Task GetCorrections_OnePerPage_ReturnsOneAndCountsThemAll()
    {
        var churchId = await CreateChurchAndGetIdAsync();
        await SeedCorrectionAsync(churchId);
        await SeedCorrectionAsync(churchId);

        var body = await _client.GetFromJsonAsync<JsonElement>(
            CorrectionsUri(OnePerPage), TestContext.Current.CancellationToken);

        Assert.Single(body.GetProperty("items").EnumerateArray());
        Assert.True(body.GetProperty("totalCount").GetInt32() > OnePerPage);
    }

    [Fact]
    public async Task GetCorrections_PageAfterTheLast_ReturnsNoneAndStillCountsThemAll()
    {
        var churchId = await CreateChurchAndGetIdAsync();
        await SeedCorrectionAsync(churchId);
        var firstPage = await _client.GetFromJsonAsync<JsonElement>(
            CorrectionsUri(OnePerPage), TestContext.Current.CancellationToken);
        var totalCount = firstPage.GetProperty("totalCount").GetInt32();

        var body = await _client.GetFromJsonAsync<JsonElement>(
            CorrectionsUri(totalCount + 1, OnePerPage), TestContext.Current.CancellationToken);

        Assert.Empty(body.GetProperty("items").EnumerateArray());
        Assert.Equal(totalCount, body.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task GetCorrectionById_ReturnsOk_WhenFound()
    {
        var churchId = await CreateChurchAndGetIdAsync();
        var correctionId = await SeedCorrectionAsync(churchId);

        var response = await _client.GetAsync($"{ModerationEndpoints.Route}/{correctionId}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetCorrectionById_ReturnsNotFound_WhenMissing()
    {
        var missingCorrectionId = Guid.NewGuid();

        var response = await _client.GetAsync($"{ModerationEndpoints.Route}/{missingCorrectionId}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task SubmitCorrection_ReturnsAccepted_WhenChurchExists()
    {
        var churchId = await CreateChurchAndGetIdAsync();
        var body = new { ChurchId = churchId, Field = nameof(Church.PhoneNumber), NewValue = Generated.NewPhoneNumber() };

        var response = await _client.PostAsJsonAsync(ModerationEndpoints.Route, body, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    [Fact]
    public async Task SubmitCorrection_ReturnsNotFound_WhenChurchMissing()
    {
        var missingChurchId = Guid.NewGuid();
        var body = new { ChurchId = missingChurchId, Field = nameof(Church.PhoneNumber), NewValue = Generated.NewPhoneNumber() };

        var response = await _client.PostAsJsonAsync(ModerationEndpoints.Route, body, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ApproveCorrection_ReturnsNoContent_WhenFound()
    {
        var churchId = await CreateChurchAndGetIdAsync();
        var correctionId = await SeedCorrectionAsync(churchId);

        var response = await _client.PatchAsync($"{ModerationEndpoints.Route}/{correctionId}{ModerationEndpoints.ApproveSegment}", null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task ApproveCorrection_ReturnsNotFound_WhenMissing()
    {
        var missingCorrectionId = Guid.NewGuid();

        var response = await _client.PatchAsync($"{ModerationEndpoints.Route}/{missingCorrectionId}{ModerationEndpoints.ApproveSegment}", null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task RejectCorrection_ReturnsNoContent_WhenFound()
    {
        var churchId = await CreateChurchAndGetIdAsync();
        var correctionId = await SeedCorrectionAsync(churchId);

        var response = await _client.PatchAsync($"{ModerationEndpoints.Route}/{correctionId}{ModerationEndpoints.RejectSegment}", null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task RejectCorrection_ReturnsNotFound_WhenMissing()
    {
        var missingCorrectionId = Guid.NewGuid();

        var response = await _client.PatchAsync($"{ModerationEndpoints.Route}/{missingCorrectionId}{ModerationEndpoints.RejectSegment}", null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task MergeChurches_ReturnsNoContent()
    {
        var survivingId = await CreateChurchAndGetIdAsync();
        var absorbedId = await CreateChurchAndGetIdAsync();

        var response = await _client.PostAsync(
            $"{ChurchEndpoints.Route}/{survivingId}{ModerationEndpoints.MergeSegment}/{absorbedId}", null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task MergeChurches_MovesEveryKindOfRecordToTheSurvivingChurch()
    {
        var survivingId = await CreateChurchAndGetIdAsync();
        var absorbedId = await CreateChurchAndGetIdAsync();
        await SeedOneOfEachRecordAsync(absorbedId);
        await SeedCorrectionAsync(absorbedId);

        await _client.PostAsync(
            $"{ChurchEndpoints.Route}/{survivingId}{ModerationEndpoints.MergeSegment}/{absorbedId}", null, TestContext.Current.CancellationToken);

        var owners = await OwnersOfEachRecordAsync(survivingId, absorbedId);
        Assert.Equal(Enumerable.Repeat(survivingId, ModerationService.MergeRepointStatements().Count), owners);
    }

    private static string CorrectionsUri(int pageSize) => CorrectionsUri(FirstPage, pageSize);

    private static string CorrectionsUri(int page, int pageSize) =>
        $"{ModerationEndpoints.Route}?{nameof(CorrectionsRequest.Page)}={page}&{nameof(CorrectionsRequest.PageSize)}={pageSize}";

    private async Task<Guid> CreateChurchAndGetIdAsync()
    {
        var response = await _client.PostAsJsonAsync(ChurchEndpoints.Route, TestRequests.NewChurch(), TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        return body.GetProperty("id").GetGuid();
    }

    private async Task SeedOneOfEachRecordAsync(Guid churchId)
    {
        await using var conn = await _factory.OpenTestConnectionAsync(TestContext.Current.CancellationToken);
        await using var cmd = new SqlCommand(SeedOneOfEachRecordSql, conn);
        cmd.Parameters.AddWithValue(SqlParameters.ChurchId, churchId);
        cmd.Parameters.AddWithValue(SqlParameters.Url, Generated.NewWebsite());
        cmd.Parameters.AddWithValue(SqlParameters.Name, Generated.NewName());
        cmd.Parameters.AddWithValue(SqlParameters.DayOfWeek, Generated.NewDayOfWeek());
        cmd.Parameters.AddWithValue(SqlParameters.Start, Generated.NewTimeOfDay());
        cmd.Parameters.AddWithValue(SqlParameters.City, Generated.NewCity());
        cmd.Parameters.AddWithValue(SqlParameters.State, Generated.NewStateCodeText());
        cmd.Parameters.AddWithValue(SqlParameters.Zip, Generated.NewZip());
        cmd.Parameters.AddWithValue(SqlParameters.Lat, Generated.NewLatitude());
        cmd.Parameters.AddWithValue(SqlParameters.Lng, Generated.NewLongitude());
        cmd.Parameters.AddWithValue(SqlParameters.CreatedAt, DateTimeOffset.UtcNow);
        await cmd.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private async Task<IReadOnlyList<Guid>> OwnersOfEachRecordAsync(Guid survivingId, Guid absorbedId)
    {
        await using var conn = await _factory.OpenTestConnectionAsync(TestContext.Current.CancellationToken);
        await using var cmd = new SqlCommand(OwnerOfEachRecordSql, conn);
        cmd.Parameters.AddWithValue(SqlParameters.Surviving, survivingId);
        cmd.Parameters.AddWithValue(SqlParameters.Absorbed, absorbedId);
        await using var reader = await cmd.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var owners = new List<Guid>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            owners.Add((Guid)reader[nameof(UserCorrection.ChurchId)]);
        }

        return owners;
    }

    private Task<Guid> SeedCorrectionAsync(Guid churchId) => SeedCorrectionAsync(churchId, DateTimeOffset.UtcNow);

    private Task<Guid> SeedCorrectionAsync(Guid churchId, DateTimeOffset now) =>
        SeedCorrectionAsync(churchId, now, CorrectionStatus.Pending);

    private async Task<Guid> SeedCorrectionAsync(Guid churchId, DateTimeOffset now, CorrectionStatus status)
    {
        var id = Guid.CreateVersion7(DateTimeOffset.UtcNow);
        await using var conn = await _factory.OpenTestConnectionAsync(TestContext.Current.CancellationToken);
        await using var cmd = new SqlCommand(SeedCorrectionSql, conn);
        cmd.Parameters.AddWithValue(SqlParameters.Id, id);
        cmd.Parameters.AddWithValue(SqlParameters.ChurchId, churchId);
        cmd.Parameters.AddWithValue("@UserId", IntegrationAuthHandler.TestSub);
        cmd.Parameters.AddWithValue("@Field", nameof(Church.PhoneNumber));
        cmd.Parameters.AddWithValue(SqlParameters.NewValue, Generated.NewPhoneNumber());
        cmd.Parameters.AddWithValue(SqlParameters.CreatedAt, now);
        cmd.Parameters.AddWithValue(SqlParameters.Status, (int)status);
        await cmd.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        return id;
    }
}
