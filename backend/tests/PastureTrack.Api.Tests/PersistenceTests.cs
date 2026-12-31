using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>Each test gets a migrated database holding one farm, two animals, two collars and two paddocks.</summary>
public abstract class FarmDatabaseTest : IAsyncLifetime
{
    protected static readonly DateTime Now = new(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc);

    private protected TestDatabase Database { get; } = new();

    protected long FarmId { get; private set; }

    protected long[] Animals { get; private set; } = [];

    protected long[] Collars { get; private set; } = [];

    protected long[] Paddocks { get; private set; } = [];

    protected static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await Database.MigrateAsync();
        await using var context = Database.Context();
        var farm = new Farm("Test Farm", "Australia/Melbourne", "test");
        context.Add(farm);
        await context.SaveChangesAsync();
        FarmId = farm.Id;

        Livestock[] animals = [new(FarmId, "LV-0042", LivestockType.Cattle), new(FarmId, "LV-0077", LivestockType.Sheep)];
        Device[] collars = [new(FarmId, "COL-1001"), new(FarmId, "COL-1002")];
        GeoCoordinate[] square = [new(0, 0), new(0, 1), new(1, 1)];
        Paddock[] paddocks = [new(FarmId, "North", square), new(FarmId, "South", square)];
        context.AddRange(animals);
        context.AddRange(collars);
        context.AddRange(paddocks);
        await context.SaveChangesAsync();
        Animals = [.. animals.Select(a => a.Id)];
        Collars = [.. collars.Select(c => c.Id)];
        Paddocks = [.. paddocks.Select(p => p.Id)];
    }

    public ValueTask DisposeAsync()
    {
        Database.Dispose();
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    protected async Task SaveAsync(params object[] entities)
    {
        await using var context = Database.Context();
        context.AddRange(entities);
        await context.SaveChangesAsync(Cancellation);
    }

    protected async Task<DbUpdateException> RejectedAsync(params object[] entities) =>
        await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(entities));
}

public sealed class UniquenessRuleTests : FarmDatabaseTest
{
    [Theory]
    [InlineData("LV-0042")]
    [InlineData(" lv-0042 ")]
    [Trait("Rule", "BR-001")]
    public async Task A_duplicate_livestock_identifier_is_rejected(string identifier)
    {
        var error = await RejectedAsync(new Livestock(FarmId, identifier, LivestockType.Cattle));

        Assert.True(SqliteErrors.IsUniqueViolation(error));
    }

    [Fact]
    [Trait("Rule", "BR-001")]
    public async Task An_archived_identifier_cannot_be_reused()
    {
        await using (var context = Database.Context())
        {
            (await context.Livestock.SingleAsync(a => a.Id == Animals[0], Cancellation)).Archive(Now);
            await context.SaveChangesAsync(Cancellation);
        }

        var error = await RejectedAsync(new Livestock(FarmId, "LV-0042", LivestockType.Cattle));

        Assert.True(SqliteErrors.IsUniqueViolation(error));
    }

    [Theory]
    [InlineData("COL-1001")]
    [InlineData("  col-1001  ")]
    [Trait("Rule", "BR-002")]
    public async Task A_duplicate_device_identifier_is_rejected(string identifier)
    {
        var error = await RejectedAsync(new Device(FarmId, identifier));

        Assert.True(SqliteErrors.IsUniqueViolation(error));
    }

    [Fact]
    public async Task A_paddock_name_is_unique_ignoring_case()
    {
        var error = await RejectedAsync(new Paddock(FarmId, "NORTH", [new(0, 0), new(0, 1), new(1, 1)]));

        Assert.True(SqliteErrors.IsUniqueViolation(error));
    }
}

public sealed class AssignmentRuleTests : FarmDatabaseTest
{
    [Fact]
    [Trait("Rule", "BR-003")]
    public async Task An_animal_cannot_wear_two_collars_at_once()
    {
        await SaveAsync(new DeviceAssignment(Collars[0], Animals[0], Now));

        var error = await RejectedAsync(new DeviceAssignment(Collars[1], Animals[0], Now));

        Assert.True(SqliteErrors.IsUniqueViolation(error));
    }

