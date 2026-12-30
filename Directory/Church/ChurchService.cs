namespace Directory.Church;

using System.Data;
using System.Data.Common;
using System.Text;
using Directory.Entities;

public sealed class ChurchService
{
    internal const int FirstSlugCollisionSuffix = 2;

    internal const string SelectColumns =
        "c.[Id], c.[CanonicalName], c.[Slug], c.[Latitude], c.[Longitude], c.[Street], " +
        "c.[City], c.[State], c.[Zip], c.[PhoneNumber], c.[Website], c.[EmailAddress], " +
        "c.[DenominationId], c.[WorshipStyle], c.[PrimaryLanguage], c.[AcceptsLGBTQ], " +
        "c.[WheelchairAccessible], c.[HasNursery], c.[HasYouthProgram], c.[ConfidenceScore], " +
        "c.[LastVerifiedAt], c.[CreatedAt], c.[UpdatedAt], c.[IsActive]";

    private const string SelectBySlugSql = $"""
        SELECT {SelectColumns}
        FROM [dbo].[Churches] c
        WHERE c.[Slug] = @Slug AND c.[IsActive] = 1
        """;

    private const string SelectByIdSql = $"""
        SELECT {SelectColumns}
        FROM [dbo].[Churches] c
        WHERE c.[Id] = @Id
        """;

    private const string InsertSql = """
        INSERT INTO [dbo].[Churches]
            ([Id], [CanonicalName], [Slug], [Latitude], [Longitude], [Street], [City], [State],
             [Zip], [PhoneNumber], [Website], [EmailAddress], [DenominationId], [WorshipStyle],
             [PrimaryLanguage], [AcceptsLGBTQ], [WheelchairAccessible], [HasNursery], [HasYouthProgram],
             [ConfidenceScore], [LastVerifiedAt], [CreatedAt], [UpdatedAt], [IsActive])
        VALUES
            (@Id, @CanonicalName, @Slug, @Latitude, @Longitude, @Street, @City, @State,
             @Zip, @PhoneNumber, @Website, @EmailAddress, @DenominationId, @WorshipStyle,
             @PrimaryLanguage, @AcceptsLGBTQ, @WheelchairAccessible, @HasNursery, @HasYouthProgram,
             @ConfidenceScore, @LastVerifiedAt, @CreatedAt, @UpdatedAt, @IsActive)
        """;

    private const string UpdateSql = """
        UPDATE [dbo].[Churches]
        SET [CanonicalName] = @CanonicalName, [Slug] = @Slug,
            [Latitude] = @Latitude, [Longitude] = @Longitude,
            [Street] = @Street, [City] = @City, [State] = @State, [Zip] = @Zip,
            [PhoneNumber] = @PhoneNumber, [Website] = @Website, [EmailAddress] = @EmailAddress,
            [DenominationId] = @DenominationId, [WorshipStyle] = @WorshipStyle,
            [PrimaryLanguage] = @PrimaryLanguage, [AcceptsLGBTQ] = @AcceptsLGBTQ,
            [WheelchairAccessible] = @WheelchairAccessible, [HasNursery] = @HasNursery,
            [HasYouthProgram] = @HasYouthProgram, [ConfidenceScore] = @ConfidenceScore,
            [LastVerifiedAt] = @LastVerifiedAt, [UpdatedAt] = @UpdatedAt
        WHERE [Id] = @Id
        """;

    private const string DeactivateSql = """
        UPDATE [dbo].[Churches]
        SET [IsActive] = 0, [UpdatedAt] = @UpdatedAt
        WHERE [Id] = @Id
        """;

    private const string SelectSchedulesSql = """
        SELECT [Id], [ChurchId], [CampusId], [DayOfWeek], [StartTime], [Description], [CreatedAt], [UpdatedAt]
        FROM [dbo].[ServiceSchedules]
        WHERE [ChurchId] = @Id
        ORDER BY [DayOfWeek] ASC, [StartTime] ASC
        """;

    private const string SelectMinistriesSql = """
        SELECT [Id], [ChurchId], [Name], [Description], [CreatedAt], [UpdatedAt]
        FROM [dbo].[Ministries]
        WHERE [ChurchId] = @Id
        ORDER BY [Name] ASC
        """;

    private const string SelectCampusesSql = """
        SELECT [Id], [ChurchId], [Name], [Street], [City], [State], [Zip], [Latitude], [Longitude], [CreatedAt], [UpdatedAt]
        FROM [dbo].[Campuses]
        WHERE [ChurchId] = @Id
        ORDER BY [Name] ASC
        """;

