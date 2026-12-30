# Axlis.ORM.GraphQL

![Axlis Banner](https://raw.githubusercontent.com/marioarce/Axlis/refs/heads/main/assets/banner.png)

Default Sitecore Headless GraphQL transport for [Axlis.ORM](https://github.com/marioarce/Axlis). Targets `net8.0`.

Uses raw `HttpClient` + `System.Text.Json` — no third-party GraphQL library required.

## Install

```
dotnet add package Axlis.ORM.GraphQL
```

## What's included

- `HttpGraphQLTransport` — `IGraphQLTransport` over `HttpClient` + `System.Text.Json`; handles HTTP errors, GraphQL-level errors, JSON failures, and cancellation
- `HttpGraphQLTransportFactory` — `IGraphQLTransportFactory` using named `HttpClient`s; uses the endpoint and API key of a site in `AxlisGraphQLOptions.SiteEndpoints`
- `SitecoreService` — `IItemSource`, `IBaseTemplateSource` and `ISitecoreService` implementation. Supports a language and a site per request, but no database or version
- `GraphQLQueryBuilder` — builds batched alias queries (`item0`, `item1`, …) for high-throughput parallel fetches
- `GraphQLClientException` — typed exception exposing `IReadOnlyList<GraphQLError>` from the GraphQL response

## Configuration

```json
{
  "AxlisGraphQL": {
    "Endpoint":        "https://cm.your-instance.com/sitecore/api/graph/edge",
    "ApiKey":          "your-sc_apikey-here",
    "Language":        "en",
    "BatchSize":       10,
    "TimeoutSeconds":  30
  }
}
```

## Register via `AddAxlisORMGraphQL`

```csharp
builder.Services
    .AddAxlisORM()
    .AddAxlisORMGraphQL(o =>
    {
        o.Endpoint = builder.Configuration["AxlisGraphQL:Endpoint"]!;
        o.ApiKey   = builder.Configuration["AxlisGraphQL:ApiKey"]!;
    });
```

## Several sites

Give each site its endpoint. Leave a site out of `SiteApiKeys` to use `ApiKey` for it. An empty key is an error:

```json
{
  "AxlisGraphQL": {
    "Endpoint": "https://edge.example.com/graphql",
    "ApiKey": "default-key",
    "SiteEndpoints": {
      "shop": "https://shop.example.com/graphql",
      "news": "https://news.example.com/graphql"
    },
    "SiteApiKeys": { "shop": "shop-key" }
  }
}
```

Bind the section with `AddAxlisORMGraphQL(o => builder.Configuration.GetSection("AxlisGraphQL").Bind(o))`.

The site of a request is the first of these that is set:

1. `ItemRequest.Site`
2. `ISiteResolver.Resolve()`, if you registered one
3. `ISiteContext.SiteKey`, if you registered one

Site names match in any letter case. A site that is not in `SiteEndpoints` uses `Endpoint`, and so does an empty `ItemRequest.Site`. Parents and children that `Axes` loads later always come from the endpoint of their item.

Register the resolver as a singleton. It is asked on every call, so read the current request there, and not in the constructor:

```csharp
public sealed class HostSiteResolver(IHttpContextAccessor accessor) : ISiteResolver
{
    public string? Resolve() => accessor.HttpContext?.Request.Host.Host switch
    {
        "shop.example.com" => "shop",
        "news.example.com" => "news",
        _ => null
    };
}

builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<ISiteResolver, HostSiteResolver>();
```

See the [Axlis repository](https://github.com/marioarce/Axlis) for full documentation.
