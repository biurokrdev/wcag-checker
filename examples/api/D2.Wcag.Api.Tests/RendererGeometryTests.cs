using System.Globalization;
using System.Text;
using D2.Wcag.Api.Rendering;
using D2.Wcag.Tests;

namespace D2.Wcag.Api.Tests;

// Geometria schematu stron dla dokumentów użytkownika (podglądy wystąpień): liczba stron i prostokąt każdego elementu.
// Renderer rysuje też PDF raportu (tryb raportu); ten snapshot pilnuje, że zmiany na potrzeby raportu nie ruszają
// podglądów. Jak liczba stron PDF w api/*.report.txt, wynik zależy od czcionek systemu (Arial).
public class RendererGeometryTests
{
    public static IEnumerable<object[]> Documents() => new[] { "przyklad", "audit20-gaps", "edge" }.Select(d => new object[] { d });

    [Theory]
    [MemberData(nameof(Documents))]
    public void PreviewGeometry_MatchesSnapshot(string document)
    {
        using var renderer = new SchematicDocxRenderer(SnapshotCases.Load(document));

        var text = new StringBuilder();
        text.Append("strony: ").Append(renderer.PageCount).Append(", ").Append(renderer.PageWidthPx).Append(" × ").Append(renderer.PageHeightPx).Append(" px\n");
        foreach (var key in renderer.PlacementKeys.Order(StringComparer.Ordinal))
        {
            foreach (var placement in renderer.PlacementsOf(key))
            {
                var r = placement.Rect;
                text.Append(key).Append(" | ").Append(placement.Page).Append(" | ")
                    .Append(string.Join(' ', new[] { r.Left, r.Top, r.Right, r.Bottom }.Select(v => Math.Round(v).ToString(CultureInfo.InvariantCulture))))
                    .Append('\n');
            }
        }

        Snapshot.Match($"api/renderer/{document}.geometry.txt", text.ToString());
    }
}