    private readonly DbConnection _dbConnection;

    public ChurchService(DbConnection dbConnection)
    {
        _dbConnection = dbConnection;
    }

    public async Task<(IReadOnlyList<Church> Items, int TotalCount)> GetPageAsync(
        int page, int pageSize, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        await using var cmd = _dbConnection.CreateCommand();
        cmd.CommandText = ChurchSql.ActivePage;
        AddParam(cmd, SqlParameters.Offset, (page - 1) * pageSize);
        AddParam(cmd, SqlParameters.PageSize, pageSize);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var totalCount = 0;
        if (await reader.ReadAsync(ct))
        {
            totalCount = (int)reader[0];
        }

        await reader.NextResultAsync(ct);
        var items = new List<Church>();
        while (await reader.ReadAsync(ct))
        {
            if (ChurchRow.Map(reader) is { } church)
            {
                items.Add(church);
            }
        }

        return (items, totalCount);
    }

    public async Task<Church?> GetBySlugAsync(string slug, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        Church? church;
        await using (var cmd = _dbConnection.CreateCommand())
        {
            cmd.CommandText = SelectBySlugSql;
            AddParam(cmd, SqlParameters.Slug, slug);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
            {
                return null;
            }

            church = ChurchRow.Map(reader);
        }

        if (church is null)
        {
            return null;
        }

        church.Schedules = await LoadSchedulesAsync(church.Id, ct);
        church.Ministries = await LoadMinistriesAsync(church.Id, ct);
        church.Campuses = await LoadCampusesAsync(church.Id, ct);
        return church;
    }

