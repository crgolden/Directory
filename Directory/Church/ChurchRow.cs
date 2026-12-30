namespace Directory.Church;

using System.Data.Common;
using Directory.Entities;
using Directory.Enums;

internal static class ChurchRow
{
    internal static Church? Map(DbDataReader r)
    {
        if (!Shared.Domain.StateCodes.TryParse((string)r[nameof(Church.State)], out var state))
        {
            return null;
        }

        return new Church
        {
            Id = (Guid)r[nameof(Church.Id)],
            CanonicalName = (string)r[nameof(Church.CanonicalName)],
            Slug = (string)r[nameof(Church.Slug)],
            Latitude = (double)r[nameof(Church.Latitude)],
            Longitude = (double)r[nameof(Church.Longitude)],
            Street = r[nameof(Church.Street)] as string,
            City = (string)r[nameof(Church.City)],
            State = state,
            Zip = (string)r[nameof(Church.Zip)],
            PhoneNumber = r[nameof(Church.PhoneNumber)] as string,
            Website = r[nameof(Church.Website)] as string,
            EmailAddress = r[nameof(Church.EmailAddress)] as string,
            DenominationId = r[nameof(Church.DenominationId)] as Guid?,
            WorshipStyle = (WorshipStyle)(int)r[nameof(Church.WorshipStyle)],
            PrimaryLanguage = (string)r[nameof(Church.PrimaryLanguage)],
            AcceptsLGBTQ = r[nameof(Church.AcceptsLGBTQ)] as bool?,
            WheelchairAccessible = r[nameof(Church.WheelchairAccessible)] as bool?,
            HasNursery = r[nameof(Church.HasNursery)] as bool?,
            HasYouthProgram = r[nameof(Church.HasYouthProgram)] as bool?,
            ConfidenceScore = (decimal)r[nameof(Church.ConfidenceScore)],
            LastVerifiedAt = r[nameof(Church.LastVerifiedAt)] as DateTimeOffset?,
            CreatedAt = (DateTimeOffset)r[nameof(Church.CreatedAt)],
            UpdatedAt = (DateTimeOffset)r[nameof(Church.UpdatedAt)],
            IsActive = (bool)r[nameof(Church.IsActive)],
        };
    }
}
