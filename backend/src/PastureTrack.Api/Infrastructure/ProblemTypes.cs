namespace PastureTrack.Api.Infrastructure;

/// <summary>Problem <c>type</c> values that a client may branch on.</summary>
public static class ProblemTypes
{
    public const string DuplicateIdentifier = "urn:pasturetrack:problem:duplicate-identifier";
    public const string VersionConflict = "urn:pasturetrack:problem:version-conflict";
    public const string LivestockArchived = "urn:pasturetrack:problem:livestock-archived";
    public const string FarmMissing = "urn:pasturetrack:problem:farm-missing";
    public const string LivestockNotFound = "urn:pasturetrack:problem:livestock-not-found";
    public const string DeviceNotFound = "urn:pasturetrack:problem:device-not-found";
    public const string AssignmentNotFound = "urn:pasturetrack:problem:assignment-not-found";
    public const string AnimalAlreadyAssigned = "urn:pasturetrack:problem:animal-already-assigned";
    public const string DeviceAlreadyAssigned = "urn:pasturetrack:problem:device-already-assigned";
    public const string AssignmentChanged = "urn:pasturetrack:problem:assignment-changed";
    public const string AssignmentEnded = "urn:pasturetrack:problem:assignment-ended";
    public const string AssignmentTimeConflict = "urn:pasturetrack:problem:assignment-time-conflict";
    public const string ScenarioNotApplicable = "urn:pasturetrack:problem:scenario-not-applicable";
    public const string DatabaseBusy = "urn:pasturetrack:problem:database-busy";
}
