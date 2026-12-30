namespace PastureTrack.Domain;

/// <summary>A half-open period: the start is included and the end is not.</summary>
public abstract class Assignment
{
    private protected Assignment()
    {
    }

    private protected Assignment(long livestockId, DateTime startedAt)
    {
        LivestockId = livestockId;
        StartedAt = Utc.Required(startedAt, nameof(startedAt));
    }

    public long Id { get; private set; }

    public long LivestockId { get; private set; }

    public DateTime StartedAt { get; private set; }

    public DateTime? EndedAt { get; private set; }

    public bool Covers(DateTime instant) => instant >= StartedAt && (EndedAt is null || instant < EndedAt);

    public void End(DateTime at)
    {
        if (EndedAt is not null)
        {
            throw new InvalidOperationException("The assignment has already ended.");
        }

        EndedAt = Utc.Required(at, nameof(at)) > StartedAt
            ? at
            : throw new ArgumentException("An assignment must end after it starts.", nameof(at));
    }
}

/// <summary>Which animal wore which collar, and when (BR-003, BR-004).</summary>
public sealed class DeviceAssignment : Assignment
{
    private DeviceAssignment()
    {
    }

    public DeviceAssignment(long deviceId, long livestockId, DateTime startedAt)
        : base(livestockId, startedAt) => DeviceId = deviceId;

    public long DeviceId { get; private set; }

    /// <summary>The animal wearing the collar at the time of a reading (BR-004).</summary>
    public static long? WearerAt(IEnumerable<DeviceAssignment> assignmentsOfDevice, DateTime recordedAt) =>
        assignmentsOfDevice.SingleOrDefault(a => a.Covers(recordedAt))?.LivestockId;
}

/// <summary>The paddock an animal is expected to be in, over time (BR-005).</summary>
public sealed class PaddockAssignment : Assignment
{
    private PaddockAssignment()
    {
    }

    public PaddockAssignment(long paddockId, long livestockId, DateTime startedAt)
        : base(livestockId, startedAt) => PaddockId = paddockId;

    public long PaddockId { get; private set; }
}
