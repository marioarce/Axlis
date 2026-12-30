using System.Text.Json;
using System.Text.RegularExpressions;
using Axlis.ORM.GraphQL.Transport;
using Axlis.ORM.Transport;
using Microsoft.Extensions.Options;

namespace Axlis.ORM.GraphQL.Tests;

/// <summary>Tests for the variables that the service sends with its queries.</summary>
public sealed class QueryVariablesTests
{
    private const string Path = "/sitecore/content/\"home\"";

    /// <summary>The calls that send a query.</summary>
    public static TheoryData<string> Calls => new() { "path", "id", "flat", "batch", "children" };

    /// <summary>The configured language is sent with every query.</summary>
    [Theory]
    [MemberData(nameof(Calls))]
    public async Task Request_SendsConfiguredLanguage(string call)
    {
        var request = await SendAsync(call, new AxlisGraphQLOptions { Language = "da-DK" });

        Assert.Equal("da-DK", Variables(request).GetProperty("language").GetString());
        Assert.DoesNotContain("\"en\"", request.Query);
    }

    /// <summary>Without a language, or with an empty one, items are fetched in English as before.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public async Task Request_WithoutLanguage_SendsEnglish(string? language)
    {
        var options = new AxlisGraphQLOptions();
        if (language != null)
        {
            options.Language = language;
        }

        var request = await SendAsync("path", options);

        Assert.Equal("en", Variables(request).GetProperty("language").GetString());
    }

    /// <summary>Experience Edge does not allow literals in a query that has variables.</summary>
    [Theory]
    [MemberData(nameof(Calls))]
    public async Task Query_HasNoLiteralArguments(string call)
    {
        var request = await SendAsync(call, new AxlisGraphQLOptions());

        Assert.Empty(Regex.Matches(request.Query, @"(?<=[(,]\s*)\w+\s*:\s*[^$\s]").Select(m => m.Value));
        Assert.DoesNotContain("\"", request.Query);
    }

    /// <summary>The address of a link is only in its <c>jsonValue</c>.</summary>
    [Theory]
    [MemberData(nameof(Calls))]
    public async Task Query_AsksForTheJsonValueOfLinks(string call)
    {
        var request = await SendAsync(call, new AxlisGraphQLOptions());

        var links = Regex.Matches(request.Query, @"\.\.\. on LinkField \{[^}]*").Select(match => match.Value).ToList();
        Assert.NotEmpty(links);
        Assert.All(links, link => Assert.Matches(@"\n\s*jsonValue\s", link));
    }

    /// <summary>The query declares exactly the variables that are used and sent. Servers reject anything else.</summary>
    [Theory]
    [MemberData(nameof(Calls))]
    public async Task Query_DeclaresTheVariablesThatAreUsedAndSent(string call)
    {
        var request = await SendAsync(call, new AxlisGraphQLOptions());

        var bodyStart = request.Query.IndexOf('{');
        var declared = Names(request.Query[..bodyStart]);
        Assert.Equal(declared, Names(request.Query[bodyStart..]));
        Assert.Equal(declared, Variables(request).EnumerateObject().Select(p => p.Name).Order());
    }

    /// <summary>Paths are sent as they are, so they need no escaping.</summary>
    [Fact]
    public async Task Batch_SendsPathsAsVariables()
    {
        var request = await SendAsync("batch", new AxlisGraphQLOptions());

        Assert.Equal(Path, Variables(request).GetProperty("path0").GetString());
        Assert.Equal("/second", Variables(request).GetProperty("path1").GetString());
    }

    private static List<string> Names(string text)
        => Regex.Matches(text, @"\$(\w+)").Select(m => m.Groups[1].Value).Distinct().Order().ToList();

    private static JsonElement Variables(GraphQLTransportRequest request)
        => JsonSerializer.SerializeToElement(request.Variables);

    private static async Task<GraphQLTransportRequest> SendAsync(string call, AxlisGraphQLOptions options)
    {
        var transport = new RecordingTransport();
        var service = new SitecoreService(transport, Options.Create(options));
        Task sending = call switch
        {
            "path" => service.GetItemByPathAsync(Path),
            "id" => service.GetItemByIdAsync("{110D559F-DEA5-42EA-9C1C-8A5DF7E70EF9}"),
            "flat" => service.GetItemFlatAsync(Path),
            "batch" => service.GetItemsByPathsAsync(new[] { Path, "/second" }),
            "children" => service.GetChildrenPageAsync(Path, "cursor"),
            _ => throw new ArgumentOutOfRangeException(nameof(call))
        };
        await sending;
        return Assert.Single(transport.Requests);
    }

    private sealed class RecordingTransport : IGraphQLTransport, IGraphQLTransportFactory
    {
        public List<GraphQLTransportRequest> Requests { get; } = new();

        public IGraphQLTransport Create(string? siteKey = null) => this;

        public Task<TResponse?> ExecuteAsync<TResponse>(GraphQLTransportRequest request, CancellationToken ct = default)
        {
            Requests.Add(request);
            return Task.FromResult<TResponse?>(default);
        }
    }
}
