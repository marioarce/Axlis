using System.Collections;
using System.Collections.Specialized;
using System.Globalization;
using System.Reflection;
using System.Web;
using System.Xml;
using Sitecore.Data;
using Sitecore.Data.Items;
using Sitecore.Globalization;

namespace Axlis.Migration.Snapshot;

/// <summary>Reads what the properties of an object return. It needs no site.</summary>
/// <remarks>
/// An earlier snapshot of the same object guides it: what was cut there is cut here, and a property of
/// <c>ExtendedItem</c> that was there is read. So a converted class is read like the class it came from.
/// </remarks>
public static class ValueReader
{
    internal const int MaxListLength = 50;
    internal const int MaxModelLevel = 2;

    // For objects that are not models, which the level does not count.
    private const int MaxNesting = 10;

    // The page does not reference Axlis.
    private const string ExtendedItem = "Axlis.ORM.Core.ExtendedItem";

    /// <summary>Reads the properties of the model of an item.</summary>
    public static SortedDictionary<string, Node> ReadModel(object model, Guid id, SortedDictionary<string, Node>? earlier = null)
        => ReadProperties(model, earlier, 0, 0, new HashSet<Guid> { id });

    private static SortedDictionary<string, Node> ReadProperties(
        object instance, SortedDictionary<string, Node>? earlier, int level, int nesting, HashSet<Guid> open)
    {
        var result = new SortedDictionary<string, Node>(StringComparer.Ordinal);
        foreach (var property in GetProperties(instance.GetType(), earlier))
        {
            Node? before = null;
            earlier?.TryGetValue(property.Name, out before);
            try
            {
                result.Add(property.Name, Read(property.GetValue(instance), before, level, nesting, open));
            }
            catch (Exception ex)
            {
                var cause = ex is TargetInvocationException { InnerException: { } inner } ? inner : ex;
                result.Add(property.Name, Node.Failed($"{cause.GetType().Name}: {cause.Message}"));
            }
        }

        return result;
    }

    /// <summary>Whether a class derives from <c>ExtendedItem</c>.</summary>
    internal static bool IsAxlis(Type type) => FindExtendedItem(type) != null;

    private static Type? FindExtendedItem(Type type)
    {
        for (var current = type; current != null; current = current.BaseType)
        {
            if (current.FullName == ExtendedItem)
            {
                return current;
            }
        }

        return null;
    }

    private static IEnumerable<PropertyInfo> GetProperties(Type type, SortedDictionary<string, Node>? earlier)
    {
        var excluded = new HashSet<Type>();
        for (var declaring = FindExtendedItem(type); declaring != null; declaring = declaring.BaseType)
        {
            excluded.Add(declaring);
        }

        var names = new HashSet<string>(StringComparer.Ordinal);

        // The most derived class first, so that a property that hides another one wins.
        for (var current = type; current != null && current != typeof(object); current = current.BaseType)
        {
            const BindingFlags Declared = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            foreach (var property in current.GetProperties(Declared))
            {
                var getter = property.GetGetMethod();
                if (getter == null || property.GetIndexParameters().Length > 0 || !names.Add(property.Name))
                {
                    continue;
                }

                if (!excluded.Contains(getter.GetBaseDefinition().DeclaringType!) || earlier?.ContainsKey(property.Name) == true)
                {
                    yield return property;
                }
            }
        }
    }

