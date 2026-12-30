namespace Directory.Ministries;

using System.Data;
using System.Data.Common;
using Directory.Entities;

public sealed class MinistryService
{
    internal const string NameRequired = "Name is required.";

    private const string DeleteById = "DELETE FROM [dbo].[Ministries] WHERE [Id] = @Id";

    private const string InsertSql = """
        INSERT INTO [dbo].[Ministries] ([Id], [ChurchId], [Name], [Description], [CreatedAt], [UpdatedAt])
        VALUES (@Id, @ChurchId, @Name, @Desc, @Now, @Now)
        """;

    private const string UpdateSql = """
        UPDATE [dbo].[Ministries]
        SET [Name] = @Name, [Description] = @Desc, [UpdatedAt] = @Now
        WHERE [Id] = @Id
        """;

    private readonly DbConnection _dbConnection;

    public MinistryService(DbConnection dbConnection) => _dbConnection = dbConnection;

    public async Task<Ministry> CreateAsync(Guid churchId, string name, string? description, CancellationToken ct = default)
    {
        var ministry = new Ministry { ChurchId = churchId, Name = name, Description = description };
        var now = DateTimeOffset.UtcNow;
        EnsureValid(ministry.Id, churchId, name, description, now, now);
        await EnsureOpenAsync(ct);
        await using var cmd = _dbConnection.CreateCommand();
        cmd.CommandText = InsertSql;
        AddParam(cmd, SqlParameters.Id, ministry.Id);
        AddParam(cmd, SqlParameters.ChurchId, churchId);
        AddParam(cmd, SqlParameters.Name, name);
        AddParam(cmd, SqlParameters.Desc, (object?)description ?? DBNull.Value);
        AddParam(cmd, SqlParameters.Now, now);
        await cmd.ExecuteNonQueryAsync(ct);
        return ministry;
    }

    public async Task<bool> UpdateAsync(Guid id, string name, string? description, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException(NameRequired, nameof(name));
        }

        await EnsureOpenAsync(ct);
        await using var cmd = _dbConnection.CreateCommand();
        cmd.CommandText = UpdateSql;
        AddParam(cmd, SqlParameters.Id, id);
        AddParam(cmd, SqlParameters.Name, name);
        AddParam(cmd, SqlParameters.Desc, (object?)description ?? DBNull.Value);
        AddParam(cmd, SqlParameters.Now, DateTimeOffset.UtcNow);
        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        await using var cmd = _dbConnection.CreateCommand();
        cmd.CommandText = DeleteById;
        AddParam(cmd, SqlParameters.Id, id);
        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    }

    private static void EnsureValid(Guid id, Guid churchId, string name, string? description, DateTimeOffset createdAt, DateTimeOffset updatedAt) =>
        new Shared.Domain.MinistryBuilder()
            .WithId(id)
            .WithChurchId(churchId)
            .WithName(name)
            .WithDescription(description)
            .WithCreatedAt(createdAt)
            .WithUpdatedAt(updatedAt)
            .Build();

    private static void AddParam(DbCommand cmd, string name, object value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value;
        cmd.Parameters.Add(p);
    }

    private async Task EnsureOpenAsync(CancellationToken ct)
    {
        if (_dbConnection.State == ConnectionState.Closed)
        {
            await _dbConnection.OpenAsync(ct);
        }
    }
}
