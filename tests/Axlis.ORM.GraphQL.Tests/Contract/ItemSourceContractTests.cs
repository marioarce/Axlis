using System.Text.Json;
using Axlis.ORM.Contracts;
using Axlis.ORM.GraphQL.Transport;
using Axlis.ORM.Services;
using Microsoft.Extensions.Options;

namespace Axlis.ORM.GraphQL.Tests.Contract;

/// <summary>Runs the shared checks for item sources against <see cref="SitecoreService"/>.</summary>
public sealed class ItemSourceContractTests
{
    // Checks that cannot apply to this source.
    private static readonly string[] NotForGraphQL = ["A version can be asked for"];

    /// <summary>Gets the names of the checks.</summary>
    public static TheoryData<string> CheckNames
    {
        get
        {
            var names = new TheoryData<string>();
            foreach (var name in ItemSourceContract.CheckNames)
            {
                names.Add(name);
            }

            return names;
        }
    }

    /// <summary>The source passes all checks with sample responses.</summary>
    [Theory]
    [MemberData(nameof(CheckNames))]
    public async Task Sample_Passes(string check)
    {
        var result = await new ItemSourceContract(BuildSource(new SampleEndpoint()), SampleSettings()).RunAsync(check);

        Assert.Equal(NotForGraphQL.Contains(check) ? ContractOutcome.Skipped : ContractOutcome.Passed, Report(result));
    }

    /// <summary>The source passes the checks with a real endpoint. Runs only if there are settings for one.</summary>
    [RealEndpointFact]
    public async Task RealEndpoint_Passes()
    {
        var json = await File.ReadAllTextAsync(Environment.GetEnvironmentVariable(RealEndpointFactAttribute.Variable)!);
        var settings = JsonSerializer.Deserialize<RealEndpointSettings>(json)!;
        var source = BuildSource(new HttpClientHandler(), settings.GraphQL);

        var results = await new ItemSourceContract(source, settings.Contract).RunAllAsync();

        var failed = results.Where(result => result.Outcome == ContractOutcome.Failed).ToList();
        Assert.True(failed.Count == 0, string.Join(Environment.NewLine, failed));
    }

    /// <summary>A wrong value in a field fails the check for that kind of field, and no other one.</summary>
    [Theory]
    [InlineData("Text field", "Title", "value", null)]
    [InlineData("Rich text field", "Text", "value", "<a href=\"~/link.aspx?_id=1\">News</a>")]
    [InlineData("Rich text field", "Text", "value", "<img src=\"-/media/110D559FDEA542EA9C1C8A5DF7E70EF9.ashx\" />")]
    [InlineData("Rich text field", "Text", "value", "<img src=\"~/MEDIA/110d559fdea542ea9c1c8a5df7e70ef9.ashx\" />")]
    [InlineData("Checkbox field", "Show In Menu", "boolValue", false)]
    [InlineData("Number field", "Price", "value", "12,5")]
    [InlineData("Date field", "Published", "value", "30/12/2026")]
    [InlineData("Image field", "Image", "src", null)]
    [InlineData("Link field with an internal link", "Contact", "value", "<link linktype=\"internal\" />")]
    [InlineData("Link field with an internal link", "Contact", "targetItem", null)]
    [InlineData("Link field with an external link", "Partner", "value", "/partner")]
    [InlineData("Field with several target items", "Related", "targetItems", null)]
    [InlineData("Field with one target item", "Category", "targetItem", null)]
    public async Task WrongField_FailsItsCheck(string check, string field, string property, object? value)
    {
        var endpoint = new SampleEndpoint
        {
            ChangeField = data =>
            {
                if (Equals(data["name"], field))
                {
                    data[property] = value;
                }
            }
        };

        var settings = SampleSettings();
        settings.SecondLanguage = null;
        settings.SecondSite = null;
        var results = await new ItemSourceContract(BuildSource(endpoint), settings).RunAllAsync();

        Assert.Equal([check], results.Where(result => result.Outcome == ContractOutcome.Failed).Select(result => result.Check));
    }

