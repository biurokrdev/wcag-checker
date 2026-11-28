using D2.Wcag.Docx;
using D2.Wcag.Tests.Core;

namespace D2.Wcag.Tests.Final;

// Snapshoty wyniku biblioteki dla dokumentu finalnego (WcagDocumentKind.Final): tests/snapshots/lib/final/{doc}__{profil}.json.
// Osobny katalog, bo snapshoty szablonu (tests/snapshots/lib/*.json) nie zmieniają się po dodaniu rodzaju dokumentu.
public class FinalSnapshotTests
{
    private static readonly string[] Documents = ["clean", "final-clean", "final-leftovers"];

    private static readonly string[] Profiles = ["wcag", "firmowy20", "wcag+firmowy19", "wcag+firmowy20"];

    public static IEnumerable<object[]> Cases() =>
        from document in Documents
        from profile in Profiles
        select new object[] { document, profile };

    [Theory]
    [MemberData(nameof(Cases))]
    public void FinalValidationResult_MatchesSnapshot(string document, string profile)
    {
        var result = new WcagDocxValidator().Validate(
            SnapshotCases.Load(document),
            new WcagValidationProfile().WithStandards(SnapshotCases.StandardsOf(profile)).WithDocumentKind(WcagDocumentKind.Final));

        Snapshot.Match($"lib/final/{document}__{profile}.json", Snapshot.Json(new
        {
            documentKind = result.DocumentKind,
            result = LibrarySnapshotTests.Project(result),
        }));
    }
}
