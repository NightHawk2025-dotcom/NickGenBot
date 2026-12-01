using System.Collections.Concurrent;

namespace NickGenBot;

/// <summary>Мова користувача (таблиця bot_users), адміни, лічильники використання.</summary>
public static class Users
{
    private sealed record Entry(string Lang, DateTime At);

    private static readonly ConcurrentDictionary<long, Entry> Cache = new();
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(1);

    /// <summary>
    /// Мова користувача. Раз на годину (або з force) оновлює last_seen і знімає позначку blocked.
    /// Якщо БД недоступна — працює на кеші чи на мові Telegram, бот не зупиняється.
    /// </summary>
    public static async Task<string> LangAsync(long userId, string? telegramLang, CancellationToken ct, bool force = false)
    {
        Cache.TryGetValue(userId, out var cached);

        if (!force && cached is not null && DateTime.UtcNow - cached.At < Ttl)
            return cached.Lang;

        try
        {
            var lang = Loc.Norm(await Shop.Store.TouchUserAsync(userId, DefaultFor(telegramLang), ct));
            Cache[userId] = new Entry(lang, DateTime.UtcNow);
            return lang;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Console.WriteLine($"[users] touch failed: {ex.Message}");
            return cached?.Lang ?? DefaultFor(telegramLang);
        }
    }

    /// <summary>Мова без звернення до БД (для місць із жорстким таймаутом, як-от pre-checkout).</summary>
    public static string LangCached(long userId, string? telegramLang) =>
        Cache.TryGetValue(userId, out var e) ? e.Lang : DefaultFor(telegramLang);

    public static async Task SetLangAsync(long userId, string lang, CancellationToken ct)
    {
        lang = Loc.Norm(lang);
        Cache[userId] = new Entry(lang, DateTime.UtcNow);
        await Shop.Store.SetLangAsync(userId, lang, ct);
    }

    // Українська, російська й білоруська — українським інтерфейсом, решта — англійським
    private static string DefaultFor(string? telegramLang) =>
        telegramLang is not null &&
        (telegramLang.StartsWith("uk", StringComparison.OrdinalIgnoreCase) ||
         telegramLang.StartsWith("ru", StringComparison.OrdinalIgnoreCase) ||
         telegramLang.StartsWith("be", StringComparison.OrdinalIgnoreCase))
            ? Loc.Uk
            : Loc.En;

    // ───────────── Адміни: ADMIN_IDS=123456,789012 ─────────────

    private static readonly HashSet<long> Admins = (Environment.GetEnvironmentVariable("ADMIN_IDS") ?? "")
        .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(s => long.TryParse(s, out var id) ? id : 0)
        .Where(id => id != 0)
        .ToHashSet();

    public static bool IsAdmin(long userId) => Admins.Contains(userId);
    public static IReadOnlyCollection<long> AdminIds => Admins;

    // ───────────── Статистика використання (не блокує обробку) ─────────────

    public static void Hit(string key)
    {
        _ = Task.Run(async () =>
        {
            try { await Shop.Store.HitAsync(key, CancellationToken.None); }
            catch { /* статистика не критична */ }
        });
    }

    public static void MarkBlocked(long userId)
    {
        _ = Task.Run(async () =>
        {
            try { await Shop.Store.MarkBlockedAsync(userId, CancellationToken.None); }
            catch { /* не критично */ }
        });
    }
}
