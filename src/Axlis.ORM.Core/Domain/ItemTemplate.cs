using System.Diagnostics.CodeAnalysis;

namespace Axlis.ORM.Core;

/// <summary>
/// Concrete implementation of <see cref="IItemTemplate"/>.
/// Represents the Sitecore template associated with an <see cref="Item"/>.
/// </summary>
public sealed class ItemTemplate : IItemTemplate
{
    private readonly Func<IReadOnlyCollection<string>>? _readBaseTemplateIds;
    private ReadOnce<IReadOnlyCollection<string>?> _baseTemplateIds;

    /// <param name="id">Raw template ID (with or without braces — braces are normalized on construction).</param>
    /// <param name="name">Template name.</param>
    public ItemTemplate(string id, string name)
    {
        TemplateId = NormalizeWithBraces(id);
        TemplateName = name;
    }

    /// <summary>Initializes a template that reads its base templates when they are needed, and keeps them.</summary>
    /// <param name="id">Raw template ID (with or without braces).</param>
    /// <param name="name">Template name.</param>
    /// <param name="readBaseTemplateIds">Returns the IDs of all direct and indirect base templates.</param>
    public ItemTemplate(string id, string name, Func<IReadOnlyCollection<string>> readBaseTemplateIds)
        : this(id, name)
        => _readBaseTemplateIds = readBaseTemplateIds ?? throw new ArgumentNullException(nameof(readBaseTemplateIds));

    /// <inheritdoc/>
    public string? TemplateName { get; }

    /// <inheritdoc/>
    public string? TemplateId { get; }

    /// <inheritdoc/>
    public IReadOnlyCollection<IItemTemplateField>? Fields => null;

    /// <summary>
    /// Gets the IDs of all direct and indirect base templates, or <c>null</c> if they are not known. For an item from
    /// GraphQL they are known after something asked for them, such as <c>Axes.GetChildren&lt;T&gt;</c>.
    /// </summary>
    public IReadOnlyCollection<string>? BaseTemplateIds
        => _readBaseTemplateIds == null ? _baseTemplateIds.Current : _baseTemplateIds.Get(_readBaseTemplateIds);

    /// <summary>Sets the base templates (called by an <see cref="IBaseTemplateLoader"/>).</summary>
    /// <param name="ids">The IDs of all direct and indirect base templates.</param>
    public void SetBaseTemplateIds(IReadOnlyCollection<string> ids)
        => _baseTemplateIds.Set(ids ?? throw new ArgumentNullException(nameof(ids)));

    /// <summary>
    /// Compares this template's ID to the supplied ID. The format of the GUIDs makes no difference.
    /// </summary>
    public bool Equals([NotNullWhen(true)] string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return false;
        }

        return AreSameId(TemplateId, id);
    }

    /// <summary>
    /// Normalizes a GUID string in any format to lower case with dashes and without braces. Other text only loses its
    /// braces and upper case.
    /// </summary>
    public static string NormalizeGuid(string? guid)
    {
        // Trimmed first, because TemplateId has braces around an ID without dashes too, and that is no GUID format.
        var text = guid?.Trim('{', '}') ?? string.Empty;
        return Guid.TryParse(text, out var parsed) ? parsed.ToString("D") : text.ToLowerInvariant();
    }

    /// <summary>Whether two IDs are the same GUID, or the same text if they are no GUIDs.</summary>
    internal static bool AreSameId(string? first, string? second)
        => string.Equals(NormalizeGuid(first), NormalizeGuid(second), StringComparison.Ordinal);

    private static string NormalizeWithBraces(string id)
    {
        var normalized = id.Trim('{', '}');
        return $"{{{normalized}}}";
    }
}
