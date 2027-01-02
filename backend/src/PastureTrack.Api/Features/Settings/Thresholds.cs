using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Features.Alerts;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Settings;

/// <summary>Numbers are read as sent, so that a fraction gets a message rather than a bare refusal.</summary>
public sealed record SaveThresholdsRequest(double? LowBatteryPercent, double? OfflineMinutes, int? Version);

public sealed record ThresholdRange(int Minimum, int Maximum, int Default);

/// <summary>The farm's alert thresholds (FR-017).</summary>
/// <param name="LowBatteryPercent">A battery below this is low (BR-006).</param>
/// <param name="OfflineMinutes">Silent for longer than this is offline (BR-007).</param>
/// <param name="Version">Send this back to change them.</param>
/// <param name="LowBatteryRange">What is accepted for the percentage.</param>
/// <param name="OfflineRange">What is accepted for the minutes.</param>
public sealed record ThresholdsResponse(
    int LowBatteryPercent,
    int OfflineMinutes,
    int Version,
    ThresholdRange LowBatteryRange,
    ThresholdRange OfflineRange)
{
    internal static ThresholdsResponse From(Farm farm) => new(
        farm.LowBatteryPercent,
        farm.OfflineMinutes,
        farm.Version,
        new(Farm.MinLowBatteryPercent, Farm.MaxLowBatteryPercent, Farm.DefaultLowBatteryPercent),
        new(Farm.MinOfflineMinutes, Farm.MaxOfflineMinutes, Farm.DefaultOfflineMinutes));
}

/// <summary>A request whose values are all acceptable.</summary>
public sealed record ThresholdValues(int LowBatteryPercent, int OfflineMinutes, int Version)
{
    public static ThresholdValues? Parse(SaveThresholdsRequest request, out Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(request);
        errors = [];
        var battery = Whole(
            "lowBatteryPercent", request.LowBatteryPercent,
            Farm.MinLowBatteryPercent, Farm.MaxLowBatteryPercent, errors);
        var offline = Whole(
            "offlineMinutes", request.OfflineMinutes,
            Farm.MinOfflineMinutes, Farm.MaxOfflineMinutes, errors);
        if (request.Version is not >= 0)
        {
            errors["version"] = ["Send the version of the settings you are changing."];
        }

        return errors.Count > 0 ? null : new ThresholdValues(battery, offline, request.Version!.Value);
    }

    private static int Whole(
        string field, double? value, int minimum, int maximum, Dictionary<string, string[]> errors)
    {
        if (value is { } number && number >= minimum && number <= maximum && number == Math.Floor(number))
        {
            return (int)number;
        }

        errors[field] = [$"Give a whole number from {minimum} to {maximum}."];
        return 0;
    }
}

public enum ThresholdsOutcome
{
    Saved,
    VersionConflict,
    FarmMissing,
}

/// <summary>
/// Saves the thresholds and, in the same transaction, judges every collar by them, so that no alert
/// ever disagrees with the settings that are stored (AC-017.3). Stored readings are not touched.
/// </summary>
public sealed class ChangeThresholdsHandler(SqliteTransactionRunner transactions, TimeProvider clock)
{
    public Task<(ThresholdsOutcome Outcome, ThresholdsResponse? Thresholds)> HandleAsync(
        ThresholdValues values, CancellationToken cancellationToken) =>
        transactions.RunAsync<(ThresholdsOutcome, ThresholdsResponse?)>(
            async (context, token) =>
            {
                var farm = await context.Farms.OrderBy(f => f.Id).FirstOrDefaultAsync(token);
                if (farm is null)
                {
                    return (ThresholdsOutcome.FarmMissing, null);
                }

                // Checked even when nothing would change: the caller has not seen the current values.
                if (farm.Version != values.Version)
                {
                    return (ThresholdsOutcome.VersionConflict, null);
                }

                if (farm.ChangeThresholds(values.LowBatteryPercent, values.OfflineMinutes))
                {
                    farm.NextLiveRevision();
                    await context.SaveChangesAsync(token);
                    await DeviceEvaluation.EvaluateAsync(context, farm, clock.GetUtcNow().UtcDateTime, token);
                }

                return (ThresholdsOutcome.Saved, ThresholdsResponse.From(farm));
            },
            cancellationToken);
}
