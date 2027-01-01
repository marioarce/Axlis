using System.Text;
using System.Web;
using System.Web.UI;
using Glass.Mapper.Sc;

namespace Axlis.ORM.Bridge.GlassMapper.Samples;

/// <summary>The page at <c>/AxlisGlassBridgeCheck.aspx</c>. Only administrators can use it.</summary>
public class CheckPage : Page
{
    private const string Style = """
        body { font-family: sans-serif; margin: 2em; }
        table { border-collapse: collapse; }
        td, th { padding: 4px 8px; border: 1px solid #ccc; text-align: left; vertical-align: top; }
        td { max-width: 38em; overflow-wrap: anywhere; white-space: pre-wrap; }
        .Passed { color: #060; }
        .Failed { color: #b00; font-weight: bold; }
        form { display: inline; }
        """;

    // Loads the two pages with the current login, in normal and in editing mode, and compares their HTML.
    private const string Script = """
        function add(group, name, outcome, expected, actual) {
          var row = document.getElementById('results').insertRow();
          [outcome, group, name, expected, actual].forEach(function (text, index) {
            var cell = row.insertCell(); cell.textContent = text; if (index === 0) cell.className = text;
          });
        }
        async function load(name, mode) {
          try {
            var response = await fetch(pages[name] + '&sc_mode=' + mode, { credentials: 'same-origin', cache: 'no-store' });
            var text = await response.text();
            var start = text.indexOf('<!--CHECK-START-->'), end = text.indexOf('<!--CHECK-END-->');
            return start < 0 || end < 0
              ? 'ERROR: HTTP ' + response.status + ' ' + text.replace(/<style[\s\S]*?<\/style>/g, '').slice(0, 1500)
              : text.slice(start + 18, end).trim();
          } catch (error) { return 'ERROR: ' + error; }
        }
        // Sitecore gives each field on a page its own number.
        function clean(html) { return html.replace(/(fld_[0-9A-F]+_[0-9A-F]+_[\w-]+?_\d+_[0-9a-f]*_)\d+/gi, '$1N'); }
        function part(html, tag) { var match = html.match(new RegExp('<' + tag + '>[\\s\\S]*?</' + tag + '>')); return match ? match[0] : html; }
        async function run() {
          var before = await load('before', 'normal'), after = await load('after', 'normal');
          var filled = before.indexOf('Filled title') >= 0 && before.indexOf('Second slide') >= 0;
          add('Page', 'Shows the content, Glass class', filled ? 'Passed' : 'Failed', 'Filled title and Second slide', before);
          add('Page', 'The same HTML, converted class', filled && before === after ? 'Passed' : 'Failed', before, after);
          // Sitecore changes the addresses of its icons after their first use.
          await load('before', 'edit');
          before = clean(await load('before', 'edit')); after = clean(await load('after', 'edit'));
          [['h1', 'Text of the model'], ['h2', 'Text through an interface'], ['h5', 'Text of a nested item'], ['h3', 'RenderImage'], ['h4', 'RenderLink']].forEach(function (check) {
            var expected = part(before, check[0]), actual = part(after, check[0]);
            var editable = /scFieldValue/.test(expected);
            add('Editing', check[1], editable && expected === actual ? 'Passed' : 'Failed', expected, actual);
          });
          var frame = before.slice(before.indexOf('</ul>')), other = after.slice(after.indexOf('</ul>'));
          add('Editing', 'Edit frame', /scEditFrame|chrome/i.test(frame) && frame === other ? 'Passed' : 'Failed', frame, other);
          await load('before', 'normal');
          var counts = {};
          Array.from(document.querySelectorAll('#results td:first-child')).forEach(function (cell) { counts[cell.textContent] = (counts[cell.textContent] || 0) + 1; });
          document.getElementById('summary').textContent = Object.keys(counts).map(function (key) { return key + ': ' + counts[key]; }).join(', ');
          document.getElementById('copy').disabled = false;
        }
        function copyResults() {
          var area = document.createElement('textarea');
          area.value = document.getElementById('site').textContent + '\n' + document.getElementById('summary').textContent + '\n'
            + Array.from(document.querySelectorAll('#results tr')).map(function (row) {
              return Array.from(row.cells).map(function (cell) { return cell.textContent.replace(/\s+/g, ' '); }).join(' | ');
            }).join('\n');
          document.body.appendChild(area); area.select(); document.execCommand('copy'); area.remove();
        }
        run();
        """;

