using Axlis.ORM.Services;

namespace Axlis.ORM.Contracts;

/// <content>Checks for the requests.</content>
public sealed partial class ItemSourceContract
{
    private Task ResolveFillsInEmptyParts()
    {
        Verify.HasText(_source.Name, "The name of the source");
        var resolved = _source.Resolve(new ItemRequest(_settings.Item) { Shape = ItemShape.Flat });

        // The cache keys are made of these values. The site can stay empty, for example in a scheduled job.
        Verify.HasText(resolved.Language, "The language");
        if (Supports(ItemSourceCapabilities.Database))
        {
            Verify.HasText(resolved.Database, "The database");
        }

        Verify.Equal(_settings.Item, resolved.IdOrPath, "The path");
        Verify.Equal(ItemShape.Flat, resolved.Shape, "The shape");
        Verify.Equal(Describe(resolved), Describe(_source.Resolve(resolved)), "The request that is resolved again");
        return Task.CompletedTask;
    }

    private Task ResolveKeepsGivenParts()
    {
        var current = _source.Resolve(Request());
        var language = NullIfEmpty(_settings.SecondLanguage) ?? current.Language;
        var given = new ItemRequest(_settings.Item)
        {
            Language = Supports(ItemSourceCapabilities.Language) ? language : null,
            Site = Supports(ItemSourceCapabilities.Site) ? current.Site : null,
            Database = Supports(ItemSourceCapabilities.Database) ? current.Database : null,
            Version = Supports(ItemSourceCapabilities.Version) ? 1 : null,
        };

        var resolved = _source.Resolve(given);

        Verify.Equal(given.Language ?? current.Language, resolved.Language, "The language");
        Verify.Equal(given.Site, resolved.Site, "The site");
        Verify.Equal(given.Database, resolved.Database, "The database");
        Verify.Equal(given.Version, resolved.Version, "The version");
        Verify.Equal(ItemShape.Full, resolved.Shape, "The shape");
        return Task.CompletedTask;
    }

    private async Task UnsupportedPartIsAnError()
    {
        var requests = new[]
        {
            (Part: ItemSourceCapabilities.Language, Request: new ItemRequest(_settings.Item) { Language = "en" }),
            (Part: ItemSourceCapabilities.Site, Request: new ItemRequest(_settings.Item) { Site = "website" }),
            (Part: ItemSourceCapabilities.Database, Request: new ItemRequest(_settings.Item) { Database = "web" }),
            (Part: ItemSourceCapabilities.Version, Request: new ItemRequest(_settings.Item) { Version = 1 }),
        };
        var unsupported = requests.Where(entry => !Supports(entry.Part)).ToList();
        if (unsupported.Count == 0)
        {
            throw new ContractSkippedException("The source supports every part.");
        }

        foreach (var (part, request) in unsupported)
        {
            await VerifyNotSupported(part, "Resolve", () => Task.FromResult(_source.Resolve(request)));
            await VerifyNotSupported(part, "GetItemAsync", () => _source.GetItemAsync(request));
            await VerifyNotSupported(part, "GetItemsAsync", () => _source.GetItemsAsync([request]));
            await VerifyNotSupported(part, "GetChildrenAsync", () => _source.GetChildrenAsync(request, null));
        }
    }

    private async Task VerifyNotSupported(ItemSourceCapabilities part, string method, Func<Task> call)
    {
        try
        {
            await call();
        }
        catch (NotSupportedException exception)
        {
            Verify.True(
                exception.Message.Contains(part.ToString()) && exception.Message.Contains(_source.Name),
                $"The error of {method} does not name the source and {part}: {exception.Message}");
            return;
        }

        throw new ContractFailedException($"{method} ignores {part}, although the source does not support it.");
    }

    private static string Describe(ItemRequest request)
        => $"{request.IdOrPath}, {request.Language}, {request.Site}, {request.Database}, {request.Version}, {request.Shape}";
}
