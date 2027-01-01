using System.Diagnostics;
using Glass.Mapper;
using Glass.Mapper.Configuration;
using Glass.Mapper.Sc;
using Glass.Mapper.Sc.Configuration;
using Sitecore.Data;
using Sitecore.Data.Items;
using Sitecore.Globalization;

namespace Axlis.ORM.Bridge.GlassMapper.Samples;

/// <summary>One row of the page.</summary>
internal sealed class Result(string group, string name, string outcome, string expected, string actual)
{
    public string Group => group;

    public string Name => name;

    public string Outcome => outcome;

    public string Expected => expected;

    public string Actual => actual;
}

/// <summary>Compares each class before and after its conversion, loaded by Glass Mapper.</summary>
/// <remarks>The rendered pages are compared in the browser, see <see cref="CheckPage"/>.</remarks>
internal sealed class BridgeChecks
{
    private const string Null = "null";

    private readonly List<Result> _results = [];
    private ISitecoreService _service = new SitecoreService(TestItems.Master);

    public IReadOnlyList<Result> Run()
    {
        Guard("Class", CheckClass);
        Guard("Values", () => CompareValues("filled", Ids.FilledBanner));
        Guard("Values", () => CompareValues("empty", Ids.EmptyBanner));
        Guard("Dates", CompareDates);
        Guard("Lists", CheckLists);
        Guard("InferType", CheckInferType);
        Guard("Base class", CompareBaseClass);
        Guard("Base class", CompareBaseClassByHand);
        Guard("Glass values", () => CompareGlassValues("filled", Ids.FilledBanner));
        Guard("Glass values", () => CompareGlassValues("empty", Ids.EmptyBanner));
        Guard("Glass values", CheckChangeInPlace);
        Guard("Missing items", CheckMissingItems);
        Guard("Lazy loading", CheckLazyLoading);
        Guard("Saving", CheckSavingText);
        Guard("Saving", CheckSavingRichText);
        Guard("Cache", CheckCacheAndPublish);
        Guard("Time", MeasureTime);
        return _results;
    }

    private void CheckClass()
    {
        Equal("Class", "GetItem returns the converted class", TypeOf<After.Banner>(), TypeOf(Get<After.Banner>(Ids.FilledBanner)));
    }

    private void CompareValues(string name, string id)
    {
        var before = Get<Before.Banner>(id)!;
        var after = Get<After.Banner>(id)!;
        Equal("Values", $"Title, {name}", before.Title, after.Title);
        Equal("Values", $"Body, {name}", before.Body, after.Body);
        Equal("Values", $"IsActive, {name}", before.IsActive, after.IsActive);
        Equal("Values", $"Style, {name}", before.Style?.Value ?? Null, after.Style?.Value ?? Null);
        Equal("Values", $"Slides, {name}", Show(before.Slides), Show(after.Slides));
        if (id == Ids.FilledBanner)
        {
            // Both could be wrong in the same way.
            Equal("Values", "Title is the text of the test item", TestItems.FilledTitle, after.Title);
            Equal("Values", "Body has a link to an address", true, after.Body?.Contains("<a ") == true && !after.Body.Contains("~/link.aspx"));
        }
    }

    private void CompareDates()
    {
        foreach (var (name, id) in new[]
        {
            ("UTC", Ids.FilledBanner), ("without a time zone", Ids.LocalDateBanner), ("empty", Ids.EmptyBanner),
        })
        {
            var before = Get<Before.Dates>(id)!;
            var after = Get<After.Dates>(id)!;
            Equal("Dates", $"DateTime, {name}", Show(before.Date), Show(after.Date));
            Equal("Dates", $"DateTime?, {name}", Show(before.OptionalDate), Show(after.OptionalDate));
        }
    }

    private void CheckLists()
    {
        var interfaces = Get<Before.Banner>(Ids.FilledBanner)!.Slides.ToList();
        var converted = Get<Before.BannerWithConvertedSlides>(Ids.FilledBanner)!.Slides.ToList();
        Equal("Lists", "Interfaces in a Glass class", 2, interfaces.Count);
        Equal("Lists", "Converted classes in a Glass class", Show(interfaces), Show(converted));
        Equal("Lists", "Their class", TypeOf<After.Slide>(), string.Join(", ", converted.Select(TypeOf).Distinct()));
    }

