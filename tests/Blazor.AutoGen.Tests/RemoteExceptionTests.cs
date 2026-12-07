using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TestClient;
using Xunit;
using static Blazor.AutoGen.Tests.TestApp;

namespace Blazor.AutoGen.Tests;

public class FaultService : IFaultService
{
    public Task ConflictAsync(string message) => throw new OrderConflictException(message);
    public Task<int> LockedAsync() => throw new OrderLockedException("locked");
    public Task RaceAsync() => throw new OrderRaceException("race");
    public Task NestedAsync() => throw new Faults.NestedException("nested");
    public Task<int> PlainAsync() => throw new InvalidOperationException("secret detail");
    public Task<int> GetConflictAsync(int id) => throw new OrderConflictException($"order {id}");
    public Task<RemoteFile> FileAsync() => Task.FromResult(new RemoteFile(new Failing(), "a.txt", "text/plain", 100));
    public Task<Faulty> ResultAsync() => Task.FromResult(new Faulty());

    public async IAsyncEnumerable<int> ItemsFirstAsync()
    {
        await Task.Yield();
        throw new OrderConflictException("no items");
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }

    // Never waits: the second MoveNextAsync fails synchronously, with "[1" written to the response but not flushed.
#pragma warning disable CS1998
    public async IAsyncEnumerable<int> ItemsLaterAsync()
    {
        yield return 1;
        throw new OrderConflictException("later");
    }
#pragma warning restore CS1998

    // Seekable with a length, so the endpoint sets Content-Length before the first read throws.
    private sealed class Failing : MemoryStream
    {
        public Failing() : base(new byte[100]) { }
        public override int Read(byte[] buffer, int offset, int count) => throw new OrderConflictException("gone");
        public override int Read(Span<byte> buffer) => throw new OrderConflictException("gone");
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => throw new OrderConflictException("gone");
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => throw new OrderConflictException("gone");
    }
}

/// <summary>[RemoteException] types reach the client as themselves; everything else stays a 500 without details.</summary>
public sealed class RemoteExceptionTests : IAsyncLifetime
{
    private WebApplication _app = null!;

    public async Task InitializeAsync() => _app = await StartAsync();
    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task A_marked_exception_is_thrown_again_with_its_message()
    {
        var e = await Assert.ThrowsAsync<OrderConflictException>(() => _app.Client<IFaultService>().ConflictAsync("taken: \"A-1\" ü"));
        Assert.Equal("taken: \"A-1\" ü", e.Message);
    }

    [Fact]
    public async Task The_most_derived_marked_type_wins()
    {
        var client = _app.Client<IFaultService>();
        Assert.IsType<OrderLockedException>(await Assert.ThrowsAnyAsync<Exception>(() => client.LockedAsync()));
        // Not marked itself: its marked base, with its message.
        var race = await Assert.ThrowsAnyAsync<Exception>(() => client.RaceAsync());
        Assert.IsType<OrderConflictException>(race);
        Assert.Equal("race", race.Message);
        Assert.IsType<Faults.NestedException>(await Assert.ThrowsAnyAsync<Exception>(() => client.NestedAsync()));
        Assert.Equal("order 7", (await Assert.ThrowsAsync<OrderConflictException>(() => client.GetConflictAsync(7))).Message);
    }

    [Fact]
    public async Task A_file_whose_stream_throws_before_writing_is_problem_details_not_a_download()
    {
        Assert.Equal("gone", (await Assert.ThrowsAsync<OrderConflictException>(() => _app.Client<IFaultService>().FileAsync())).Message);
        var response = await _app.GetTestClient().PostAsJsonAsync("/api/faults/FileAsync", new Dictionary<string, string>());
        Assert.Equal(409, (int)response.StatusCode);
        Assert.Null(response.Content.Headers.ContentDisposition);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(body.Length, response.Content.Headers.ContentLength ?? body.Length);
        Assert.Contains("\"exception\"", body);
    }