    /// <inheritdoc/>
    protected override void Render(HtmlTextWriter writer)
    {
        var html = new StringBuilder("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\">")
            .Append("<title>Axlis.ORM.Bridge.GlassMapper check</title><style>").Append(Style)
            .Append("</style></head><body><h1>Axlis.ORM.Bridge.GlassMapper check</h1>");
        if (Sitecore.Context.User?.IsAdministrator == true)
        {
            WriteBody(html);
        }
        else
        {
            Response.StatusCode = 403;
            Response.TrySkipIisCustomErrors = true;
            html.Append("<p>Log in to Sitecore as an administrator first, then open this page again.</p>");
        }

        writer.Write(html.Append("</body></html>").ToString());
    }

    private static string Encode(string? text) => HttpUtility.HtmlEncode(text);

    private static string GetUrl(string id) => $"/?sc_itemid={HttpUtility.UrlEncode(id)}&sc_database=master&sc_lang=en";

    private static string Button(string action, string text)
        => $"<form method=\"post\"><input type=\"hidden\" name=\"action\" value=\"{action}\"><button>{text}</button></form> ";

    private void WriteBody(StringBuilder html)
    {
        html.Append("<p>").Append(Button("run", "Create test items and run")).Append(Button("delete", "Delete test items")).Append("</p>");
        var action = IsOwnPost() ? Request.Form["action"] : null;
        if (action == null)
        {
            html.Append("<p>The test items are in folders with the name <code>AxlisGlassBridge</code>, in the content, the ")
                .Append("media library and the templates, in master and web. They ")
                .Append(TestItems.Exist ? "exist." : "do not exist yet.").Append("</p>");
            return;
        }

        Server.ScriptTimeout = 300;
        try
        {
            if (action == "delete")
            {
                TestItems.Delete();
                html.Append("<p>The test items are deleted.</p>");
                return;
            }

            TestItems.Create();
        }
        catch (Exception ex)
        {
            html.Append("<pre class=\"Failed\">").Append(Encode(ex.ToString())).Append("</pre>");
            return;
        }

        WriteResults(html, new BridgeChecks().Run());
    }

    private void WriteResults(StringBuilder html, IReadOnlyList<Result> results)
    {
        html.Append("<p id=\"site\">Sitecore ").Append(Encode(Sitecore.Configuration.About.GetVersionNumber(true)))
            .Append(", Glass Mapper ").Append(typeof(SitecoreService).Assembly.GetName().Version)
            .Append("</p><p><b id=\"summary\">Comparing the pages...</b> <button id=\"copy\" disabled onclick=\"copyResults()\">Copy results</button></p>")
            .Append("<table id=\"results\"><tr><th>Result</th><th>Group</th><th>Check</th><th>Expected</th><th>Actual</th></tr>");
        foreach (var result in results)
        {
            html.Append($"<tr><td class=\"{result.Outcome}\">{result.Outcome}</td><td>{result.Group}</td><td>{Encode(result.Name)}</td>")
                .Append($"<td>{Encode(result.Expected)}</td><td>{Encode(result.Actual)}</td></tr>");
        }

        html.Append("</table><script>var pages = { before: '").Append(GetUrl(Ids.BeforePage))
            .Append("', after: '").Append(GetUrl(Ids.AfterPage)).Append("' };").Append(Script).Append("</script>");
    }

    /// <summary>Only a button of this page may change something.</summary>
    private bool IsOwnPost()
        => Request.HttpMethod == "POST" && Request.UrlReferrer?.Authority == Request.Url.Authority;
}