    private void CheckInferType()
    {
        Equal("InferType", "From an interface", TypeOf<After.Banner>(), TypeOf(Get<IBanner>(Ids.FilledBanner, Infer)));
        Equal("InferType", "From a base class", TypeOf<After.Banner>(), TypeOf(Get<After.BannerBase>(Ids.FilledBanner, Infer)));
        Equal("InferType", "From the class itself", TypeOf<After.Banner>(), TypeOf(Get<After.Banner>(Ids.FilledBanner, Infer)));

        static void Infer(GetItemByIdOptions options) => options.InferType = true;
    }

    private void CompareBaseClass()
    {
        var before = Get<Before.LegacyPage>(Ids.ContentFolder)!;
        var after = Get<After.LegacyPage>(Ids.ContentFolder)!;
        Equal("Base class", "Its members", ShowMembers(before), ShowMembers(after));
        Equal("Base class", "Its Sitecore item", before.SitecoreItem?.Uri, after.SitecoreItem?.Uri);

        var children = before.Children!.ToList();
        var others = after.Children!.ToList();
        Equal("Base class", "Number of children", children.Count, others.Count);
        for (var index = 0; index < Math.Min(children.Count, others.Count); index++)
        {
            Equal("Base class", $"Child {index + 1}", ShowChild(children[index]), ShowChild(others[index]));
        }

        // Both could be wrong in the same way.
        Equal("Base class", "InferType found the converted class of a child", true, others.Any(child => child is After.ChildSlide));
        Equal("Base class", "The item without a version is not a child", false, others.Any(child => child.Id == new ID(Ids.WithoutVersion)));

        static string ShowChild(ILegacyBase child)
            => $"{ShowMembers(child)}, item {child.SitecoreItem?.Uri}, class {(child is After.ChildSlide ? "converted" : "of Glass Mapper")}";
    }

    private void CompareBaseClassByHand()
    {
        var before = new Before.LegacyPage();
        var after = new After.LegacyPage();
        Equal("Base class", "Made by hand: its members", ShowMembers(before), ShowMembers(after));
        Equal("Base class", "Made by hand: item and parent", $"{before.SitecoreItem?.ID}{before.Parent?.ID}", $"{after.SitecoreItem?.ID}{after.Parent?.ID}");

        // The old class has no list then, and the new one an empty list.
        Equal("Base class", "Made by hand: number of children", 0, after.Children?.Count());
    }

    private static string ShowMembers(ILegacyBase model)
        => $"{model.Id} | {model.Name} | {model.DisplayName} | {model.Template} | {model.TemplateId} | version {model.Version} | parent {model.Parent?.ID}";

    private void CompareGlassValues(string name, string id)
    {
        var beforeBanner = Get<Before.Banner>(id)!;
        var afterBanner = Get<After.Banner>(id)!;
        Equal("Glass values", $"Image, {name}", ShowProperties(beforeBanner.Image), ShowProperties(afterBanner.Image));
        Equal("Glass values", $"Link, {name}", ShowProperties(beforeBanner.Link), ShowProperties(afterBanner.Link));
        var before = Get<Before.GlassValues>(id)!;
        var after = Get<After.GlassValues>(id)!;
        Equal("Glass values", $"File, {name}", ShowProperties(before.File), ShowProperties(after.File));
        Equal("Glass values", $"Guid, {name}", before.StyleId, after.StyleId);
        Equal("Glass values", $"Class that is not converted, {name}", before.Style?.Value ?? Null, after.Style?.Value ?? Null);
        Equal("Glass values", $"List of a class that is not converted, {name}", Show(before.Slides), Show(after.Slides));
        if (id == Ids.FilledBanner)
        {
            // Both could be wrong in the same way.
            Equal("Glass values", "The link has its text", "A link", afterBanner.Link?.Text);
            Equal("Glass values", "The image has its item", new Guid(Ids.Image), afterBanner.Image?.MediaId);
        }
    }

