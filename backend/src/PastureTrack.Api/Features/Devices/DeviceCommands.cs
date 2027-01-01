using PastureTrack.Api.Infrastructure;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Devices;

/// <summary>
/// A registration as sent. Health, location and assignment are not members, so whatever a caller
/// sends for them is never read (AC-021.4).
/// </summary>
public sealed record RegisterDeviceRequest(string? Identifier, string? Label);

/// <summary>
/// An update as sent. A missing or blank label clears it. An identifier is accepted here only so
/// that it can be refused (AC-021.3).
/// </summary>
public sealed record UpdateDeviceRequest(string? Identifier, string? Label, int? Version);

/// <summary>What a user owns of a collar, after a write.</summary>
/// <param name="Id">Key of the collar.</param>
/// <param name="Identifier">The collar's identifier.</param>
/// <param name="Label">Null when the collar has none.</param>
/// <param name="Version">Send this back with the next update.</param>
public sealed record DeviceRecordResponse(long Id, string Identifier, string? Label, int Version)
{
    internal static DeviceRecordResponse From(Device device) =>
        new(device.Id, device.DeviceIdentifier, device.Label, device.Version);
}

/// <summary>A validated registration.</summary>
public sealed record NewDevice(string Identifier, string? Label)
{
    public static NewDevice? Parse(RegisterDeviceRequest request, out Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(request);
        errors = [];

        var identifier = QueryValues.Blank(request.Identifier);
        if (identifier is null)
        {
            errors["identifier"] = ["Enter a device ID."];
        }
        else if (identifier.Length > BusinessIdentifier.MaxLength)
        {
            errors["identifier"] = [$"Use at most {BusinessIdentifier.MaxLength} characters."];
        }

        var label = DeviceFields.Label(request.Label, errors);
        return errors.Count > 0 ? null : new NewDevice(identifier!, label);
    }
}

/// <summary>A validated update.</summary>
public sealed record DeviceChange(string? Label, int Version)
{
    public static DeviceChange? Parse(UpdateDeviceRequest request, out Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(request);
        errors = [];

        if (request.Identifier is not null)
        {
            errors["identifier"] = ["The device ID cannot be changed after registration."];
        }

        var label = DeviceFields.Label(request.Label, errors);
        if (request.Version is not >= 0)
        {
            errors["version"] = ["Send the version of the record you are changing."];
        }

        return errors.Count > 0 ? null : new DeviceChange(label, request.Version!.Value);
    }
}

internal static class DeviceFields
{
    public static string? Label(string? value, Dictionary<string, string[]> errors)
    {
        var label = QueryValues.Blank(value);
        if (label?.Length > Device.LabelMaxLength)
        {
            errors["label"] = [$"Use at most {Device.LabelMaxLength} characters."];
        }

        return label;
    }
}
