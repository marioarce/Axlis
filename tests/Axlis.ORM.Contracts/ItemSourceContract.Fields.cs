using System.Globalization;
using System.Text.RegularExpressions;
using Axlis.ORM.Core;
using Axlis.ORM.Core.FieldTypes;

namespace Axlis.ORM.Contracts;

/// <content>Checks for the values of fields, read through a model.</content>
public sealed partial class ItemSourceContract
{
    // Sitecore stores links in a text as "~/link.aspx?_id=...", and media as "-/media/" with an ID of 32 characters. A
    // media address with a path is resolved. It has no slash at the start if the site is configured that way.
    private static readonly Regex StoredLink = new(
        "\"(~/link\\.aspx|[~-]/media/[0-9a-f]{32})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private async Task FieldIsFoundByName()
    {
        var item = await GetAsync(Request());
        var name = Verify.NotNull(item.Fields?.FirstOrDefault()?.FieldName, "The first field");

        Verify.Equal(name, item.FindField(name.ToUpperInvariant())?.FieldName, "The field in upper case");
        Verify.True(item.FindField(MissingId) == null, "A field that does not exist is found.");
        Verify.True(new ContractItem(item).Get<TextField>(MissingId).Value == null, "A field that does not exist has a value.");
    }

    private async Task TextFieldHasItsValue()
    {
        var (name, field) = await ReadAsync<TextField>(_settings.TextField, nameof(_settings.TextField));

        Verify.HasText(field.Value, name);
        VerifyExpected(name, field.Value);
    }

    private async Task RichTextFieldHasNoInternalLinks()
    {
        var (name, field) = await ReadAsync<TextField>(_settings.RichTextField, nameof(_settings.RichTextField));

        Verify.HasText(field.Value, name);
        var link = StoredLink.Match(field.Value!);
        Verify.True(!link.Success, $"{name} has a link that is not resolved: {link.Groups[1].Value}");
        VerifyExpected(name, field.Value);
    }

    private async Task CheckboxFieldIsTrue()
    {
        var (name, field) = await ReadAsync<BooleanField>(_settings.CheckboxField, nameof(_settings.CheckboxField));

        Verify.True(field.Value, $"{name} is false.");
        VerifyExpected(name, "true");
    }

    private async Task NumberFieldHasItsValue()
    {
        var (name, field) = await ReadAsync<NumberField>(_settings.NumberField, nameof(_settings.NumberField));

        Verify.True(field.Value != null, $"{name} has no number. Its raw value is '{field.RawValue}'.");
        VerifyExpected(name, field.Value!.Value.ToString("0.############", CultureInfo.InvariantCulture));
    }

    private async Task DateFieldHasItsValue()
    {
        var (name, field) = await ReadAsync<DateField>(_settings.DateField, nameof(_settings.DateField));

        Verify.True(field.Value != null, $"{name} has no date. Its raw value is '{field.RawValue}'.");
        VerifyExpected(name, field.Value!.Value.ToString("yyyy-MM-dd'T'HH:mm:ssK", CultureInfo.InvariantCulture));
    }

    private async Task ImageFieldHasItsValue()
    {
        var (name, field) = await ReadAsync<ImageField>(_settings.ImageField, nameof(_settings.ImageField));

        var image = Verify.NotNull(field.Value, $"The image of {name}");
        VerifyIsAddress(image.Sources?.Small, name);
        Verify.HasText(image.AlternativeText, $"The alternative text of {name}");
        VerifyExpected(name, image.AlternativeText);
    }

    private async Task InternalLinkHasItsTarget()
    {
        var (name, field) = await ReadAsync<HyperlinkField>(_settings.InternalLinkField, nameof(_settings.InternalLinkField));

        var link = Verify.NotNull(field.Value, $"The link of {name}");
        Verify.Equal("internal", link.Linktype, $"The link type of {name}");
        VerifyIsAddress(link.Href, name);
        VerifyIsLoaded(field.InnerField.TargetItem, name);
        VerifyExpected(name, link.Text);
    }

    private async Task ExternalLinkHasItsAddress()
    {
        var (name, field) = await ReadAsync<HyperlinkField>(_settings.ExternalLinkField, nameof(_settings.ExternalLinkField));

        var link = Verify.NotNull(field.Value, $"The link of {name}");
        Verify.Equal("external", link.Linktype, $"The link type of {name}");
        VerifyIsAddress(link.Href, name);
        Verify.True(Uri.TryCreate(link.Href, UriKind.Absolute, out _), $"The address of {name} is '{link.Href}', which has no host.");
        VerifyExpected(name, link.Href);
    }

    private async Task MultilistFieldHasItsTargets()
    {
        var (name, field) = await ReadAsync<MultilistField>(_settings.MultilistField, nameof(_settings.MultilistField));

        Verify.True(field.Ids.Count > 1, $"{name} has {field.Ids.Count} IDs, but the check needs two or more.");
        var items = Verify.NotNull(field.InnerField.TargetItems, $"The list of target items of {name}");
        foreach (var item in items)
        {
            VerifyIsLoaded(item, name);
        }

        Verify.SameIds(field.Ids, items.Select(item => item.Id), $"The list of target items of {name}");
        Verify.Equal(items.Count, field.As<ExtendedItem>().Count, $"The number of models of {name}");
        VerifyExpected(name, string.Join(", ", items.Select(item => item.Name)));
    }

    private async Task ReferenceFieldHasItsTarget()
    {
        var (name, field) = await ReadAsync<ItemReferenceField>(_settings.ReferenceField, nameof(_settings.ReferenceField));

        var target = VerifyIsLoaded(field.InnerField.TargetItem, name);
        Verify.SameId(field.InnerField.TargetId, target.Id, $"The target item of {name}");
        Verify.SameId(target.Id, field.AsItem<ExtendedItem>()?.Id, $"The model of {name}");
        VerifyExpected(name, target.Name);
    }

    private async Task<(string Name, TField Field)> ReadAsync<TField>(string? name, string setting) where TField : BaseField
    {
        var fieldName = Verify.Setting(name, setting);
        var item = await GetAsync(Request());
        Verify.NotNull(item.FindField(fieldName), $"The field '{fieldName}'");
        return ($"'{fieldName}'", new ContractItem(item).Get<TField>(fieldName));
    }

    private static Item VerifyIsLoaded(Item? target, string field)
    {
        var item = Verify.NotNull(target, $"The target item of {field}");
        Verify.IsId(item.Id, $"The ID of a target item of {field}");
        Verify.HasText(item.Name, $"The name of a target item of {field}");
        Verify.HasText(item.Path, $"The path of a target item of {field}");
        Verify.True(item.Fields?.Count > 0, $"A target item of {field} has no fields.");
        return item;
    }

    private static void VerifyIsAddress(string? value, string field)
    {
        Verify.HasText(value, $"The address of {field}");
        Verify.True(!value!.TrimStart().StartsWith("<", StringComparison.Ordinal), $"The address of {field} is the stored value: {value}");
    }

    private void VerifyExpected(string quotedName, string? actual)
    {
        var name = quotedName.Trim('\'');
        foreach (var expected in _settings.Expected.Where(entry => entry.Key.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            Verify.Equal(expected.Value, actual, quotedName);
        }
    }
}
