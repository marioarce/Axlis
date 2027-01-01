using System.Text;
using System.Web;
using System.Web.UI;

namespace Axlis.Migration.Snapshot;

/// <summary>The page at <c>/AxlisSnapshot.aspx</c>. Only administrators can use it.</summary>
public class SnapshotPage : Page
{
    private const string Style = """
        body { font-family: sans-serif; margin: 2em; max-width: 60em; }
        label { display: block; margin: 0.6em 0; }
        input[type=text], textarea { width: 30em; max-width: 100%; display: block; }
        .Failed { color: #b00; white-space: pre-wrap; }
        """;

    // The file is in the page itself, so the server keeps nothing.
    private const string Script = """
        function download() {
          var button = document.getElementById('download');
          var bytes = Uint8Array.from(atob(button.dataset.file), function (c) { return c.charCodeAt(0); });
          var link = document.createElement('a');
          link.href = URL.createObjectURL(new Blob([bytes], { type: 'application/json' }));
          link.download = button.dataset.name;
          document.body.appendChild(link); link.click(); link.remove();
        }
        function copyResults() {
          var area = document.createElement('textarea');
          area.value = document.getElementById('summary').innerText;
          document.body.appendChild(area); area.select(); document.execCommand('copy'); area.remove();
        }
        """;

    private const string UploadForm = """
        <form method="post" enctype="multipart/form-data">
        <label>Mapping file, <code>axlis-migration.json</code> <input type="file" name="mapping"></label>
        <label>Earlier snapshot, for the second run. Models, items and settings then come from it. <input type="file" name="earlier"></label>
        <label>Where to look for items <input type="text" name="root" value="/sitecore/content"></label>
        <label>Items for each model <input type="text" name="count" value="20"></label>
        <label>Database <input type="text" name="database" value="web"></label>
        <label>Language <input type="text" name="language" value="en"></label>
        <label>Site <input type="text" name="site" value="website"></label>
        <label>Only these models, one name on each line. Empty: all. <textarea name="models" rows="4"></textarea></label>
        <label>Only if the classes have another namespace now: in model names, replace <input type="text" name="from"> with <input type="text" name="to"></label>
        <button>Take snapshot</button>
        </form>
        """;

    /// <inheritdoc/>
    protected override void Render(HtmlTextWriter writer)
    {
        var html = new StringBuilder("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\">")
            .Append("<title>Axlis snapshot</title><style>").Append(Style).Append("</style></head><body><h1>Axlis snapshot</h1>");
        if (Sitecore.Context.User?.IsAdministrator == true)
        {
            html.Append("<p>This page loads items through Glass Mapper and writes what every property of their models returns ")
                .Append("to a file. It saves nothing in Sitecore, but the getters of your classes run.</p>")
                .Append("<p><b>The file has content of the site.</b> Keep it out of source control and of shared folders. ")
                .Append("Delete this page and its assembly after the migration.</p>");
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

    private void WriteBody(StringBuilder html)
    {
        // Only a button of this page may start a run.
        if (Request.HttpMethod == "POST" && Request.UrlReferrer?.Authority == Request.Url.Authority)
        {
            Server.ScriptTimeout = 600;
            try
            {
                Run(html);
            }
            catch (Exception ex)
            {
                html.Append("<p class=\"Failed\">No file was made. ").Append(Encode($"{ex.GetType().Name}: {ex.Message}")).Append("</p>");
            }
        }

        html.Append(UploadForm);
    }

    private void Run(StringBuilder html)
    {
        var earlierText = ReadUpload("earlier");
        var request = new SnapshotRequest
        {
            Mapping = ReadUpload("mapping"),
            Earlier = earlierText.Length == 0 ? null : SnapshotJson.Read(earlierText),
            Root = Input("root"),
            Count = int.TryParse(Input("count"), out var count) && count > 0
                ? count
                : throw new FormatException("The number of items has to be 1 or more."),
            Database = Input("database"),
            Language = Input("language"),
            Site = Input("site"),
            ReplaceFrom = Input("from"),
            ReplaceTo = Input("to"),
        };
        if (request.Earlier == null && request.Mapping.Length == 0)
        {
            throw new InvalidOperationException("Choose a mapping file or an earlier snapshot.");
        }

        foreach (var name in Input("models").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            request.OnlyModels.Add(name.Trim());
        }

        var snapshot = new SiteSnapshot();
        var file = snapshot.Take(request);
        var json = SnapshotJson.Write(file);
        var items = file.Models.SelectMany(model => model.Items).ToList();

        html.Append("<div id=\"summary\"><p><b>Snapshot:</b> Sitecore ").Append(Encode(file.Sitecore))
            .Append(", Glass Mapper ").Append(Encode(file.GlassMapper)).Append(", ").Append(file.Models.Count).Append(" models, ")
            .Append(items.Count).Append(" items, ").Append(items.Count(item => item.Properties == null)).Append(" not returned by Glass Mapper, ")
            .Append(items.Sum(item => item.Properties?.Values.Count(node => node.Error != null) ?? 0)).Append(" properties with an error.</p>");
        html.Append("<ul>");
        foreach (var line in snapshot.Classes.Describe(request.Earlier != null))
        {
            html.Append("<li>").Append(Encode(line)).Append("</li>");
        }

        html.Append("</ul>");
        if (request.Earlier != null)
        {
            html.Append("<p><b>Compared with the earlier snapshot: ")
                .Append(json == earlierText.TrimStart('\uFEFF') ? "the two files are the same." : "the two files are different.")
                .Append("</b></p>");
        }

        if (snapshot.NotTested.Count > 0)
        {
            html.Append("<p>Not tested:</p><ul>");
            foreach (var reason in snapshot.NotTested)
            {
                html.Append("<li>").Append(Encode(reason)).Append("</li>");
            }

            html.Append("</ul>");
        }

        html.Append("</div><p><button type=\"button\" id=\"download\" onclick=\"download()\" data-name=\"axlis-snapshot-")
            .Append(DateTime.Now.ToString("yyyyMMdd-HHmmss")).Append(".json\" data-file=\"")
            .Append(Convert.ToBase64String(new UTF8Encoding(false).GetBytes(json)))
            .Append("\">Download snapshot</button> <button type=\"button\" onclick=\"copyResults()\">Copy results</button></p>")
            .Append("<script>").Append(Script).Append("</script>");
    }

    private string Input(string name) => Request.Form[name]?.Trim() ?? string.Empty;

    private string ReadUpload(string name)
    {
        var upload = Request.Files[name];
        if (upload == null || upload.ContentLength == 0)
        {
            return string.Empty;
        }

        using var reader = new StreamReader(upload.InputStream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