    public async Task<Church?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        await using var cmd = _dbConnection.CreateCommand();
        cmd.CommandText = SelectByIdSql;
        AddParam(cmd, SqlParameters.Id, id);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            return null;
        }

        return ChurchRow.Map(reader);
    }

    public async Task<Church> CreateAsync(ChurchRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Shared.Domain.StateCodes.TryParse(request.State, out var state))
        {
            throw new ArgumentException(UnknownStateCode.Describe(request.State), nameof(request));
        }

        await EnsureOpenAsync(ct);
        var slug = await GenerateUniqueSlugAsync(request.CanonicalName, request.City, state, ct);
        var church = new Church
        {
            CanonicalName = request.CanonicalName,
            Slug = slug,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            Street = request.Street,
            City = request.City,
            State = state,
            Zip = request.Zip,
            PhoneNumber = request.PhoneNumber,
            Website = request.Website,
            EmailAddress = request.EmailAddress,
            DenominationId = request.DenominationId,
            WorshipStyle = request.WorshipStyle,
            PrimaryLanguage = request.PrimaryLanguage,
            AcceptsLGBTQ = request.AcceptsLGBTQ,
            WheelchairAccessible = request.WheelchairAccessible,
            HasNursery = request.HasNursery,
            HasYouthProgram = request.HasYouthProgram,
        };
        var now = DateTimeOffset.UtcNow;
        EnsureValid(church, now, now);
        await using var cmd = _dbConnection.CreateCommand();
        cmd.CommandText = InsertSql;
        BindChurch(cmd, church);
        AddParam(cmd, SqlParameters.CreatedAt, now);
        AddParam(cmd, SqlParameters.UpdatedAt, now);
        AddParam(cmd, SqlParameters.IsActive, true);
        await cmd.ExecuteNonQueryAsync(ct);
        return church;
    }

    public async Task<bool> UpdateAsync(Church church, CancellationToken ct = default)
    {
        EnsureValid(church, church.CreatedAt, DateTimeOffset.UtcNow);
        await EnsureOpenAsync(ct);
        await using var cmd = _dbConnection.CreateCommand();
        cmd.CommandText = UpdateSql;
        BindChurch(cmd, church);
        AddParam(cmd, SqlParameters.UpdatedAt, DateTimeOffset.UtcNow);
        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    }

    public async Task<bool> ExistsAsync(Guid id, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        await using var cmd = _dbConnection.CreateCommand();
        cmd.CommandText = ChurchSql.ActiveCountById;
        AddParam(cmd, SqlParameters.Id, id);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is > 0;
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        await using var cmd = _dbConnection.CreateCommand();
        cmd.CommandText = DeactivateSql;
        AddParam(cmd, SqlParameters.Id, id);
        AddParam(cmd, SqlParameters.UpdatedAt, DateTimeOffset.UtcNow);
        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    }

    private static void EnsureValid(Church church, DateTimeOffset createdAt, DateTimeOffset updatedAt) =>
        new Shared.Domain.ChurchBuilder()
            .WithId(church.Id)
            .WithCanonicalName(church.CanonicalName)
            .WithSlug(church.Slug)
            .WithLatitude(church.Latitude)
            .WithLongitude(church.Longitude)
            .WithStreet(church.Street)
            .WithCity(church.City)
            .WithState(church.State)
            .WithZip(church.Zip)
            .WithPhoneNumber(church.PhoneNumber)
            .WithWebsite(church.Website)
            .WithEmailAddress(church.EmailAddress)
            .WithDenominationId(church.DenominationId)
            .WithWorshipStyle((int)church.WorshipStyle)
            .WithPrimaryLanguage(church.PrimaryLanguage)
            .WithAcceptsLGBTQ(church.AcceptsLGBTQ)
            .WithWheelchairAccessible(church.WheelchairAccessible)
            .WithHasNursery(church.HasNursery)
            .WithHasYouthProgram(church.HasYouthProgram)
            .WithConfidenceScore(church.ConfidenceScore)
            .WithLastVerifiedAt(church.LastVerifiedAt)
            .WithCreatedAt(createdAt)
            .WithUpdatedAt(updatedAt)
            .WithIsActive(church.IsActive)
            .Build();

    private static void BindChurch(DbCommand cmd, Church church)
    {
        AddParam(cmd, SqlParameters.Id, church.Id);
        AddParam(cmd, SqlParameters.CanonicalName, church.CanonicalName);
        AddParam(cmd, SqlParameters.Slug, church.Slug);
        AddParam(cmd, SqlParameters.Latitude, church.Latitude);
        AddParam(cmd, SqlParameters.Longitude, church.Longitude);
        AddParam(cmd, SqlParameters.Street, (object?)church.Street ?? DBNull.Value);
        AddParam(cmd, SqlParameters.City, church.City);
        AddParam(cmd, SqlParameters.State, church.State.ToString());
        AddParam(cmd, SqlParameters.Zip, church.Zip);
        AddParam(cmd, SqlParameters.PhoneNumber, (object?)church.PhoneNumber ?? DBNull.Value);
        AddParam(cmd, SqlParameters.Website, (object?)church.Website ?? DBNull.Value);
        AddParam(cmd, SqlParameters.EmailAddress, (object?)church.EmailAddress ?? DBNull.Value);
        AddParam(cmd, SqlParameters.DenominationId, church.DenominationId.HasValue ? church.DenominationId.Value : DBNull.Value);
        AddParam(cmd, SqlParameters.WorshipStyle, (int)church.WorshipStyle);
        AddParam(cmd, SqlParameters.PrimaryLanguage, church.PrimaryLanguage);
        AddParam(cmd, SqlParameters.AcceptsLGBTQ, church.AcceptsLGBTQ.HasValue ? church.AcceptsLGBTQ.Value : DBNull.Value);
        AddParam(cmd, SqlParameters.WheelchairAccessible, church.WheelchairAccessible.HasValue ? church.WheelchairAccessible.Value : DBNull.Value);
        AddParam(cmd, SqlParameters.HasNursery, church.HasNursery.HasValue ? church.HasNursery.Value : DBNull.Value);
        AddParam(cmd, SqlParameters.HasYouthProgram, church.HasYouthProgram.HasValue ? church.HasYouthProgram.Value : DBNull.Value);
        AddParam(cmd, SqlParameters.ConfidenceScore, church.ConfidenceScore);
        AddParam(cmd, SqlParameters.LastVerifiedAt, church.LastVerifiedAt.HasValue ? church.LastVerifiedAt.Value : DBNull.Value);
    }

    private static void AddParam(DbCommand cmd, string name, object? value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(p);
    }

    private static string ToSlug(string value)
    {
        var sb = new StringBuilder();
        foreach (var ch in value.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(ch);
            }
            else if (sb.Length > 0 && sb[^1] != '-')
            {
                sb.Append('-');
            }
        }

        return sb.ToString().TrimEnd('-');
    }

    private async Task<IReadOnlyList<ServiceSchedule>> LoadSchedulesAsync(Guid churchId, CancellationToken ct)
    {
        await using var cmd = _dbConnection.CreateCommand();
        cmd.CommandText = SelectSchedulesSql;
        AddParam(cmd, SqlParameters.Id, churchId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var schedules = new List<ServiceSchedule>();
        while (await reader.ReadAsync(ct))
        {
            schedules.Add(new ServiceSchedule
            {
                Id = (Guid)reader[nameof(ServiceSchedule.Id)],
                ChurchId = (Guid)reader[nameof(ServiceSchedule.ChurchId)],
                CampusId = reader[nameof(ServiceSchedule.CampusId)] as Guid?,
                DayOfWeek = (DayOfWeek)Convert.ToInt32(reader[nameof(ServiceSchedule.DayOfWeek)], System.Globalization.CultureInfo.InvariantCulture),
                StartTime = TimeOnly.FromTimeSpan((TimeSpan)reader[nameof(ServiceSchedule.StartTime)]),
                Description = reader[nameof(ServiceSchedule.Description)] as string,
                CreatedAt = (DateTimeOffset)reader[nameof(ServiceSchedule.CreatedAt)],
                UpdatedAt = (DateTimeOffset)reader[nameof(ServiceSchedule.UpdatedAt)],
            });
        }

        return schedules;
    }

    private async Task<IReadOnlyList<Ministry>> LoadMinistriesAsync(Guid churchId, CancellationToken ct)
    {
        await using var cmd = _dbConnection.CreateCommand();
        cmd.CommandText = SelectMinistriesSql;
        AddParam(cmd, SqlParameters.Id, churchId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var ministries = new List<Ministry>();
        while (await reader.ReadAsync(ct))
        {
            ministries.Add(new Ministry
            {
                Id = (Guid)reader[nameof(Ministry.Id)],
                ChurchId = (Guid)reader[nameof(Ministry.ChurchId)],
                Name = (string)reader[nameof(Ministry.Name)],
                Description = reader[nameof(Ministry.Description)] as string,
                CreatedAt = (DateTimeOffset)reader[nameof(Ministry.CreatedAt)],
                UpdatedAt = (DateTimeOffset)reader[nameof(Ministry.UpdatedAt)],
            });
        }

        return ministries;
    }

    private async Task<IReadOnlyList<Campus>> LoadCampusesAsync(Guid churchId, CancellationToken ct)
    {
        await using var cmd = _dbConnection.CreateCommand();
        cmd.CommandText = SelectCampusesSql;
        AddParam(cmd, SqlParameters.Id, churchId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var campuses = new List<Campus>();
        while (await reader.ReadAsync(ct))
        {
            if (!Shared.Domain.StateCodes.TryParse((string)reader[nameof(Campus.State)], out var state))
            {
                continue;
            }

            campuses.Add(new Campus
            {
                Id = (Guid)reader[nameof(Campus.Id)],
                ChurchId = (Guid)reader[nameof(Campus.ChurchId)],
                Name = (string)reader[nameof(Campus.Name)],
                Street = reader[nameof(Campus.Street)] as string,
                City = (string)reader[nameof(Campus.City)],
                State = state,
                Zip = (string)reader[nameof(Campus.Zip)],
                Latitude = (double)reader[nameof(Campus.Latitude)],
                Longitude = (double)reader[nameof(Campus.Longitude)],
                CreatedAt = (DateTimeOffset)reader[nameof(Campus.CreatedAt)],
                UpdatedAt = (DateTimeOffset)reader[nameof(Campus.UpdatedAt)],
            });
        }

        return campuses;
    }

    private async Task<string> GenerateUniqueSlugAsync(
        string canonicalName, string city, Shared.Domain.StateCode state, CancellationToken ct)
    {
        var baseSlug = $"{ToSlug(canonicalName)}-{ToSlug(city)}-{state.ToString().ToLowerInvariant()}";
        var candidate = baseSlug;
        var suffix = FirstSlugCollisionSuffix;
        while (await SlugExistsAsync(candidate, ct))
        {
            candidate = $"{baseSlug}-{suffix}";
            suffix++;
        }

        return candidate;
    }

    private async Task<bool> SlugExistsAsync(string slug, CancellationToken ct)
    {
        await using var cmd = _dbConnection.CreateCommand();
        cmd.CommandText = ChurchSql.CountBySlug;
        AddParam(cmd, SqlParameters.Slug, slug);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is > 0;
    }

    private async Task EnsureOpenAsync(CancellationToken ct)
    {
        if (_dbConnection.State == ConnectionState.Closed)
        {
            await _dbConnection.OpenAsync(ct);
        }
    }
}
