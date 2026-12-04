using Blazor.AutoGen;

namespace TestClient;

public enum Shade { Red, Green, Blue }

[Flags]
public enum Access { None = 0, Read = 1, Write = 2 }

public record Item(string Name, int Quantity);
public record ItemPatch(string? Name, int? Quantity);

public record Scalars(string Text, bool Flag, char Letter, sbyte S8, byte U8, short S16, ushort U16, int S32, uint U32,
    long S64, ulong U64, float F32, double F64, decimal Money);

public record Times(Guid Id, DateTime Local, DateTime Utc, DateTime Unspecified, DateTimeOffset Offset, DateOnly Day,
    TimeOnly Time, TimeSpan Span, Shade Shade, Access Access, string Kinds);

public record Optionals(int? Number, string? Text, Shade? Shade, DateOnly? Day);

public record Collections(int[] Ids, List<string> Names, Shade[] Shades, Guid[] Keys);

// Every method is a GET unless it says otherwise; parameters travel in the query string.
[Remote("api/items", Method = RemoteHttpMethod.Get)]
public interface IItemsService
{
    Task<Scalars> ScalarsAsync(string text, bool flag, char letter, sbyte s8, byte u8, short s16, ushort u16, int s32, uint u32,
        long s64, ulong u64, float f32, double f64, decimal money);

    Task<Times> TimesAsync(Guid id, DateTime local, DateTime utc, DateTime unspecified, DateTimeOffset offset, DateOnly day,
        TimeOnly time, TimeSpan span, Shade shade, Access access);

    Task<Optionals> OptionalsAsync(int? number, string? text, Shade? shade, DateOnly? day);

    Task<Collections> CollectionsAsync(int[] ids, List<string> names, IEnumerable<Shade> shades, IReadOnlyList<Guid> keys);

    // Nullable collections: null and empty stay apart (except for strings, where an empty one arrives as null).
    Task<string> NullableCollectionsAsync(int[]? ids, List<Shade>? shades, string[]? names);

    Task<int> CountAsync();

    Task<string> WaitAsync(string text, CancellationToken cancellationToken);

    // One route, four methods.
    [Remote(RemoteHttpMethod.Get, "item")] Task<string> GetAsync(int id);
    [Remote(RemoteHttpMethod.Delete, "item")] Task<bool> DeleteAsync(int id);
    [Remote(RemoteHttpMethod.Put, "item")] Task<string> PutAsync(int id, Item item);
    [Remote(RemoteHttpMethod.Patch, "item")] Task<string> PatchAsync(int id, ItemPatch patch);

    [Remote(Method = RemoteHttpMethod.Post)] Task<string> CreateAsync(Item item); // overrides the interface's GET
    [Remote(RemoteHttpMethod.Delete, "all")] Task ClearAsync();                    // no result: 204

    // Overloads keep their suffixed routes as GETs too.
    Task<string> FindAsync(string name);                                           // GET api/items/FindAsync-name
    Task<string> FindAsync(int id, int page);                                      // GET api/items/FindAsync-id-page

    Task<string> KeywordsAsync(string @class, int @event, bool @default);          // query names without the '@'

    Task<int> HangAsync(CancellationToken cancellationToken);                      // never answers: for cancellation
}

// [Authorize] on GET and DELETE endpoints, like on POST ones.
[Remote("api/secure-items")]
public interface ISecureItems
{
    [Remote(RemoteHttpMethod.Get), Microsoft.AspNetCore.Authorization.Authorize]
    Task<string> MineAsync(int id);

    [Remote(RemoteHttpMethod.Delete), Microsoft.AspNetCore.Authorization.Authorize(Roles = "admin")]
    Task<bool> DropAsync(int id);

    [Remote(RemoteHttpMethod.Get)]
    Task<string> PublicAsync();
}
