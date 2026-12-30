using System.Collections.Specialized;
using System.Globalization;
using Axlis.ORM.Core.FieldTypes;

namespace Axlis.ORM.Core.Tests.FieldTypes;

/// <summary>Tests for the field values as plain .NET types.</summary>
public class NativeValueTests
{
    private static ItemTemplateField Field(string? value, double? number = null)
        => new("id", "Field", value, "TextField", numberValue: number);

    /// <summary>Text converts to its value, and no text stays <c>null</c>.</summary>
    [Fact]
    public void TextField_ConvertsToString()
    {
        string? text = new TextField(Field("Hello"));
        string? empty = new TextField(Field(null));
        string? missing = (TextField?)null;

        Assert.Equal("Hello", text);
        Assert.Null(empty);
        Assert.Null(missing);
    }

    /// <summary>A checkbox converts to its value.</summary>
    [Fact]
    public void BooleanField_ConvertsToBool()
    {
        bool isSet = new BooleanField(Field("1"));
        bool empty = new BooleanField(Field(null));
        bool missing = (BooleanField?)null;

        Assert.True(isSet);
        Assert.False(empty);
        Assert.False(missing);
    }

    /// <summary>A whole number is read from the text first, then from the number of the response.</summary>
    [Theory]
    [InlineData("42", null, 42)]
    [InlineData("-7", 1.0, -7)]
    [InlineData(null, 5.0, 5)]
    [InlineData("", 5.0, 5)]
    [InlineData(null, 5.5, null)]
    [InlineData(null, 1e20, null)]
    [InlineData(null, double.NaN, null)]
    [InlineData("many", 5.0, null)]
    [InlineData("99999999999", null, null)]
    [InlineData(null, null, null)]
    public void IntegerField_ReadsWholeNumbers(string? raw, double? number, int? expected)
    {
        var field = new IntegerField(Field(raw, number));
        int? nullable = field;
        int plain = field;

        Assert.Equal(expected, field.Value);
        Assert.Equal(expected, nullable);
        Assert.Equal(expected ?? 0, plain);
        Assert.Equal(expected is null, field.IsEmpty);
    }

    /// <summary>A number is read from the text first, then from the number of the response.</summary>
    [Theory]
    [InlineData("1.5", null, "1.5")]
    [InlineData("-0.25", 9.0, "-0.25")]
    [InlineData("1e3", null, "1000")]
    [InlineData(null, 2.5, "2.5")]
    [InlineData("1,5", null, null)]
    [InlineData("1e40", null, null)]
    [InlineData(null, 7.9228162514264338E+28, null)]
    [InlineData(null, 7.9228162514264328E+28, "79228162514264300000000000000")]
    [InlineData(null, double.NaN, null)]
    [InlineData(null, null, null)]
    public void NumberField_ReadsNumbers(string? raw, double? number, string? expectedText)
    {
        decimal? expected = expectedText is null ? null : decimal.Parse(expectedText, CultureInfo.InvariantCulture);
        var field = new NumberField(Field(raw, number));
        decimal? nullableDecimal = field;
        double? nullableDouble = field;
        float? nullableFloat = field;
        decimal plainDecimal = field;
        double plainDouble = field;
        float plainFloat = field;

        Assert.Equal(expected, field.Value);
        Assert.Equal(expected is null, field.IsEmpty);
        Assert.Equal(expected, nullableDecimal);
        Assert.Equal((double?)expected, nullableDouble);
        Assert.Equal((float?)expected, nullableFloat);
        Assert.Equal(expected ?? 0, plainDecimal);
        Assert.Equal((double)(expected ?? 0), plainDouble);
        Assert.Equal((float)(expected ?? 0), plainFloat);
    }