    [Fact]
    public async Task A_stream_that_throws_before_its_first_item_is_thrown_again()
    {
        var e = await Assert.ThrowsAsync<OrderConflictException>(async () => { await foreach (var _ in _app.Client<IFaultService>().ItemsFirstAsync()) { } });
        Assert.Equal("no items", e.Message);
    }

    // Something is already written (not yet flushed): problem details after it would be a corrupt body, so it's left alone.
    [Theory]
    [InlineData("ItemsLaterAsync")]
    [InlineData("ResultAsync")]
    public async Task An_exception_after_the_body_began_is_not_problem_details(string method)
    {
        try
        {
            var response = await _app.GetTestClient().PostAsJsonAsync($"/api/faults/{method}", new Dictionary<string, string>());
            Assert.NotEqual(409, (int)response.StatusCode);
            Assert.DoesNotContain("\"exception\"", await response.Content.ReadAsStringAsync());
        }
        catch (Exception e) when (e is not Xunit.Sdk.XunitException) { } // the host aborts the response: also fine
    }

    // A content type set before the endpoint doesn't hide the exception, nor make a partial body look unwritten.
    [Fact]
    public async Task A_content_type_set_by_middleware_changes_nothing()
    {
        await using var app = await StartAsync(pipeline: a => a.Use((context, next) =>
        {
            context.Response.ContentType = "application/json; charset=utf-8";
            return next(context);
        }));
        Assert.Equal("m", (await Assert.ThrowsAsync<OrderConflictException>(() => app.Client<IFaultService>().ConflictAsync("m"))).Message);
        try
        {
            var response = await app.GetTestClient().PostAsJsonAsync("/api/faults/ResultAsync", new Dictionary<string, string>());
            Assert.NotEqual(409, (int)response.StatusCode);
        }
        catch (Exception e) when (e is not Xunit.Sdk.XunitException) { } // the host aborts the response: also fine
    }

    [Fact]
    public async Task Unmarked_exceptions_stay_a_500_without_details()
    {
        var e = await Assert.ThrowsAsync<HttpRequestException>(() => _app.Client<IFaultService>().PlainAsync());
        Assert.Equal(HttpStatusCode.InternalServerError, e.StatusCode);
        Assert.DoesNotContain("secret", e.Message);
    }

    [Fact]
    public async Task Filters_see_the_rebuilt_exception()
    {
        using var services = _app.ClientServices(s => s.AddScoped<IRemoteCallFilter, Spy>());
        var e = await Assert.ThrowsAsync<OrderLockedException>(() => services.GetRequiredService<IFaultService>().LockedAsync());
        Assert.Same(e, services.GetRequiredService<IRemoteCallFilter>() is Spy spy ? spy.Seen : null);
    }

    [Theory]
    [InlineData("ConflictAsync", 409, "TestClient.OrderConflictException")]
    [InlineData("LockedAsync", 423, "TestClient.OrderLockedException")]
    [InlineData("NestedAsync", 400, "TestClient.Faults.NestedException")]
    public async Task The_wire_answer_is_problem_details_with_the_status_message_and_name(string method, int status, string name)
    {
        var http = _app.GetTestClient();
        var response = await http.PostAsJsonAsync($"/api/faults/{method}", method == "ConflictAsync" ? new Dictionary<string, string> { ["message"] = "m" } : new Dictionary<string, string>());
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(name, body.RootElement.GetProperty("exception").GetString());
        Assert.Equal(status, body.RootElement.GetProperty("status").GetInt32());
        Assert.False(body.RootElement.TryGetProperty("stackTrace", out _));
    }

    private sealed class Spy : IRemoteCallFilter
    {
        public Exception? Seen;

        public async Task<object?> InvokeAsync(RemoteCallContext context, RemoteCallDelegate next)
        {
            try { return await next(context); }
            catch (Exception e) { Seen = e; throw; }
        }
    }
}
