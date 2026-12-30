namespace Directory.Crawling;

using System.Data;
using System.Data.Common;
using Azure.Messaging.ServiceBus;
using Directory.Entities;
using Directory.Enums;
using Directory.Messaging;
using Microsoft.Extensions.Azure;

public sealed class CrawlingService
{
    private const string SelectColumns =
        "c.[Id], c.[ChurchId], c.[Url], c.[LastCrawledAt], c.[LastStatus], c.[CreatedAt], c.[UpdatedAt]";

    private const string SelectNewestFirst =
        "SELECT " + SelectColumns + " FROM [dbo].[CrawlSources] c ORDER BY c.[CreatedAt] DESC";

    private const string SelectUrlById = "SELECT [Url] FROM [dbo].[CrawlSources] WHERE [Id] = @Id";

    private const string DeleteById = "DELETE FROM [dbo].[CrawlSources] WHERE [Id] = @Id";

    private const string InsertSql = """
        INSERT INTO [dbo].[CrawlSources] ([Id], [ChurchId], [Url], [LastStatus], [CreatedAt], [UpdatedAt])
        VALUES (@Id, @ChurchId, @Url, @LastStatus, @CreatedAt, @UpdatedAt)
        """;

    private const string MarkPendingSql = """
        UPDATE [dbo].[CrawlSources]
        SET [LastStatus] = @Status, [UpdatedAt] = @Now
        WHERE [Id] = @Id
        """;

    private readonly DbConnection _dbConnection;
    private readonly ServiceBusClient _serviceBusClient;

    public CrawlingService(DbConnection dbConnection, IAzureClientFactory<ServiceBusClient> serviceBusClientFactory)
    {
        _dbConnection = dbConnection;
        _serviceBusClient = serviceBusClientFactory.CreateClient(ServiceBusNames.Client);
    }

    public async Task<IReadOnlyList<CrawlSource>> GetAllAsync(CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        await using var cmd = _dbConnection.CreateCommand();
        cmd.CommandText = SelectNewestFirst;
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var items = new List<CrawlSource>();
        while (await reader.ReadAsync(ct))
        {
            items.Add(Map(reader));
        }

        return items;
    }

    public async Task<CrawlSource> CreateAsync(Uri url, Guid? churchId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(url);
        var source = new CrawlSource
        {
            Url = url,
            ChurchId = churchId,
            LastStatus = CrawlStatus.Pending,
        };
        var now = DateTimeOffset.UtcNow;
        await EnsureOpenAsync(ct);
        await using var cmd = _dbConnection.CreateCommand();
        cmd.CommandText = InsertSql;
        AddParam(cmd, SqlParameters.Id, source.Id);
        AddParam(cmd, SqlParameters.ChurchId, churchId.HasValue ? churchId.Value : DBNull.Value);
        AddParam(cmd, SqlParameters.Url, url.AbsoluteUri);
        AddParam(cmd, SqlParameters.LastStatus, (int)CrawlStatus.Pending);
        AddParam(cmd, SqlParameters.CreatedAt, now);
        AddParam(cmd, SqlParameters.UpdatedAt, now);
        await cmd.ExecuteNonQueryAsync(ct);
        return source;
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        await using var cmd = _dbConnection.CreateCommand();
        cmd.CommandText = DeleteById;
        AddParam(cmd, SqlParameters.Id, id);
        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    }

    public async Task<bool> TriggerScrapeAsync(Guid id, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        await using var lookupCmd = _dbConnection.CreateCommand();
        lookupCmd.CommandText = SelectUrlById;
        AddParam(lookupCmd, SqlParameters.Id, id);
        var url = await lookupCmd.ExecuteScalarAsync(ct) as string;
        if (url is null)
        {
            return false;
        }

        var payload = BinaryData.FromObjectAsJson(new { CrawlSourceId = id, Url = url });
        await using var serviceBusSender = _serviceBusClient.CreateSender(ServiceBusNames.ScrapeRequests);
        await serviceBusSender.SendMessageAsync(new ServiceBusMessage(payload), ct);

        await using var updateCmd = _dbConnection.CreateCommand();
        updateCmd.CommandText = MarkPendingSql;
        AddParam(updateCmd, SqlParameters.Id, id);
        AddParam(updateCmd, SqlParameters.Status, (int)CrawlStatus.Pending);
        AddParam(updateCmd, SqlParameters.Now, DateTimeOffset.UtcNow);
        await updateCmd.ExecuteNonQueryAsync(ct);
        return true;
    }

    private static void AddParam(DbCommand cmd, string name, object? value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(p);
    }

    private static CrawlSource Map(DbDataReader r) => new CrawlSource
    {
        Id = (Guid)r[nameof(CrawlSource.Id)],
        ChurchId = r[nameof(CrawlSource.ChurchId)] as Guid?,
        Url = new Uri((string)r[nameof(CrawlSource.Url)]),
        LastCrawledAt = r[nameof(CrawlSource.LastCrawledAt)] as DateTimeOffset?,
        LastStatus = (CrawlStatus)(int)r[nameof(CrawlSource.LastStatus)],
        CreatedAt = (DateTimeOffset)r[nameof(CrawlSource.CreatedAt)],
        UpdatedAt = (DateTimeOffset)r[nameof(CrawlSource.UpdatedAt)],
    };

    private async Task EnsureOpenAsync(CancellationToken ct)
    {
        if (_dbConnection.State == ConnectionState.Closed)
        {
            await _dbConnection.OpenAsync(ct);
        }
    }
}
