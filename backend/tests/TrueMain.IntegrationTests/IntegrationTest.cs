namespace TrueMain.IntegrationTests;

/// <summary>
/// Base of an integration test class that runs against the shared Postgres container: xUnit
/// builds one instance per test, so the reset in <see cref="InitializeAsync"/> hands every test
/// an empty database. Derived classes still carry <c>[Collection(IntegrationCollection.Name)]</c>,
/// which is what serialises those resets across classes.
/// </summary>
public abstract class PostgresIntegrationTest(PostgresFixture postgres) : IAsyncLifetime
{
    protected PostgresFixture Postgres { get; } = postgres;

    public virtual async ValueTask InitializeAsync() => await Postgres.ResetDatabaseAsync();

    public virtual ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>
/// <see cref="PostgresIntegrationTest"/> for a class that also reads or writes the Mongo
/// container: both stores are reset before every test.
/// </summary>
public abstract class PostgresMongoIntegrationTest(PostgresFixture postgres, MongoFixture mongo)
    : PostgresIntegrationTest(postgres)
{
    protected MongoFixture Mongo { get; } = mongo;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await Mongo.ResetAsync();
    }
}

/// <summary>
/// Base of an integration test class whose subject only touches the Mongo container: its
/// collections are reset before every test, and Postgres is left as the previous test left it.
/// </summary>
public abstract class MongoIntegrationTest(MongoFixture mongo) : IAsyncLifetime
{
    protected MongoFixture Mongo { get; } = mongo;

    public virtual async ValueTask InitializeAsync() => await Mongo.ResetAsync();

    public virtual ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
