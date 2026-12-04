using System;
using System.IO;

namespace Blazor.AutoGen
{
    /// <summary>
    /// A file a remote method returns: the bytes, with the file name and content type that travel in the response's
    /// Content-Disposition and Content-Type headers. Return <c>Task&lt;RemoteFile&gt;</c> (or <c>Task&lt;RemoteFile?&gt;</c>)
    /// instead of <c>Task&lt;Stream&gt;</c> when the caller needs them. Disposing it disposes <see cref="Content"/>, and on
    /// the client ends the response, so dispose it.
    /// </summary>
    /// <example>
    /// <code>
    /// public async Task&lt;RemoteFile&gt; ExportAsync(int year) =>
    ///     new(await BuildCsvAsync(year), $"report-{year}.csv", "text/csv");
    /// </code>
    /// </example>
    public sealed class RemoteFile : IDisposable
#if NET8_0_OR_GREATER
        , IAsyncDisposable
#endif
    {
        /// <param name="content">The bytes. The server sends it from its current position and disposes it.</param>
        /// <param name="fileName">The file name, without a path. Null sends none.</param>
        /// <param name="contentType">The media type. Null sends application/octet-stream.</param>
        /// <param name="length">The size in bytes, when known. On the server, a seekable stream's remaining length is
        /// used instead; for a stream that can't seek it is sent as Content-Length, so it must be exact.</param>
        public RemoteFile(Stream content, string? fileName = null, string? contentType = null, long? length = null)
        {
            Content = content ?? throw new ArgumentNullException(nameof(content));
            FileName = fileName;
            ContentType = contentType;
            Length = length is null or >= 0 ? length : throw new ArgumentOutOfRangeException(nameof(length), length, "A file's length can't be negative.");
        }

        /// <summary>The bytes. On the client, the response body, read as it arrives.</summary>
        public Stream Content { get; }

        /// <summary>The file name from Content-Disposition (the UTF-8 <c>filename*</c> form when present), or null.</summary>
        public string? FileName { get; }

        /// <summary>The Content-Type, or null when none was given.</summary>
        public string? ContentType { get; }

        /// <summary>The size in bytes (Content-Length), or null when unknown.</summary>
        public long? Length { get; }

        /// <summary>Disposes <see cref="Content"/>.</summary>
        public void Dispose() => Content.Dispose();

#if NET8_0_OR_GREATER
        /// <summary>Disposes <see cref="Content"/>.</summary>
        public System.Threading.Tasks.ValueTask DisposeAsync() => Content.DisposeAsync();
#endif
    }
}