    /// <summary>Numbers and dates do not depend on the culture of the thread.</summary>
    [Fact]
    public void Values_DoNotDependOnTheCulture()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
            Assert.Equal(1.5m, new NumberField(Field("1.5")).Value);
            Assert.Equal(new DateTime(2026, 12, 30), new DateField(Field("20261230")).Value);

            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal(1.5m, new NumberField(Field("1.5")).Value);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    /// <summary>A date keeps its value. Only a date that ends in Z is known to be in UTC.</summary>
    [Theory]
    [InlineData("20261230T140509", "2026-12-30T14:05:09", DateTimeKind.Unspecified)]
    [InlineData("20261230T140509Z", "2026-12-30T14:05:09", DateTimeKind.Utc)]
    [InlineData("20261230T140509:639027363090000000", "2026-12-30T14:05:09", DateTimeKind.Unspecified)]
    [InlineData("20261230T1405", "2026-12-30T14:05:00", DateTimeKind.Unspecified)]
    [InlineData("20261230", "2026-12-30T00:00:00", DateTimeKind.Unspecified)]
    [InlineData("2026-12-30T14:05:09", "2026-12-30T14:05:09", DateTimeKind.Unspecified)]
    [InlineData("2026-12-30T14:05:09Z", "2026-12-30T14:05:09", DateTimeKind.Utc)]
    [InlineData("2026-12-30T14:05:09.5Z", "2026-12-30T14:05:09.5", DateTimeKind.Utc)]
    [InlineData("2026-12-30", "2026-12-30T00:00:00", DateTimeKind.Unspecified)]
    public void DateField_ReadsDates(string raw, string expectedText, DateTimeKind kind)
    {
        var expected = DateTime.Parse(expectedText, CultureInfo.InvariantCulture);
        var field = new DateField(Field(raw));
        DateTime? nullable = field;
        DateTime plain = field;

        Assert.Equal(expected, field.Value);
        Assert.Equal(kind, field.Value!.Value.Kind);
        Assert.Equal(expected, nullable);
        Assert.Equal(expected, plain);
        Assert.False(field.IsEmpty);
    }

    /// <summary>Text that is not a date gives no value. The date number of the response is not used.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Z")]
    [InlineData("tomorrow")]
    [InlineData("20261345T000000")]
    [InlineData("12/30/2026")]
    public void DateField_WithoutADate_HasNoValue(string? raw)
    {
        var field = new DateField(new ItemTemplateField("id", "Date", raw, "DateField", dateValue: 1798640709000));
        DateTime? nullable = field;
        DateTime plain = field;

        Assert.Null(field.Value);
        Assert.Null(nullable);
        Assert.Equal(default, plain);
        Assert.True(field.IsEmpty);
    }

    /// <summary>Names and values are decoded, and their order is kept.</summary>
    [Fact]
    public void NameValueListField_ReadsPairs()
    {
        var field = new NameValueListField(Field("first=a%26b&Second=1+2&&flag&bad=%zz&eq=x=y&first=c"));
        NameValueCollection values = field;

        Assert.Equal(["first", "Second", "flag", "bad", "eq"], values.AllKeys);
        Assert.Equal(["a&b", "c"], values.GetValues("first"));
        Assert.Equal("1 2", values["second"]);
        Assert.Equal(string.Empty, values["flag"]);
        Assert.Equal("%zz", values["bad"]);
        Assert.Equal("x=y", values["eq"]);
    }

    /// <summary>No text gives an empty collection, and a caller can change its copy.</summary>
    [Fact]
    public void NameValueListField_ReturnsItsOwnCollectionEveryTime()
    {
        NameValueCollection missing = (NameValueListField?)null;
        var field = new NameValueListField(Field(null));

        field.Value.Add("added", "1");

        Assert.Empty(missing);
        Assert.Empty(field.Value);
        Assert.True(field.IsEmpty);
    }

    /// <summary>A missing field object gives the default of each type.</summary>
    [Fact]
    public void MissingFieldObjects_GiveDefaults()
    {
        int integer = (IntegerField?)null;
        int? nullableInteger = (IntegerField?)null;
        decimal number = (NumberField?)null;
        double? nullableNumber = (NumberField?)null;
        DateTime date = (DateField?)null;
        DateTime? nullableDate = (DateField?)null;

        Assert.Equal(0, integer);
        Assert.Null(nullableInteger);
        Assert.Equal(0m, number);
        Assert.Null(nullableNumber);
        Assert.Equal(default, date);
        Assert.Null(nullableDate);
    }
}
