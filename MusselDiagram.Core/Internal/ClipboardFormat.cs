namespace MusselDiagram.Internal;

using System.Net;
using System.Text;

internal static class ClipboardFormat
{
    public static string ToHtml(ClipboardContent content, string copyId)
    {
        var html = new StringBuilder("<div data-mussel-diagram=\"");
        html.Append(WebUtility.HtmlEncode(DiagramJsonFormat.ToJson(content.Elements, content.Index))).Append("\" data-mussel-copy=\"").Append(WebUtility.HtmlEncode(copyId)).Append("\">");
        foreach (var label in Labels(content))
        {
            html.Append("<div>").Append(WebUtility.HtmlEncode(label)).Append("</div>");
        }

        return html.Append("</div>").ToString();
    }

    public static string ToText(ClipboardContent content) => String.Join("\r\n", Labels(content));

    public static async Task<ClipboardContent?> ReadAsync(Stream stream, SchemaIndex index)
    {
        try
        {
            var document = await DiagramJsonFormat.ParseAsync(stream, default).ConfigureAwait(false);
            var snapshot = DiagramJsonFormat.Read(document, index, 0, skipAppRouter: true).Snapshot;
            return Clipboard.CopyAll(snapshot, index);
        }
        catch (DiagramException)
        {
            return null;
        }
    }

    private static IEnumerable<string> Labels(ClipboardContent content) =>
        content.Elements
            .Select(static x => x switch
            {
                DiagramBox box => box.Label,
                DiagramLink link => link.Label,
                _ => null
            })
            .Where(static x => !String.IsNullOrWhiteSpace(x))
            .Select(static x => x!.ReplaceLineEndings(" "));
}
