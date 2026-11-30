using D2.Wcag.Api.Contracts;
using Microsoft.Extensions.Caching.Memory;

namespace D2.Wcag.Api.Reports;

// Raport wygasł albo nigdy nie istniał: ekran prosi o ponowne wczytanie pliku.
public sealed class ReportNotFoundException(string id) : Exception($"Raport „{id}” nie istnieje albo wygasł; wczytaj dokument ponownie.");

/// <summary>Dokument i pełny wynik walidacji, trzymane w pamięci procesu (bez zapisu na dysk ani do GCS), żeby ekran mógł dociągać podglądy wystąpień i eksportować raport.</summary>
public sealed record StoredReport(string Id, string FileName, byte[] Document, ValidationResponse Response, DateTimeOffset CreatedAt)
{
    public IReadOnlyList<FindingDto> Findings => Response.Findings;
}

public sealed class ReportStoreOptions
{
    public const string Section = "Reports";

    /// <summary>
    /// Po jakim czasie od ostatniego użycia raport (i dokument) znika z pamięci. Czas liczy się od nowa przy każdym
    /// podglądzie wystąpienia i każdym pobraniu raportu albo kopii z komentarzami, więc praca nad długą listą zgłoszeń
    /// nie kończy się wygaśnięciem w połowie.
    /// </summary>
    public int LifetimeMinutes { get; set; } = 480;

    /// <summary>Łączny rozmiar dokumentów w pamięci; najstarsze wypadają, gdy się nie mieszczą.</summary>
    public int MaxTotalMegabytes { get; set; } = 256;
}

// Wspólny zapis obu magazynów (Word i Excel): czas życia liczony od ostatniego użycia, a gdy wpis nie mieści się
// w limicie pamięci, najdawniej używane raporty ustępują miejsca nowemu (świeży wynik nie może „wygasnąć” od razu).
internal static class ReportCache
{
    public static void Store<T>(MemoryCache cache, string id, T report, long size, TimeSpan lifetime)
        where T : class
    {
        var entry = new MemoryCacheEntryOptions { Size = size, SlidingExpiration = lifetime };
        cache.Set(id, report, entry);

        // Compact liczy udział we wpisach (nie w rozmiarze), stąd coraz większe porcje aż do opróżnienia magazynu.
        foreach (var share in new[] { 0.25, 0.5, 1.0 })
        {
            if (cache.TryGetValue(id, out T? _))
            {
                return;
            }

            cache.Compact(share);
            cache.Set(id, report, entry);
        }
    }
}

public interface IReportStore
{
    StoredReport Save(string fileName, byte[] document, ValidationResponse response);

    StoredReport Get(string id);
}

public sealed class ReportStore : IReportStore, IDisposable
{
    private readonly MemoryCache _cache;
    private readonly TimeSpan _lifetime;

    public ReportStore(Microsoft.Extensions.Options.IOptions<ReportStoreOptions> options)
        : this(options, null)
    {
    }

    // Zegar podaje się tylko w testach (upływ czasu bez czekania).
    public ReportStore(Microsoft.Extensions.Options.IOptions<ReportStoreOptions> options, Microsoft.Extensions.Internal.ISystemClock? clock)
    {
        _cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = (long)options.Value.MaxTotalMegabytes * 1024 * 1024, Clock = clock });
        _lifetime = TimeSpan.FromMinutes(Math.Max(1, options.Value.LifetimeMinutes));
    }

    public StoredReport Save(string fileName, byte[] document, ValidationResponse response)
    {
        var id = Guid.NewGuid().ToString("N");
        var report = new StoredReport(id, fileName, document, response.WithReportId(id), DateTimeOffset.UtcNow);
        ReportCache.Store(_cache, report.Id, report, Math.Max(1, document.Length), _lifetime);
        return report;
    }

    public StoredReport Get(string id) => _cache.TryGetValue(id, out StoredReport? report) && report is not null ? report : throw new ReportNotFoundException(id);

    public void Dispose() => _cache.Dispose();
}
