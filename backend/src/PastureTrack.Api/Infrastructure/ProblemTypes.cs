namespace PastureTrack.Api.Infrastructure;

/// <summary>Problem <c>type</c> values that a client may branch on.</summary>
public static class ProblemTypes
{
    public const string DuplicateIdentifier = "urn:pasturetrack:problem:duplicate-identifier";
    public const string VersionConflict = "urn:pasturetrack:problem:version-conflict";
    public const string LivestockArchived = "urn:pasturetrack:problem:livestock-archived";
    public const string FarmMissing = "urn:pasturetrack:problem:farm-missing";
    public const string DatabaseBusy = "urn:pasturetrack:problem:database-busy";
}