    [Fact]
    [Trait("Rule", "BR-004")]
    public async Task A_collar_cannot_be_on_two_animals_at_once()
    {
        await SaveAsync(new DeviceAssignment(Collars[0], Animals[0], Now));

        var error = await RejectedAsync(new DeviceAssignment(Collars[0], Animals[1], Now));

        Assert.True(SqliteErrors.IsUniqueViolation(error));
    }

    [Fact]
    [Trait("Rule", "BR-003")]
    [Trait("Rule", "BR-004")]
    public async Task Ended_assignments_are_kept_and_do_not_block_new_ones()
    {
        var earlier = new DeviceAssignment(Collars[0], Animals[0], Now.AddDays(-2));
        earlier.End(Now.AddDays(-1));
        await SaveAsync(earlier);

        await SaveAsync(new DeviceAssignment(Collars[0], Animals[0], Now));

        await using var context = Database.Context();
        Assert.Equal(2, await context.DeviceAssignments.CountAsync(Cancellation));
        Assert.Equal(DateTimeKind.Utc,
            (await context.DeviceAssignments.FirstAsync(Cancellation)).StartedAt.Kind);
    }

    [Fact]
    [Trait("Rule", "BR-005")]
    public async Task An_animal_cannot_be_in_two_paddocks_but_a_paddock_holds_many()
    {
        await SaveAsync(
            new PaddockAssignment(Paddocks[0], Animals[0], Now),
            new PaddockAssignment(Paddocks[0], Animals[1], Now));

        var error = await RejectedAsync(new PaddockAssignment(Paddocks[1], Animals[0], Now));

        Assert.True(SqliteErrors.IsUniqueViolation(error));
    }

    [Fact]
    [Trait("Rule", "BR-010")]
    public async Task Only_one_unresolved_alert_of_a_type_exists_for_a_subject()
    {
        await SaveAsync(Alert.Offline(Collars[0], Now), Alert.BoundaryBreach(Animals[0], Now));

        Assert.True(SqliteErrors.IsUniqueViolation(await RejectedAsync(Alert.Offline(Collars[0], Now))));
        Assert.True(SqliteErrors.IsUniqueViolation(await RejectedAsync(Alert.BoundaryBreach(Animals[0], Now))));
        await SaveAsync(Alert.LowBattery(Collars[0], Now)); // another type is allowed
    }
}

public sealed class SchemaTests : FarmDatabaseTest
{
    [Fact]
    public async Task The_migration_matches_the_model_and_data_survives_reopening()
    {
        SqliteConnection.ClearAllPools();
        await using var context = Database.Context();

        Assert.False(context.Database.HasPendingModelChanges());
        Assert.Empty(await context.Database.GetPendingMigrationsAsync(Cancellation));
        Assert.Equal(2, await context.Livestock.CountAsync(Cancellation));
        Assert.Equal("wal",
            (await context.Database.SqlQueryRaw<string>("SELECT journal_mode AS Value FROM pragma_journal_mode")
                .ToListAsync(Cancellation)).Single());
    }

    [Fact]
    public async Task A_reference_to_a_missing_row_is_rejected()
    {
        var error = await RejectedAsync(new DeviceAssignment(999, Animals[0], Now));

        Assert.True(SqliteErrors.IsForeignKeyViolation(error));
    }

    [Fact]
    public async Task Deleting_an_animal_with_history_is_refused()
    {
        var past = new DeviceAssignment(Collars[0], Animals[0], Now.AddDays(-2));
        past.End(Now.AddDays(-1));
        await SaveAsync(past,
            new Telemetry(Collars[0], Animals[0], new(0, 0), 50, Now.AddDays(-2), Now.AddDays(-2)));
        await using var context = Database.Context();

        var error = await Assert.ThrowsAsync<SqliteException>(() =>
            context.Database.ExecuteSqlAsync($"DELETE FROM Livestock WHERE Id = {Animals[0]}", Cancellation));

        Assert.Equal(19, error.SqliteErrorCode);
        Assert.Equal(1, await context.Telemetry.CountAsync(Cancellation));
    }
}

