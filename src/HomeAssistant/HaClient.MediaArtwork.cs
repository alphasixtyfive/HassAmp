using System.Net;

namespace HassAmp.HomeAssistant;

public sealed partial class HaClient
{
    private const int MaximumBytes = 5 * 1024 * 1024;

    public async Task<byte[]> DownloadMediaArtworkAsync(string artwork, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(7));
        var token = deadline.Token;
        var server = _http.BaseAddress!;
        if (!Uri.TryCreate(server, artwork, out var address) || !CanLoadArtwork(server, address))
            throw new InvalidDataException("The media artwork URL is unsupported.");

        for (var redirects = 0; ; redirects++)
        {
            using var request = ServerAddress.SameOrigin(server, address)
                ? Authorized(HttpMethod.Get, address.AbsoluteUri) : new HttpRequestMessage(HttpMethod.Get, address);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
                .ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
                or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            {
                if (redirects >= 2 || response.Headers.Location is not { } location ||
                    !Uri.TryCreate(address, location, out var next) || !CanLoadArtwork(server, next) ||
                    address.Scheme == Uri.UriSchemeHttps && next.Scheme != Uri.UriSchemeHttps)
                    throw new InvalidDataException("The media artwork redirect is unsupported.");
                address = next;
                continue;
            }

            response.EnsureSuccessStatusCode();
            var bytes = await ReadImageBytesAsync(response, token).ConfigureAwait(false);
            if (!IsSupportedImage(bytes) && !IsWebp(bytes))
                throw new InvalidDataException("Home Assistant did not return supported media artwork.");
            return bytes;
        }
    }

    private static bool CanLoadArtwork(Uri server, Uri address) =>
        string.IsNullOrEmpty(address.UserInfo) &&
        (address.Scheme == Uri.UriSchemeHttps ||
         (address.Scheme == Uri.UriSchemeHttp && server.Scheme == Uri.UriSchemeHttp &&
          string.Equals(server.IdnHost, address.IdnHost, StringComparison.OrdinalIgnoreCase)));

    private static bool IsWebp(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 12 && bytes.StartsWith("RIFF"u8) && bytes[8..].StartsWith("WEBP"u8);

    private static async Task<byte[]> ReadImageBytesAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.Content.Headers.ContentLength > MaximumBytes)
            throw new InvalidDataException("Image is too large.");
        await using var source = await response.Content.ReadAsStreamAsync(ct);
        using var bytes = new MemoryStream();
        var buffer = new byte[8192];
        int count;
        while ((count = await source.ReadAsync(buffer, ct)) != 0)
        {
            if (bytes.Length + count > MaximumBytes) throw new InvalidDataException("Image is too large.");
            bytes.Write(buffer, 0, count);
        }
        return bytes.ToArray();
    }

    private static bool IsSupportedImage(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ||
        bytes.StartsWith(new byte[] { 255, 216, 255 }) || bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8);
}
