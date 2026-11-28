using D2.Wcag.Api.Contracts;
using D2.Wcag.Api.Reports;
using Microsoft.Extensions.Internal;
using Microsoft.Extensions.Options;

namespace D2.Wcag.Api.Tests;

// Magazyn raportów: wynik żyje tak długo, jak ktoś z niego korzysta (czas liczony od ostatniego użycia),
// a brak miejsca w pamięci usuwa raporty najdawniej używane, nie ten właśnie zapisany.
public class ReportStoreTests
{
    private sealed class FakeClock : ISystemClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 1, 1, 8, 0, 0, TimeSpan.Zero);
    }

    private static readonly ValidationResponse Response = System.Text.Json.JsonSerializer.Deserialize<ValidationResponse>(
        """{"findings":[]}""", new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;

    private static ReportStore Store(FakeClock clock, int lifetimeMinutes = 60, int megabytes = 256) =>
        new(Options.Create(new ReportStoreOptions { LifetimeMinutes = lifetimeMinutes, MaxTotalMegabytes = megabytes }), clock);

    [Fact]
    public void DefaultLifetime_CoversAWorkingDay()
    {
        Assert.Equal(480, new ReportStoreOptions().LifetimeMinutes);
    }

    [Fact]
    public void Report_StaysAvailable_AsLongAsItIsUsed()
    {
        var clock = new FakeClock();
        using var store = Store(clock);
        var id = store.Save("a.docx", [1, 2, 3], Response).Id;

        // Sześć godzin pracy z listą: każde użycie (podgląd, pobranie) odnawia czas, choć limit to godzina.
        for (var i = 0; i < 8; i++)
        {
            clock.UtcNow += TimeSpan.FromMinutes(45);
            Assert.Equal(id, store.Get(id).Id);
        }
    }

    [Fact]
    public void Report_Expires_WhenNotUsedForTheWholeLifetime()
    {
        var clock = new FakeClock();
        using var store = Store(clock);
        var id = store.Save("a.docx", [1, 2, 3], Response).Id;

        clock.UtcNow += TimeSpan.FromMinutes(61);

        Assert.Throws<ReportNotFoundException>(() => store.Get(id));
    }

    [Fact]
    public void NewReport_IsAlwaysStored_OlderOnesGiveWayWhenMemoryIsFull()
    {
        var clock = new FakeClock();
        using var store = Store(clock, megabytes: 1);
        var document = new byte[700 * 1024];

        var first = store.Save("a.docx", document, Response).Id;
        clock.UtcNow += TimeSpan.FromMinutes(1);
        var second = store.Save("b.docx", document, Response).Id;

        Assert.Equal(second, store.Get(second).Id);
        Assert.Throws<ReportNotFoundException>(() => store.Get(first));
    }
}
