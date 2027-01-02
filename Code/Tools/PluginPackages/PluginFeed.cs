// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Net.Http.Json;
using System.Text.Json;

namespace Fluxion.PluginPackages;

/// <summary>A plugin that was found on nuget.org.</summary>
/// <param name="Id">What it is known by there, which is the plugin's own id.</param>
/// <param name="Web">The page that it names; empty where it names none.</param>
/// <param name="IsVerified">Whether nuget.org knows its owner by the beginning of its id.</param>
public sealed record FoundPlugin(string Id, string Version, string Name, string Author, string Description, string Web, long Downloads, bool IsVerified);

/// <summary>Finds plugins on nuget.org and fetches them. Nothing is asked before <see cref="Find"/> is called, and nothing is sent but the words that are looked for.
/// <code>
/// var feed = new PluginFeed(new HttpClient());
/// var found = await feed.Find("dialogue", stop);
/// var package = await feed.Fetch(found[0], "C:/Temp", stop);   // C:/Temp/acme.dialogue-1.4.0.fxpackage
/// </code></summary>
public sealed class PluginFeed(HttpClient web, string index = PluginFeed.NuGet)
{
    public const string NuGet = "https://api.nuget.org/v3/index.json";
    private const string SearchKind = "SearchQueryService", FilesKind = "PackageBaseAddress/3.0.0";
    private const int MostFound = 100;
    /// <summary>As large a package as is fetched.</summary>
    private const long MostBytes = 512L << 20;
    private static readonly TimeSpan LongestAnswer = TimeSpan.FromSeconds(20);

    private Dictionary<string, string>? _places;

    /// <summary>The plugins whose name, description or author has the words, the most used ones first; all of them for no words.</summary>
    /// <exception cref="PackageException">nuget.org did not answer, or not as expected.</exception>
    public Task<IReadOnlyList<FoundPlugin>> Find(string words, CancellationToken stop) => Asked(async stop =>
    {
        var asked = Uri.EscapeDataString($"{words.Trim()} tags:{NuGetPackage.Tag}".Trim());
        using var answer = await Get($"{await PlaceOf(SearchKind, stop)}?q={asked}&take={MostFound}&prerelease=true&semVerLevel=2.0.0", stop);
        // The search of nuget.org also finds what only comes near the tag.
        return (IReadOnlyList<FoundPlugin>)[.. answer.RootElement.GetProperty("data").EnumerateArray().Where(IsPlugin).Select(Read).OrderByDescending(static plugin => plugin.Downloads)];
    }, stop);

    /// <summary>Fetches a plugin's package.</summary>
    /// <param name="into">The folder that it is written to.</param>
    /// <param name="heard">Is told how much of it is here, from 0 to 1, where that is known.</param>
    /// <returns>The <c>.fxpackage</c>.</returns>
    /// <exception cref="PackageException">It could not be fetched, or is no plugin.</exception>
    public Task<string> Fetch(FoundPlugin plugin, string into, CancellationToken stop, Action<float>? heard = null) => Asked(async stop =>
    {
        // Names there are written small, and a version without what follows a plus.
        var (id, version) = (Uri.EscapeDataString(plugin.Id.ToLowerInvariant()), Uri.EscapeDataString(plugin.Version.Split('+')[0].ToLowerInvariant()));
        var file = Path.Combine(Directory.CreateDirectory(into).FullName, $"{id}.{version}{NuGetPackage.Extension}");
        try
        {
            using (var answer = await web.GetAsync($"{(await PlaceOf(FilesKind, stop)).TrimEnd('/')}/{id}/{version}/{id}.{version}{NuGetPackage.Extension}", HttpCompletionOption.ResponseHeadersRead, stop))
            {
                answer.EnsureSuccessStatusCode();
                await using var from = await answer.Content.ReadAsStreamAsync(stop);
                await using var to = File.Create(file);
                await Copy(from, to, answer.Content.Headers.ContentLength, heard, stop);
            }
            return NuGetPackage.TakeOut(file, into);
        }
        finally { File.Delete(file); }
    }, stop, isLong: true);

    private static async Task Copy(Stream from, Stream to, long? size, Action<float>? heard, CancellationToken stop)
    {
        var (part, done) = (new byte[1 << 16], 0L);
        while (await from.ReadAsync(part, stop) is > 0 and var read)
        {
            if ((done += read) > MostBytes) throw new PackageException($"The package is larger than {MostBytes >> 20} MB.");
            await to.WriteAsync(part.AsMemory(0, read), stop);
            if (size is > 0) heard?.Invoke(Math.Min(1, (float)done / size.Value));
        }
    }

    private static bool IsPlugin(JsonElement found) => found.TryGetProperty("tags", out var tags)
        && (tags.ValueKind == JsonValueKind.Array ? tags.EnumerateArray().Select(static tag => tag.GetString()) : (tags.GetString() ?? "").Split(' ', ',')).Contains(NuGetPackage.Tag, StringComparer.OrdinalIgnoreCase);

    private static FoundPlugin Read(JsonElement found)
    {
        string Word(string name) => found.TryGetProperty(name, out var value) ? value.ValueKind switch { JsonValueKind.String => value.GetString()!, JsonValueKind.Array => string.Join(", ", value.EnumerateArray().Select(static one => one.GetString())), _ => "" } : "";
        var (id, name, address) = (Word("id"), Word("title"), Word("projectUrl"));
        // An address from there is opened by a click, so only one of a page is taken.
        return new(id, Word("version"), name.Length > 0 ? name : id, Word("authors"), Word("description"), Uri.TryCreate(address, UriKind.Absolute, out var page) && page.Scheme is "https" or "http" ? address : "",
            found.TryGetProperty("totalDownloads", out var downloads) && downloads.TryGetInt64(out var count) ? count : 0, found.TryGetProperty("verified", out var verified) && verified.ValueKind == JsonValueKind.True);
    }

    /// <summary>Where the feed has one of its services, as its first page says.</summary>
    private async Task<string> PlaceOf(string kind, CancellationToken stop)
    {
        if (_places is null)
        {
            using var page = await Get(index, stop);
            _places = page.RootElement.GetProperty("resources").EnumerateArray().Select(static each => (Kind: each.GetProperty("@type").GetString()!, Place: each.GetProperty("@id").GetString()!))
                .DistinctBy(static each => each.Kind).ToDictionary(static each => each.Kind, static each => each.Place);
        }
        return _places[kind];
    }

    private async Task<JsonDocument> Get(string address, CancellationToken stop) => await web.GetFromJsonAsync<JsonDocument>(address, stop) ?? throw new JsonException("it is empty");

    /// <summary>Asks, and says in a sentence what went wrong.</summary>
    private static async Task<T> Asked<T>(Func<CancellationToken, Task<T>> ask, CancellationToken stop, bool isLong = false)
    {
        using var late = CancellationTokenSource.CreateLinkedTokenSource(stop);
        if (!isLong) late.CancelAfter(LongestAnswer);
        try { return await ask(late.Token); }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new PackageException("nuget.org did not answer in time."); }
        catch (HttpRequestException wrong) { throw new PackageException(wrong.StatusCode is { } code ? $"nuget.org answered with the error {(int)code}." : "nuget.org cannot be reached. Check the internet connection.", wrong); }
        catch (Exception wrong) when (wrong is JsonException or KeyNotFoundException or InvalidOperationException) { throw new PackageException("nuget.org answered otherwise than expected.", wrong); }
    }
}