    private void CheckChangeInPlace()
    {
        var model = Get<After.Banner>(Ids.FilledBanner)!;
        model.Link!.Text = "Changed in place";
        Equal("Glass values", "A change in the link stays", "Changed in place", model.Link.Text);
        Equal("Glass values", "Another object of the item does not have it", "A link", Get<After.Banner>(Ids.FilledBanner)!.Link?.Text);
    }

    private void CheckMissingItems()
    {
        Compare("Item that does not exist", Ids.Missing, null, Null);
        Compare("Item without a version in the language", Ids.FilledBanner, options => options.Language = Language.Parse("da"), Null);
        foreach (var check in new[] { SitecoreEnforceTemplate.Template, SitecoreEnforceTemplate.TemplateAndBase })
        {
            Compare($"Other template, {check}", Ids.Slide1, Enforce, Null);
            Compare($"Right template, {check}", Ids.FilledBanner, Enforce, "an object");

            void Enforce(GetItemByIdOptions options)
            {
                options.TemplateId = new ID(Ids.BannerTemplate);
                options.EnforceTemplate = check;
            }
        }

        void Compare(string name, string id, Action<GetItemByIdOptions>? set, string expected)
        {
            Equal("Missing items", name + ", Glass class", expected, Describe(() => Get<Before.Banner>(id, set)));
            Equal("Missing items", name + ", converted class", expected, Describe(() => Get<After.Banner>(id, set)));
        }
    }

    private void CheckLazyLoading()
    {
        foreach (LazyLoading lazy in Enum.GetValues(typeof(LazyLoading)))
        {
            var before = Get<Before.Banner>(Ids.FilledBanner, Set)!;
            var after = Get<After.Banner>(Ids.FilledBanner, Set)!;
            Equal("Lazy loading", $"{lazy}: class", TypeOf<After.Banner>(), TypeOf(after));
            Equal("Lazy loading", $"{lazy}: values", before.Title + Show(before.Slides), after.Title + Show(after.Slides));

            void Set(GetItemByIdOptions options) => options.Lazy = lazy;
        }
    }

    private void CheckSavingText()
    {
        const string NewTitle = "Changed by the check";
        var before = Save<Before.SavedText>(Ids.SavedBefore, model => model.Title = NewTitle);
        var after = Save<After.SavedText>(Ids.SavedAfter, model => model.Title = NewTitle);
        Equal("Saving", "Only the changed text is different, Glass class", $"Title: {NewTitle}", before);
        Equal("Saving", "Only the changed text is different, converted class", $"Title: {NewTitle}", after);
    }

    private void CheckSavingRichText()
    {
        // Glass Mapper refuses this, unless the property is set to the raw text.
        var before = Describe(() => Save<Before.SavedRichText>(Ids.SavedBefore, model => model.Body = "<p>New</p>"));
        var after = Describe(() => Save<After.SavedRichText>(Ids.SavedAfter, model => model.Body = "<p>New</p>"));
        Equal("Saving", "A rich text field gives the same result", before, after.Replace("After.", "Before."));
    }

    private void CheckCacheAndPublish()
    {
        if (TestItems.Web == null)
        {
            Add("Cache", "Needs a database with the name web", "Skipped", string.Empty, string.Empty);
            return;
        }

        TestItems.Publish(Ids.TemplateFolder);
        TestItems.Publish(Ids.MediaFolder);
        TestItems.Publish(Ids.ContentFolder);
        _service = new SitecoreService(TestItems.Web);
        try
        {
            Equal("Cache", "Can be used in this request", true, _service.CacheEnabled);
            Equal("Cache", "The same object again, Glass class", true, ReferenceEquals(GetCached<Before.Banner>(), GetCached<Before.Banner>()));
            Equal("Cache", "The same object again, converted class", true, ReferenceEquals(GetCached<After.Banner>(), GetCached<After.Banner>()));
            Equal("Cache", "It still reads its fields", TestItems.FilledTitle, GetCached<After.Banner>()?.Title);

            const string Published = "Published title";
            TestItems.Set(TestItems.Get(Ids.FilledBanner)!, ("Title", Published));
            TestItems.Publish(Ids.ContentFolder);
            Equal("Cache", "New content after a publish, Glass class", Published, GetCached<Before.Banner>()?.Title);
            Equal("Cache", "New content after a publish, converted class", Published, GetCached<After.Banner>()?.Title);
        }
        finally
        {
            _service = new SitecoreService(TestItems.Master);
            TestItems.Set(TestItems.Get(Ids.FilledBanner)!, ("Title", TestItems.FilledTitle));
        }

        T? GetCached<T>()
            where T : class
            => Get<T>(Ids.FilledBanner, options => options.Cache = Cache.Enabled);
    }

