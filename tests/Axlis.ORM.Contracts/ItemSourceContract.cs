using Axlis.ORM.Core;
using Axlis.ORM.Services;

namespace Axlis.ORM.Contracts;

/// <summary>
/// The behavior that models rely on, as checks that run against any <see cref="IItemSource"/>. A source that passes
/// them can replace another one without a change in the models.
/// </summary>
public sealed partial class ItemSourceContract
{
    private const int MaxPages = 1000;

    private static readonly List<KeyValuePair<string, Func<ItemSourceContract, Task>>> Checks =
    [
        new("Resolve fills in the empty parts", contract => contract.ResolveFillsInEmptyParts()),
        new("Resolve keeps the given parts", contract => contract.ResolveKeepsGivenParts()),
        new("A part that the source does not support is an error", contract => contract.UnsupportedPartIsAnError()),
        new("An item has its data", contract => contract.ItemHasItsData()),
        new("An item is the same by path and by ID", contract => contract.ItemIsTheSameByPathAndById()),
        new("An item that does not exist is null", contract => contract.MissingItemIsNull()),
        new("Several items keep the order of the requests", contract => contract.SeveralItemsKeepTheOrder()),
        new("A flat item has the same fields", contract => contract.FlatItemHasTheSameFields()),
        new("An item has its parent", contract => contract.ItemHasItsParent()),
        new("An item has its children", contract => contract.ItemHasItsChildren()),
        new("The pages of children are complete", contract => contract.PagesOfChildrenAreComplete()),
        new("An item without children has an empty page", contract => contract.ItemWithoutChildrenHasAnEmptyPage()),
        new("An item without children has an empty list", contract => contract.ItemWithoutChildrenHasAnEmptyList()),
        new("The base templates of an item are known", contract => contract.BaseTemplatesAreKnown()),
        new("Typed navigation gives only items of the template", contract => contract.TypedNavigationChecksTheTemplate()),
        new("Another language has other values", contract => contract.AnotherLanguageHasOtherValues()),
        new("Another site has other values", contract => contract.AnotherSiteHasOtherValues()),
        new("An item without a version in the language is null", contract => contract.ItemWithoutVersionIsNull()),
        new("A version can be asked for", contract => contract.VersionCanBeAskedFor()),
        new("A field is found by name", contract => contract.FieldIsFoundByName()),
        new("Text field", contract => contract.TextFieldHasItsValue()),
        new("Rich text field", contract => contract.RichTextFieldHasNoInternalLinks()),
        new("Checkbox field", contract => contract.CheckboxFieldIsTrue()),
        new("Number field", contract => contract.NumberFieldHasItsValue()),
        new("Date field", contract => contract.DateFieldHasItsValue()),
        new("Image field", contract => contract.ImageFieldHasItsValue()),
        new("Link field with an internal link", contract => contract.InternalLinkHasItsTarget()),
        new("Link field with an external link", contract => contract.ExternalLinkHasItsAddress()),
        new("Field with several target items", contract => contract.MultilistFieldHasItsTargets()),
        new("Field with one target item", contract => contract.ReferenceFieldHasItsTarget()),
    ];

    private readonly IItemSource _source;
    private readonly ContractSettings _settings;

    /// <summary>Creates the checks for one source.</summary>
    /// <param name="source">The source.</param>
    /// <param name="settings">The content that the checks read.</param>
    public ItemSourceContract(IItemSource source, ContractSettings settings)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        if (string.IsNullOrWhiteSpace(settings.Item))
        {
            throw new ArgumentException($"The setting '{nameof(settings.Item)}' is required.", nameof(settings));
        }
    }

    /// <summary>Gets the names of all checks.</summary>
    public static IReadOnlyList<string> CheckNames { get; } = Checks.Select(check => check.Key).ToList();

    /// <summary>Runs one check. A failure is a result, not an exception.</summary>
    /// <param name="check">A name from <see cref="CheckNames"/>.</param>
    public async Task<ContractResult> RunAsync(string check)
    {
        var run = Checks.Find(entry => entry.Key == check).Value
            ?? throw new ArgumentException($"There is no check '{check}'.", nameof(check));
        try
        {
            await run(this);
            return new ContractResult(check, ContractOutcome.Passed);
        }
        catch (ContractSkippedException exception)
        {
            return new ContractResult(check, ContractOutcome.Skipped, exception.Message);
        }
        catch (ContractFailedException exception)
        {
            return new ContractResult(check, ContractOutcome.Failed, exception.Message);
        }
        catch (Exception exception)
        {
            return new ContractResult(check, ContractOutcome.Failed, $"{exception.GetType().Name}: {exception.Message}");
        }
    }

    /// <summary>Runs all checks, one after the other.</summary>
    public async Task<IReadOnlyList<ContractResult>> RunAllAsync()
    {
        var results = new List<ContractResult>();
        foreach (var check in CheckNames)
        {
            results.Add(await RunAsync(check));
        }

        return results;
    }

    private ItemRequest Request(
        string? idOrPath = null, string? language = null, ItemShape shape = ItemShape.Full, int? version = null, string? site = null)
        => new(idOrPath ?? _settings.Item)
        {
            Language = language ?? NullIfEmpty(_settings.Language),
            Site = site ?? NullIfEmpty(_settings.Site),
            Database = NullIfEmpty(_settings.Database),
            Shape = shape,
            Version = version,
        };

    private async Task<Item> GetAsync(ItemRequest request)
    {
        var item = Verify.NotNull(await _source.GetItemAsync(request), $"The item '{request.IdOrPath}'");
        return item as Item ?? throw new ContractFailedException($"The item is a {item.GetType()}, but models need an {typeof(Item)}.");
    }

    private bool Supports(ItemSourceCapabilities part) => (_source.Capabilities & part) == part;

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