    private static Node Read(object? value, Node? earlier, int level, int nesting, HashSet<Guid> open)
    {
        if (value == null)
        {
            return Node.Value(null);
        }

        if (ToText(value) is { } text)
        {
            return Node.Value(text);
        }

        if (nesting >= MaxNesting)
        {
            return Node.Cut();
        }

        switch (value)
        {
            case NameValueCollection values:
                var pairs = new SortedDictionary<string, Node>(StringComparer.Ordinal);
                foreach (var key in values.AllKeys)
                {
                    pairs[key ?? string.Empty] = Node.Value(values[key]);
                }

                return Node.Object(pairs);

            case IDictionary dictionary:
                var entries = new SortedDictionary<string, Node>(StringComparer.Ordinal);
                foreach (DictionaryEntry entry in dictionary)
                {
                    var key = ToText(entry.Key) ?? entry.Key.ToString();
                    Node? before = null;
                    earlier?.Properties?.TryGetValue(key, out before);
                    entries[key] = Read(entry.Value, before, level, nesting + 1, open);
                }

                return Node.Object(entries);

            case IEnumerable list:
                var elements = new List<Node>();
                foreach (var element in list)
                {
                    if (elements.Count == MaxListLength)
                    {
                        elements.Add(Node.Cut());
                        break;
                    }

                    var before = elements.Count < earlier?.Elements?.Count ? earlier.Elements[elements.Count] : null;
                    elements.Add(Read(element, before, level, nesting + 1, open));
                }

                return Node.List(elements);
        }

        var type = value.GetType();
        var space = type.Namespace ?? string.Empty;
        var isFieldObject = space.StartsWith("Glass.Mapper.Sc.Fields", StringComparison.Ordinal);
        if (value is Type or Delegate or Stream
            || (!isFieldObject && (IsIn(space, "Sitecore") || IsIn(space, "Glass.Mapper"))))
        {
            return Node.Cut();
        }

        var nextLevel = isFieldObject ? level : level + 1;
        if (earlier?.IsCut == true || nextLevel > MaxModelLevel)
        {
            return Node.Cut();
        }

        // Is the item open further up? The earlier snapshot decides where it has the object, because a class can have
        // lost or gained its ID with the conversion.
        var id = GetId(value);
        var added = id != null && open.Add(id.Value);
        if (id != null && !added && earlier?.Properties == null)
        {
            return Node.Cut();
        }

        try
        {
            return Node.Object(ReadProperties(value, earlier?.Properties, nextLevel, nesting + 1, open));
        }
        finally
        {
            if (added)
            {
                open.Remove(id!.Value);
            }
        }
    }

    private static bool IsIn(string space, string root)
        => space == root || space.StartsWith(root + ".", StringComparison.Ordinal);

    private static Guid? GetId(object instance)
    {
        try
        {
            var property = instance.GetType().GetProperties().FirstOrDefault(candidate => candidate.Name == "Id");
            var id = property?.GetValue(instance) switch
            {
                Guid guid => guid,
                ID itemId => itemId.Guid,
                string text when Guid.TryParse(text, out var parsed) => parsed,
                _ => Guid.Empty,
            };
            return id == Guid.Empty ? null : id;
        }
        catch (Exception)
        {
            // The same getter is read again as a property, where its error is written.
            return null;
        }
    }

    /// <summary>The text of a plain value, or <c>null</c> for a list or an object with properties.</summary>
    private static string? ToText(object value) => value switch
    {
        string text => text,
        Guid guid => Format(guid),
        ID id => Format(id.Guid),
        ShortID id => Format(id.Guid),
        DateTime date => date.ToString("yyyy-MM-ddTHH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture) + " " + date.Kind,
        DateTimeOffset date => date.ToString("yyyy-MM-ddTHH:mm:ss.FFFFFFFzzz", CultureInfo.InvariantCulture),
        float number => number.ToString("R", CultureInfo.InvariantCulture),
        double number => number.ToString("R", CultureInfo.InvariantCulture),
        Enum => value.ToString(),
        IFormattable number when value.GetType().IsPrimitive || value is decimal or TimeSpan
            => number.ToString(null, CultureInfo.InvariantCulture),
        bool or char => value.ToString(),
        IntPtr or UIntPtr => value.ToString(),
        Uri or System.Version or ItemUri => value.ToString(),
        CultureInfo culture => culture.Name,
        Language language => language.Name,
        Database database => database.Name,
        Item item => Format(item.ID.Guid),
        CustomItemBase item => Format(item.InnerItem.ID.Guid),
        IHtmlString html => html.ToHtmlString() ?? string.Empty,
        XmlNode node => node.OuterXml,
        _ => null,
    };

    // The form in which an Axlis class gives its ID, so that the two snapshots agree.
    private static string Format(Guid id) => id.ToString("D").ToUpperInvariant();
}
