using PastureTrack.Api.Infrastructure;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Livestock;

/// <summary>A registration as sent. Text, so that every error is reported per field.</summary>
public sealed record RegisterLivestockRequest(string? Identifier, string? Type, string? Name);

/// <summary>
/// An update as sent. A missing or blank name clears it. An identifier is accepted here only so
/// that it can be refused (AC-019.3).
/// </summary>
public sealed record UpdateLivestockRequest(string? Identifier, string? Type, string? Name, int? Version);

/// <summary>The record after a write.</summary>
/// <param name="Id">Key of the animal.</param>
/// <param name="Identifier">The farm's identifier.</param>
/// <param name="Name">Null when the animal has none.</param>
/// <param name="Type">Cattle or Sheep.</param>
/// <param name="Version">Send this back with the next update.</param>
public sealed record LivestockRecordResponse(long Id, string Identifier, string? Name, string Type, int Version)
{
    internal static LivestockRecordResponse From(Domain.Livestock animal) =>
        new(animal.Id, animal.Identifier, animal.Name, animal.Type.ToString(), animal.Version);
}

/// <summary>A validated registration.</summary>
public sealed record NewLivestock(string Identifier, LivestockType Type, string? Name)
{
    public static NewLivestock? Parse(RegisterLivestockRequest request, out Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(request);
        errors = [];

        var identifier = QueryValues.Blank(request.Identifier);
        if (identifier is null)
        {
            errors["identifier"] = ["Enter an animal ID."];
        }
        else if (identifier.Length > BusinessIdentifier.MaxLength)
        {
            errors["identifier"] = [$"Use at most {BusinessIdentifier.MaxLength} characters."];
        }

        var type = LivestockFields.Type(request.Type, errors);
        var name = LivestockFields.Name(request.Name, errors);
        return errors.Count > 0 ? null : new NewLivestock(identifier!, type!.Value, name);
    }
}

/// <summary>A validated update.</summary>
public sealed record LivestockChange(LivestockType Type, string? Name, int Version)
{
    public static LivestockChange? Parse(UpdateLivestockRequest request, out Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(request);
        errors = [];

        if (request.Identifier is not null)
        {
            errors["identifier"] = ["The animal ID cannot be changed after registration."];
        }

        var type = LivestockFields.Type(request.Type, errors);
        var name = LivestockFields.Name(request.Name, errors);
        if (request.Version is not >= 0)
        {
            errors["version"] = ["Send the version of the record you are changing."];
        }

        return errors.Count > 0 ? null : new LivestockChange(type!.Value, name, request.Version!.Value);
    }
}

internal static class LivestockFields
{
    public static LivestockType? Type(string? value, Dictionary<string, string[]> errors)
    {
        if (QueryValues.Blank(value) is null)
        {
            errors["type"] = ["Choose a type."];
            return null;
        }

        return QueryValues.Choice<LivestockType>("type", value, errors);
    }

    public static string? Name(string? value, Dictionary<string, string[]> errors)
    {
        var name = QueryValues.Blank(value);
        if (name?.Length > Domain.Livestock.NameMaxLength)
        {
            errors["name"] = [$"Use at most {Domain.Livestock.NameMaxLength} characters."];
        }

        return name;
    }
}