    /// <summary>A media address with a path is resolved, with or without a slash at the start.</summary>
    [Theory]
    [InlineData("-/media/Project/logo.jpg")]
    [InlineData("~/media/Project/logo.jpg")]
    [InlineData("/-/media/110D559FDEA542EA9C1C8A5DF7E70EF9.ashx")]
    public async Task ResolvedMediaAddress_PassesTheRichTextCheck(string address)
    {
        var endpoint = new SampleEndpoint
        {
            ChangeField = data =>
            {
                if (Equals(data["name"], "Text"))
                {
                    data["value"] = $"<img src=\"{address}\" />";
                }
            }
        };

        var result = await new ItemSourceContract(BuildSource(endpoint), SampleSettings()).RunAsync("Rich text field");

        Assert.Equal(ContractOutcome.Passed, Report(result));
    }

    /// <summary>A source with a mistake fails the check for it.</summary>
    [Theory]
    [InlineData("Resolve fills in the empty parts")]
    [InlineData("A part that the source does not support is an error")]
    [InlineData("An item that does not exist is null")]
    [InlineData("Several items keep the order of the requests")]
    [InlineData("The pages of children are complete")]
    [InlineData("An item without children has an empty page")]
    [InlineData("An item without children has an empty list")]
    [InlineData("Another language has other values")]
    [InlineData("The base templates of an item are known")]
    [InlineData("Typed navigation gives only items of the template")]
    [InlineData("Another site has other values")]
    [InlineData("An item without a version in the language is null")]
    public async Task WrongSource_FailsTheCheck(string check)
    {
        var result = await new ItemSourceContract(new WrongSource(BuildSource(new SampleEndpoint())), SampleSettings()).RunAsync(check);

        Assert.Equal(ContractOutcome.Failed, result.Outcome);
    }

    /// <summary>With only the required setting, the other checks say what they need.</summary>
    [Fact]
    public async Task EmptySettings_AreNamed()
    {
        var contract = new ItemSourceContract(
            BuildSource(new SampleEndpoint()), new ContractSettings { Item = SampleEndpoint.RootPath });

        var results = await contract.RunAllAsync();

        Assert.DoesNotContain(results, result => result.Outcome == ContractOutcome.Failed);
        Assert.Contains(results, result => result.ToString() == "Skipped: Image field. Needs the setting 'ImageField'.");
        Assert.Throws<ArgumentException>(() => new ItemSourceContract(BuildSource(new SampleEndpoint()), new ContractSettings()));
    }

    /// <summary>The expected values of the settings are compared.</summary>
    [Fact]
    public async Task ExpectedValue_IsCompared()
    {
        var settings = SampleSettings();
        settings.Expected["title"] = "Something else";

        var result = await new ItemSourceContract(BuildSource(new SampleEndpoint()), settings).RunAsync("Text field");

        Assert.Equal("Failed: Text field. 'Title' is 'Welcome', but should be 'Something else'.", result.ToString());
    }

    private static ContractSettings SampleSettings() => new()
    {
        Item = SampleEndpoint.RootPath,
        ItemWithoutChildren = $"{SampleEndpoint.RootPath}/Page 1",
        SecondLanguage = "da-DK",
        SecondSite = "second",
        LanguageWithoutVersion = "de-DE",
        TextField = "Title",
        RichTextField = "Text",
        CheckboxField = "Show In Menu",
        NumberField = "Price",
        DateField = "Published",
        ImageField = "Image",
        InternalLinkField = "Contact",
        ExternalLinkField = "Partner",
        MultilistField = "Related",
        ReferenceField = "Category",
        Expected =
        {
            ["Title"] = "Welcome",
            ["Price"] = "12.5",
            ["Published"] = "2026-12-30T12:00:00Z",
            ["Image"] = "Logo",
            ["Contact"] = "Contact us",
            ["Partner"] = "https://www.example.com/",
            ["Related"] = "Page 1, Page 2",
            ["Category"] = "Page 2"
        }
    };

