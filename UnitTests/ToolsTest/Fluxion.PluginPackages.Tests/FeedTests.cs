// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Net;
using static Fluxion.PluginPackages.Tests.Trial;

namespace Fluxion.PluginPackages.Tests;

/// <summary>Plugins that are found on nuget.org and fetched from there, of which a stand-in answers: no test asks the network.</summary>
internal static class FeedTests
{
    private const string Index = """
        { "version": "3.0.0", "resources": [
          { "@id": "https://feed.example/query", "@type": "SearchQueryService" }, { "@id": "https://feed.example/files/", "@type": "PackageBaseAddress/3.0.0" } ] }
        """;
    private const string Found = """
        { "totalHits": 3, "data": [
          { "id": "Other.Dialogue", "version": "2.0.0", "description": "Not one of ours.", "authors": ["Other"], "tags": ["fluxion", "plugin"], "totalDownloads": 900000 },
          { "id": "acme.small", "version": "0.1.0", "description": "Small.", "authors": "Acme", "tags": ["fluxion-plugin"], "totalDownloads": 3, "projectUrl": "file:///C:/Windows" },
          { "id": "acme.dialogue", "version": "1.2.0+build", "title": "Dialogue", "description": "People talk.", "authors": ["Acme", "Sons"], "tags": ["fluxion-plugin"], "totalDownloads": 41, "verified": true, "projectUrl": "https://acme.example" } ] }
        """;

    /// <summary>Answers by the address, and keeps what was asked.</summary>
    private sealed class Answers(Func<string, HttpContent?> answer) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
        {
            Asked.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(answer(Asked[^1]) is { } content ? new HttpResponseMessage(HttpStatusCode.OK) { Content = content } : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    public static void FindsAndFetches()
    {
        var package = Packed(Plugin().Folder);
        var inNuGet = NuGetPackage.Make(package);
        var answers = new Answers(address => address.EndsWith("index.json") ? new StringContent(Index) : address.Contains("/query?") ? new StringContent(Found)
            : address == "https://feed.example/files/acme.dialogue/1.2.0/acme.dialogue.1.2.0.nupkg" ? new ByteArrayContent(File.ReadAllBytes(inNuGet)) : null);
        var feed = new PluginFeed(new HttpClient(answers), "https://feed.example/index.json");
        Check(answers.Asked.Count == 0, "nothing is asked before somebody looks");
        var found = feed.Find("people & talk", default).GetAwaiter().GetResult();
        Check(found is [{ Id: "acme.dialogue", Name: "Dialogue", Author: "Acme, Sons", IsVerified: true, Web: "https://acme.example" }, { Id: "acme.small", Name: "acme.small", Web: "" }],
            "the plugins alone, the most used first, and no address but that of a page: " + string.Join("\n", found));
        Check(answers.Asked[1].Contains("people%20%26%20talk%20tags%3Afluxion-plugin"), "the words are asked for: " + answers.Asked[1]);
        var folder = NewFolder("fetched");
        var heard = 0f;
        var fetched = feed.Fetch(found[0], folder, default, part => heard = part).GetAwaiter().GetResult();
        Check(File.ReadAllBytes(fetched).AsSpan().SequenceEqual(File.ReadAllBytes(package)) && Directory.GetFiles(folder).Length == 1 && heard == 1, "its package is fetched, and nothing else is left");
        Refused(() => feed.Fetch(found[1], folder, default).GetAwaiter().GetResult(), "one that is not there");
        Refused(() => new PluginFeed(new HttpClient(new Answers(static _ => new StringContent("<html>")))).Find("", default).GetAwaiter().GetResult(), "an answer that is none");
    }
}