public sealed class ConcurrencyTests : FarmDatabaseTest
{
    // No existence check on purpose: the database alone must refuse the second writer.
    private static Func<PastureTrackDbContext, CancellationToken, Task<bool>> Assign(long collar, long animal) =>
        async (context, token) =>
        {
            context.Add(new DeviceAssignment(collar, animal, Now));
            await context.SaveChangesAsync(token);
            return true;
        };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Rule", "BR-003")]
    [Trait("Rule", "BR-004")]
    public async Task Of_two_simultaneous_assignments_exactly_one_succeeds(bool sameAnimal)
    {
        var second = sameAnimal ? Assign(Collars[1], Animals[0]) : Assign(Collars[0], Animals[1]);
        using var together = new Barrier(2);

        var outcomes = await Task.WhenAll(new[] { Assign(Collars[0], Animals[0]), second }.Select(work => Task.Run(
            async () =>
            {
                together.SignalAndWait(Cancellation);
                return await Record.ExceptionAsync(() => Database.Runner().RunAsync(work, Cancellation));
            }, Cancellation)));

        var failure = Assert.Single(outcomes, o => o is not null);
        Assert.True(SqliteErrors.IsUniqueViolation(failure!));
        Assert.False(SqliteErrors.IsContention(failure!));
        await using var context = Database.Context();
        Assert.Equal(1, await context.DeviceAssignments.CountAsync(a => a.EndedAt == null, Cancellation));
    }

    [Fact]
    public async Task A_transaction_takes_the_write_lock_at_the_start_and_waiting_is_not_a_rule_violation()
    {
        await using var holder = Database.Context();
        await using var held = await holder.Database.BeginTransactionAsync(Cancellation); // nothing written yet
        await using var other = Database.Context(busyTimeoutSeconds: 1);

        var error = await Record.ExceptionAsync(() => other.Database.BeginTransactionAsync(Cancellation));

        Assert.NotNull(error);
        Assert.True(SqliteErrors.IsContention(error));
        Assert.False(SqliteErrors.IsUniqueViolation(error));
        Assert.Equal(2, await other.Livestock.CountAsync(Cancellation)); // readers are not blocked
    }

    [Fact]
    public async Task A_lock_released_in_time_lets_the_write_succeed_once()
    {
        await using var holder = Database.Context();
        var held = await holder.Database.BeginTransactionAsync(Cancellation);
        var write = Task.Run(
            () => Database.Runner(busyTimeoutSeconds: 1).RunAsync(Assign(Collars[0], Animals[0]), Cancellation),
            Cancellation);

        await Task.Delay(TimeSpan.FromMilliseconds(1300), Cancellation); // outlasts the first attempt
        await held.DisposeAsync();

        Assert.True(await write);
        await using var context = Database.Context();
        Assert.Equal(1, await context.DeviceAssignments.CountAsync(Cancellation));
    }

    [Fact]
    public async Task A_failure_after_saving_rolls_the_whole_transaction_back()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Database.Runner().RunAsync<bool>(
            async (context, token) =>
            {
                await Assign(Collars[0], Animals[0])(context, token);
                Assert.Equal(1, await context.DeviceAssignments.CountAsync(token)); // written, not committed
                throw new InvalidOperationException("After saving.");
            },
            Cancellation));

        await using var context = Database.Context();
        Assert.Equal(0, await context.DeviceAssignments.CountAsync(Cancellation));
    }

    [Fact]
    public async Task A_lock_held_too_long_is_reported_as_busy_and_nothing_is_written()
    {
        await using var holder = Database.Context();
        await using (await holder.Database.BeginTransactionAsync(Cancellation))
        {
            await Assert.ThrowsAsync<DatabaseBusyException>(() =>
                Database.Runner(busyTimeoutSeconds: 1).RunAsync(Assign(Collars[0], Animals[0]), Cancellation));
        }

        await using var context = Database.Context();
        Assert.Equal(0, await context.DeviceAssignments.CountAsync(Cancellation));
    }
}