    private static SitecoreService BuildSource(HttpMessageHandler handler, AxlisGraphQLOptions? options = null)
    {
        options ??= new AxlisGraphQLOptions
        {
            Endpoint = "https://sample.example.com/graphql",
            SiteEndpoints = new() { ["second"] = $"https://{SampleEndpoint.SecondHost}/graphql" }
        };
        var wrapped = Options.Create(options);
        return new SitecoreService(new HttpGraphQLTransportFactory(new ClientFactory(handler, options), wrapped, null), wrapped);
    }

    // Puts the reason in the message of a failed test.
    private static ContractOutcome Report(ContractResult result)
        => result.Outcome == ContractOutcome.Failed ? throw new Xunit.Sdk.XunitException(result.ToString()) : result.Outcome;

    /// <summary>A test that is skipped without the settings of a real endpoint. See the README of Axlis.ORM.Contracts.</summary>
    private sealed class RealEndpointFactAttribute : FactAttribute
    {
        public const string Variable = "AXLIS_CONTRACT_SETTINGS";

        public RealEndpointFactAttribute()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(Variable)))
            {
                Skip = $"Needs a settings file in {Variable}.";
            }
        }
    }

    private sealed class RealEndpointSettings
    {
        public AxlisGraphQLOptions GraphQL { get; set; } = new();

        public ContractSettings Contract { get; set; } = new();
    }

    private sealed class ClientFactory(HttpMessageHandler handler, AxlisGraphQLOptions options) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri(options.Endpoint) };
            if (!string.IsNullOrEmpty(options.ApiKey))
            {
                client.DefaultRequestHeaders.Add(AxlisGraphQLOptions.ApiKeyHeaderName, options.ApiKey);
            }

            return client;
        }
    }

    /// <summary>Makes the mistakes that a new source can easily make.</summary>
    private sealed class WrongSource(IItemSource inner) : IItemSource, IBaseTemplateSource
    {
        public string Name => inner.Name;

        public ItemSourceCapabilities Capabilities => inner.Capabilities;

        // Fills in nothing and ignores what it does not support.
        public ItemRequest Resolve(ItemRequest request) => request;

        // Always uses the default language, gives an empty item instead of null, and leaves out an empty list of
        // children.
        public async Task<IItem?> GetItemAsync(ItemRequest request, CancellationToken ct = default)
        {
            var item = await inner.GetItemAsync(new ItemRequest(request.IdOrPath) { Shape = request.Shape }, ct);
            return item is { HasChildren: true }
                ? item
                : new Core.Item(
                    item?.Id ?? string.Empty, item?.Path ?? string.Empty, item?.Name ?? string.Empty,
                    null, 0, false, null, null, null, null);
        }

        // Leaves out the items that do not exist.
        public async Task<IReadOnlyList<IItem?>> GetItemsAsync(IReadOnlyList<ItemRequest> requests, CancellationToken ct = default)
            => (await inner.GetItemsAsync(requests, ct)).Where(item => item != null).ToList();

        // Gives only the direct base templates.
        public async Task<IReadOnlyList<IReadOnlyCollection<string>?>> GetBaseTemplateIdsAsync(
            IReadOnlyList<ItemRequest> items, CancellationToken ct = default)
            => (await ((IBaseTemplateSource)inner).GetBaseTemplateIdsAsync(items, ct)).Select(ids => ids?.Take(1).ToList()).ToList();

        // Ignores the cursor, and gives null for an empty page.
        public async Task<ItemChildrenPage?> GetChildrenAsync(ItemRequest parent, string? after, CancellationToken ct = default)
            => await inner.GetChildrenAsync(parent, null, ct) is { Items.Count: > 0 } page ? page : null;
    }
}
