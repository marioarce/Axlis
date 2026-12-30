using System.Text;
using System.Web;
using System.Web.UI;
using System.Web.UI.WebControls;

namespace Axlis.ORM.SitecoreApi.Samples;

/// <summary>
/// Compares what <see cref="SitecoreApiItemSource"/> returns with the Sitecore API, and shows one row for each check.
/// It changes nothing in Sitecore. Only administrators can see it.
/// </summary>
public class CheckPage : Page
{
    private const string DefaultItem = "/sitecore/content/Home";

    /// <summary>The place for the results in the page.</summary>
    protected Literal Results = null!;

    /// <inheritdoc/>
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (!Sitecore.Context.User.IsAdministrator)
        {
            Response.StatusCode = 403;
            Response.TrySkipIisCustomErrors = true;
            Results.Text = "<p>Log in to Sitecore as an administrator first, then open this page again.</p>";
            return;
        }

        var items = (Request.QueryString["item"] ?? DefaultItem).Split(['|'], StringSplitOptions.RemoveEmptyEntries);
        var checks = new SourceChecks(Request.QueryString["site"]);
        foreach (var item in items)
        {
            checks.Run(item.Trim());
        }

        Results.Text = Render(checks.Results);
    }

    private static string Render(IReadOnlyList<CheckResult> results)
    {
        var html = new StringBuilder();
        html.Append("<p>")
            .Append(string.Join(", ", results.GroupBy(result => result.Outcome).Select(group => $"{group.Key}: {group.Count()}")))
            .Append("</p><table><tr><th>Result</th><th>Item</th><th>Check</th><th>Details</th></tr>");
        foreach (var result in results)
        {
            html.Append("<tr><td>").Append(result.Outcome)
                .Append("</td><td>").Append(HttpUtility.HtmlEncode(result.Item))
                .Append("</td><td>").Append(HttpUtility.HtmlEncode(result.Name))
                .Append("</td><td>").Append(HttpUtility.HtmlEncode(result.Details))
                .Append("</td></tr>");
        }

        return html.Append("</table>").ToString();
    }
}
