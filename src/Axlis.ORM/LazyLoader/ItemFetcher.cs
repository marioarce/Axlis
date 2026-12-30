using Axlis.ORM.Caching;
using Axlis.ORM.Core;
using Axlis.ORM.Results;
using Axlis.ORM.Services;
using Microsoft.Extensions.Logging;

namespace Axlis.ORM.LazyLoader;

/// <summary>
/// Fetches items through the cache, for the facade and for the loaders. Every fetched item gets a
/// <see cref="RequestItemLoader"/> before it is stored or returned, because other threads can read an item as
/// soon as it is in the cache.
/// </summary>
internal sealed class ItemFetcher
{
    private readonly SitecoreItemCacheManager _cacheManager;
    private int _hasWarnedAboutTemplates;

    public ItemFetcher(
        ISitecoreService sitecoreService,
        SitecoreItemCacheManager cacheManager,
        IAxlisDiagnosticsSink? diagnosticsSink,
        ILogger? logger)
    {
        Source = ServiceItemSource.From(sitecoreService);
        DiagnosticsSink = diagnosticsSink;
        Logger = logger;
        _cacheManager = cacheManager;
        _cacheManager.UseSource(() => Source);
    }

    /// <summary>Gets the source of the items.</summary>
    public IItemSource Source { get; }

    /// <summary>Gets the sink for errors of the loaders, or <c>null</c> if diagnostics are off.</summary>
    public IAxlisDiagnosticsSink? DiagnosticsSink { get; }

    /// <summary>Gets the logger of the loaders.</summary>
    public ILogger? Logger { get; }

    /// <summary>Gets an item from the cache, or fetches and stores it.</summary>
    /// <param name="resolved">The request, resolved by <see cref="Source"/>.</param>
    /// <param name="byId">Whether the caller asked for an ID, whatever it looks like.</param>
    /// <param name="ct">Ends the wait of this caller. Callers share fetches, so it never ends the fetch.</param>
    public async Task<IItem?> GetItemAsync(ItemRequest resolved, bool byId = false, CancellationToken ct = default)
    {
        var item = await _cacheManager.GetOrCreateAsync(
            _cacheManager.CreateKey(Source, resolved),
            async () =>
            {
                var fetched = byId && Source is ServiceItemSource service
                    ? await service.GetItemByIdAsync(resolved.IdOrPath, CancellationToken.None).ConfigureAwait(false)
                    : await Source.GetItemAsync(resolved, CancellationToken.None).ConfigureAwait(false);
                AttachLoader(fetched, resolved);
                return fetched;
            },
            ct).ConfigureAwait(false);

        // Only for an item that a project stored itself, with the public method of the cache manager.
        AttachLoader(item, resolved);
        return item;
    }

    /// <summary>Fetches several items and stores them in the cache.</summary>
    /// <param name="resolved">The requests, resolved by <see cref="Source"/>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>One result for each request, in the same order.</returns>
    public async Task<IReadOnlyList<IItem?>> GetItemsAsync(IReadOnlyList<ItemRequest> resolved, CancellationToken ct)
    {
        if (resolved.Count == 0)
        {
            return Array.Empty<IItem?>();
        }

        // Taken before the fetch, so that items invalidated during it are not stored.
        var cacheState = _cacheManager.GetState();
        var items = await Source.GetItemsAsync(resolved, ct).ConfigureAwait(false);

        for (var i = 0; i < resolved.Count; i++)
        {
            if (items[i] is { } item)
            {
                AttachLoader(item, resolved[i]);
                await _cacheManager.AddAsync(_cacheManager.CreateKey(Source, resolved[i]), item, cacheState, ct)
                    .ConfigureAwait(false);
            }
        }

        return items;
    }

    /// <summary>
    /// Makes the base templates of items known, from the cache or from the source. The source is asked once for each
    /// template. A source that cannot tell leaves them unknown, with one warning in the log.
    /// </summary>
    /// <param name="items">The items.</param>
    /// <param name="createRequest">Creates the resolved request for the ID of an item.</param>
    public async Task LoadBaseTemplatesAsync(IReadOnlyCollection<Item> items, Func<string, ItemRequest> createRequest)
    {
        if (Source is not IBaseTemplateSource source)
        {
            if (Interlocked.Exchange(ref _hasWarnedAboutTemplates, 1) == 0)
            {
                Logger?.LogWarning(
                    "axlis.templates: The source [{Source}] does not implement {Interface}, so Axes.GetChildren<T> and similar methods also return items of templates that do not inherit from the one of T",
                    Source.Name, nameof(IBaseTemplateSource));
            }

            return;
        }

        var missing = new List<TemplateItems>();
        foreach (var group in items
            .Where(item => item.Template is ItemTemplate)
            .GroupBy(item => ItemTemplate.NormalizeGuid(item.Template!.TemplateId)))
        {
            var requests = group.Select(item => createRequest(item.Id)).ToList();
            var template = new TemplateItems(
                group.Select(item => (ItemTemplate)item.Template!).ToList(),
                requests,
                ItemCacheKey.ForBaseTemplates(Source.Name, requests[0], group.Key));
            if (await _cacheManager.FindBaseTemplatesAsync(template.Key).ConfigureAwait(false) is { } known)
            {
                template.Set(known);
            }
            else
            {
                missing.Add(template);
            }
        }

        // One item for each template. If it no longer exists, the others can still tell.
        missing = await AskAsync(source, missing, template => template.Requests.Take(1)).ConfigureAwait(false);
        missing = await AskAsync(source, missing, template => template.Requests.Skip(1)).ConfigureAwait(false);

        // None of the items exists any more, so they are of no template that anybody asks for.
        missing.ForEach(template => template.Set([]));
    }

    /// <summary>Asks for the base templates, and returns the templates without an answer.</summary>
    private async Task<List<TemplateItems>> AskAsync(
        IBaseTemplateSource source, List<TemplateItems> templates, Func<TemplateItems, IEnumerable<ItemRequest>> select)
    {
        var questions = templates
            .SelectMany(template => select(template).Select(request => (Template: template, Request: request)))
            .ToList();
        if (questions.Count == 0)
        {
            return templates;
        }

        var answers = await source.GetBaseTemplateIdsAsync(questions.ConvertAll(question => question.Request)).ConfigureAwait(false);
        var answered = questions
            .Zip(answers, (question, ids) => (question.Template, Ids: ids))
            .Where(answer => answer.Ids != null)
            .DistinctBy(answer => answer.Template)
            .ToList();
        foreach (var (template, ids) in answered)
        {
            template.Set(ids!);
            await _cacheManager.StoreBaseTemplatesAsync(template.Key, ids!).ConfigureAwait(false);
        }

        return templates.Except(answered.Select(answer => answer.Template)).ToList();
    }

    private void AttachLoader(IItem? item, ItemRequest resolved)
    {
        if (item is Item { Loader: null, HasReader: false } fetched)
        {
            ItemGraph.AttachLoader(fetched, new RequestItemLoader(this, resolved));
        }
    }

    /// <summary>The items of one template that need to know its base templates.</summary>
    private sealed class TemplateItems(List<ItemTemplate> templates, List<ItemRequest> requests, string key)
    {
        public List<ItemRequest> Requests { get; } = requests;

        public string Key { get; } = key;

        public void Set(IReadOnlyCollection<string> ids) => templates.ForEach(template => template.SetBaseTemplateIds(ids));
    }
}
