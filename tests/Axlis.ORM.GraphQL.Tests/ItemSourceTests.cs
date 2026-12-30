using System.Collections.Concurrent;
using System.Text.Json;
using Axlis.ORM.GraphQL.Transport;
using Axlis.ORM.Services;
using Axlis.ORM.Transport;
using Microsoft.Extensions.Options;

namespace Axlis.ORM.GraphQL.Tests;

/// <summary>Tests for <see cref="SitecoreService"/> as an <see cref="IItemSource"/>.</summary>
public sealed class ItemSourceTests
{
    private readonly EchoTransport _transport = new();

    /// <summary>Empty parts come from the options, and the rest of the request is kept.</summary>
    [Theory]
    [InlineData(null, "da-DK")]
    [InlineData(" ", "da-DK")]
    [InlineData(" en ", "en")]
    public void Resolve_FillsInTheLanguage(string? language, string expected)
    {
        var resolved = BuildSource().Resolve(new ItemRequest("/home") { Language = language, Shape = ItemShape.Flat });

        Assert.Equal(expected, resolved.Language);
        Assert.Equal("/home", resolved.IdOrPath);
        Assert.Equal(ItemShape.Flat, resolved.Shape);
    }

    /// <summary>A part that the source cannot use is an error with its name, in every method.</summary>
    [Theory]
    [InlineData("Site")]
    [InlineData("Database")]
    [InlineData("Version")]
    public async Task UnsupportedPart_Throws(string part)
    {
        IItemSource source = BuildSource();
        var request = part switch
        {
            "Site" => new ItemRequest("/home") { Site = "main" },
            "Database" => new ItemRequest("/home") { Database = "web" },
            _ => new ItemRequest("/home") { Version = 2 }
        };

        var exception = Assert.Throws<NotSupportedException>(() => source.Resolve(request));

        Assert.Equal($"The graphql source does not support {part}.", exception.Message);
        await Assert.ThrowsAsync<NotSupportedException>(() => source.GetItemAsync(request));
        await Assert.ThrowsAsync<NotSupportedException>(() => source.GetItemsAsync([request]));
        await Assert.ThrowsAsync<NotSupportedException>(() => source.GetChildrenAsync(request, null));
        Assert.Empty(_transport.Requests);
    }

    /// <summary>Results have the order of the requests, although each query has one language and one shape.</summary>
    [Fact]
    public async Task GetItemsAsync_MixedRequests_KeepsTheOrder()
    {
        ItemRequest[] requests =
        [
            new("/a"),
            new("/b") { Language = "en" },
            new("/missing"),
            new("/a") { Language = "en" },
            new("/a") { Shape = ItemShape.Flat },
            new("/c") { Language = "DA-dk" },
            new("/a")
        ];

        var items = await BuildSource().GetItemsAsync(requests);

        Assert.Equal(
            ["/a da-DK", "/b en", null, "/a en", "/a da-DK", "/c da-DK", "/a da-DK"],
            items.Select(item => item?.Name));
        Assert.Equal(4, _transport.Requests.Count);
    }

    /// <summary>A batch of flat items does not ask for children, and has no variable that it does not use.</summary>
    [Fact]
    public async Task GetItemsAsync_FlatItems_AsksForNoChildren()
    {
        await BuildSource().GetItemsAsync(
            [new("/a") { Shape = ItemShape.Flat }, new("/b") { Shape = ItemShape.Flat }]);

        var request = Assert.Single(_transport.Requests);
        Assert.DoesNotContain("children (", request.Query, StringComparison.Ordinal);
        Assert.Equal(["idFormat", "language", "path0", "path1"], Variables(request).Keys.Order());
    }

    /// <summary>Children are loaded in the language of the request.</summary>
    [Fact]
    public async Task GetChildrenAsync_UsesTheLanguage()
    {
        await BuildSource().GetChildrenAsync(new ItemRequest("/a") { Language = "en" }, "cursor");

        var variables = Variables(Assert.Single(_transport.Requests));
        Assert.Equal("en", variables["language"].GetString());
        Assert.Equal("cursor", variables["after"].GetString());
    }

    private SitecoreService BuildSource()
        => new(_transport, Options.Create(new AxlisGraphQLOptions { Language = "da-DK", BatchSize = 3 }));

    private static Dictionary<string, JsonElement> Variables(GraphQLTransportRequest request)
        => JsonSerializer.SerializeToElement(request.Variables).Deserialize<Dictionary<string, JsonElement>>()!;

    /// <summary>Returns items that are named after the path and the language they were asked for with.</summary>
    private sealed class EchoTransport : IGraphQLTransport, IGraphQLTransportFactory
    {
        public ConcurrentQueue<GraphQLTransportRequest> Requests { get; } = new();

        public IGraphQLTransport Create(string? siteKey = null) => this;

        public Task<TResponse?> ExecuteAsync<TResponse>(GraphQLTransportRequest request, CancellationToken ct = default)
        {
            Requests.Enqueue(request);
            var variables = Variables(request);
            var data = variables
                .Where(variable => variable.Key.StartsWith("path", StringComparison.Ordinal))
                .ToDictionary(
                    variable => variable.Key.Replace("path", "item", StringComparison.Ordinal),
                    variable => variable.Value.GetString() == "/missing" ? null : new
                    {
                        id = variable.Value.GetString(),
                        path = variable.Value.GetString(),
                        name = $"{variable.Value.GetString()} {variables["language"].GetString()}"
                    });
            return Task.FromResult(JsonSerializer.SerializeToElement(data)
                .Deserialize<TResponse>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true }));
        }
    }
}
