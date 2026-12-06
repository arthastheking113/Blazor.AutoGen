using Blazor.AutoGen;

namespace TestClient;

// [RemoteException]: thrown on the server, thrown again as itself by the client.
[RemoteException(StatusCode = 409)]
public class OrderConflictException(string message) : Exception(message);

// Marked itself: arrives as itself, with its own status.
[RemoteException(StatusCode = 423)]
public sealed class OrderLockedException(string message) : OrderConflictException(message);

// Not marked: arrives as its marked base type.
public sealed class OrderRaceException(string message) : OrderConflictException(message);

public static class Faults
{
    [RemoteException] // default status: 400
    public sealed class NestedException(string message) : Exception(message);
}

[Remote("api/faults")]
public interface IFaultService
{
    Task ConflictAsync(string message);
    Task<int> LockedAsync();
    Task RaceAsync();
    Task NestedAsync();
    Task<int> PlainAsync();
    Task<int> GetConflictAsync(int id); // a GET: query endpoints catch them too
    Task<RemoteFile> FileAsync();       // a file whose stream throws before anything is written
    IAsyncEnumerable<int> ItemsFirstAsync(); // throws before its first item
    IAsyncEnumerable<int> ItemsLaterAsync(); // throws after an item was written (not yet flushed)
    Task<Faulty> ResultAsync();              // throws while its result is written
}

public sealed class Faulty
{
    public int Value => throw new OrderConflictException("getter");
}
