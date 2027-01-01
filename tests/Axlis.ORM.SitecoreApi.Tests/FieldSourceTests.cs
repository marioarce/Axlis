using Axlis.ORM.SitecoreApi.Rules;

namespace Axlis.ORM.SitecoreApi.Tests;

/// <summary>Tests for the database that the source of a field names.</summary>
public sealed class FieldSourceTests
{
    /// <summary>The name is found at any place and in any letter case, as Sitecore does.</summary>
    [Theory]
    [InlineData("databasename=core&datasource=/sitecore/content/Applications/Content Editor/Editors")]
    [InlineData("DataSource={0E723521-4594-4785-AECE-CEB7BB2FB4E0}&DatabaseName=core")]
    [InlineData("&datasource=/sitecore&databasename=core")]
    [InlineData("datasource=/sitecore&amp;databasename=core&amp;IncludeTemplatesForSelection=Folder")]
    [InlineData("?databasename=core")]
    [InlineData("databasename=core#part")]
    [InlineData("databasename=core")]
    public void Name_IsFoundInTheSource(string source) => Assert.Equal("core", FieldSource.GetDatabaseName(source));

    /// <summary>Most sources name no database.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("/sitecore/content/Home")]
    [InlineData("{0E723521-4594-4785-AECE-CEB7BB2FB4E0}")]
    [InlineData("query:./*[@@templatename='Folder']")]
    [InlineData("datasource=/sitecore/content&IncludeTemplatesForSelection=Folder")]
    [InlineData("datasource=/sitecore/content&databasename=")]
    [InlineData("datasource=/sitecore/content&databasename")]
    [InlineData("datasource=/sitecore/content&otherdatabasename=core")]
    public void Name_IsNull_IfTheSourceNamesNone(string? source) => Assert.Null(FieldSource.GetDatabaseName(source));
}