    private void MeasureTime()
    {
        foreach (var load in new Func<object?>[] { LoadBefore, LoadAfter })
        {
            Measure(load, 200);
        }

        Add("Time", "10,000 loads that read one text, Glass class", "Info", string.Empty, Measure(LoadBefore, 10_000));
        Add("Time", "10,000 loads that read one text, converted class", "Info", string.Empty, Measure(LoadAfter, 10_000));

        object? LoadBefore() => Get<Before.Banner>(Ids.FilledBanner)?.Title;
        object? LoadAfter() => Get<After.Banner>(Ids.FilledBanner)?.Title;
    }

    // Stops after ten seconds, so that a slow machine does not time out the page.
    private static string Measure(Func<object?> load, int count)
    {
        var watch = Stopwatch.StartNew();
        var done = 0;
        while (done < count && watch.ElapsedMilliseconds < 10_000)
        {
            load();
            done++;
        }

        return $"{watch.ElapsedMilliseconds} ms for {done} loads";
    }

    private T? Get<T>(string id, Action<GetItemByIdOptions>? set = null)
        where T : class
    {
        var options = new GetItemByIdOptions(new Guid(id)) { Language = TestItems.English };
        set?.Invoke(options);
        return _service.GetItem<T>(options);
    }

    /// <summary>Changes and saves a model, and returns the fields that are different in Sitecore then.</summary>
    private string Save<T>(string id, Action<T> change)
        where T : class
    {
        var old = ReadFields(id);
        var model = Get<T>(id)!;
        change(model);
        _service.SaveItem(new SaveOptions(model));
        return string.Join(", ", ReadFields(id).Where(field => field.Value != old[field.Key]).Select(field => $"{field.Key}: {field.Value}"));
    }

    // Without the fields of the system, where Sitecore itself writes the time and the user.
    private static Dictionary<string, string> ReadFields(string id)
    {
        Item item = TestItems.Get(id)!;
        item.Fields.ReadAll();
        return item.Fields.Where(field => !field.Name.StartsWith("__", StringComparison.Ordinal)).ToDictionary(field => field.Name, field => field.Value);
    }

    private static string Describe(Func<object?> action)
    {
        try
        {
            return action() switch { null => Null, string text => text, _ => "an object" };
        }
        catch (Exception ex)
        {
            return $"{ex.GetType().Name}: {ex.GetBaseException().Message}";
        }
    }

    private static string TypeOf<T>() => typeof(T).FullName;

    private static string TypeOf(object? value) => value?.GetType().FullName ?? Null;

    private static string Show(DateTime? date) => date == null ? Null : $"{date:s} {date.Value.Kind}";

    private static string Show(IEnumerable<ISlide>? slides)
        => slides == null ? Null : $"[{string.Join("; ", slides.Select(slide => $"{slide.Heading} {slide.IsActive}"))}]";

    private static string ShowProperties(object? value)
        => value == null
            ? Null
            : string.Join(", ", value.GetType().GetProperties().Select(property => $"{property.Name}: {property.GetValue(value)}"));

    private static string Show(object? value) => value switch { null => Null, string text => $"\"{text}\"", _ => value.ToString() };

    private void Equal(string group, string name, object? expected, object? actual)
        => Add(group, name, Equals(expected, actual) ? "Passed" : "Failed", Show(expected), Show(actual));

    private void Add(string group, string name, string outcome, string expected, string actual)
        => _results.Add(new Result(group, name, outcome, expected, actual));

    private void Guard(string group, Action check)
    {
        try
        {
            check();
        }
        catch (Exception ex)
        {
            Add(group, check.Method.Name, "Failed", "no exception", ex.ToString());
        }
    }
}
