namespace Directory.Denomination;

using System.Data;
using System.Data.Common;

public sealed class DenominationService
{
    private const string SelectAllSql = """
        SELECT [Id], [Name], [CreatedAt], [UpdatedAt]
        FROM [dbo].[Denominations]
        ORDER BY [Name] ASC
        """;

    private readonly DbConnection _dbConnection;

    public DenominationService(DbConnection dbConnection)
    {
        _dbConnection = dbConnection;
    }

    public async Task<IReadOnlyList<Entities.Denomination>> GetAllAsync(CancellationToken ct = default)
    {
        if (_dbConnection.State == ConnectionState.Closed)
        {
            await _dbConnection.OpenAsync(ct);
        }

        await using var cmd = _dbConnection.CreateCommand();
        cmd.CommandText = SelectAllSql;
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var results = new List<Entities.Denomination>();
        while (await reader.ReadAsync(ct))
        {
            results.Add(new Entities.Denomination
            {
                Id = (Guid)reader[nameof(Entities.Denomination.Id)],
                Name = (string)reader[nameof(Entities.Denomination.Name)],
                CreatedAt = (DateTimeOffset)reader[nameof(Entities.Denomination.CreatedAt)],
                UpdatedAt = (DateTimeOffset)reader[nameof(Entities.Denomination.UpdatedAt)],
            });
        }

        return results;
    }
}
