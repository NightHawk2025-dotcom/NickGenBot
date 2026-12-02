using System.Text.Json;

namespace NickGenBot;

// Нові RPC-функції з supabase.sql
public sealed partial class SupabaseStore
{
    // ───────────── Користувачі ─────────────

    public Task<string> TouchUserAsync(long userId, string defaultLang, CancellationToken ct) =>
        RpcAsync<string>("touch_user", new { p_user = userId, p_default_lang = defaultLang }, retry: true, ct);

    public Task<bool> SetLangAsync(long userId, string lang, CancellationToken ct) =>
        RpcAsync<bool>("set_lang", new { p_user = userId, p_lang = lang }, retry: true, ct);

    public Task<bool> MarkBlockedAsync(long userId, CancellationToken ct) =>
        RpcAsync<bool>("mark_blocked", new { p_user = userId }, retry: true, ct);

    public Task<bool> HitAsync(string key, CancellationToken ct) =>
        RpcAsync<bool>("hit", new { p_key = key }, retry: false, ct);

    // ───────────── Оплати ─────────────

    public Task<bool> LogPaymentAsync(long userId, Pack pack, string chargeId, CancellationToken ct) =>
        RpcAsync<bool>("log_payment",
            new { p_user = userId, p_charge = chargeId, p_pack = pack.Id, p_stars = pack.Stars, p_sets = pack.Sets },
            retry: true, ct);

    public Task<JsonElement> RefundMarkAsync(string chargeId, CancellationToken ct) =>
        RpcAsync<JsonElement>("refund_mark", new { p_charge = chargeId }, retry: false, ct);

    public Task<bool> RefundUnmarkAsync(string chargeId, CancellationToken ct) =>
        RpcAsync<bool>("refund_unmark", new { p_charge = chargeId }, retry: true, ct);

    public Task<JsonElement> RecentPaymentsAsync(int limit, CancellationToken ct) =>
        RpcAsync<JsonElement>("recent_payments", new { p_limit = limit }, retry: true, ct);

    // ───────────── Щоденний набір ─────────────

    public Task<JsonElement> GiftsListAsync(CancellationToken ct) =>
        RpcAsync<JsonElement>("gifts_list", new { }, retry: true, ct);

    /// <summary>weight = 0 прибирає подарунок із пулу.</summary>
    public Task<bool> GiftSetAsync(int sets, int weight, CancellationToken ct) =>
        RpcAsync<bool>("gift_set", new { p_sets = sets, p_weight = weight }, retry: false, ct);

    public Task<JsonElement> ClaimDailyAsync(long userId, CancellationToken ct) =>
        RpcAsync<JsonElement>("claim_daily", new { p_user = userId }, retry: false, ct);

    // ───────────── Моніторинг ─────────────

    /// <summary>"ok", "exists" або "limit".</summary>
    public Task<string> WatchAddAsync(long userId, string name, CancellationToken ct) =>
        RpcAsync<string>("watch_add", new { p_user = userId, p_name = name }, retry: false, ct);

    public Task<bool> WatchRemoveAsync(long userId, string name, CancellationToken ct) =>
        RpcAsync<bool>("watch_remove", new { p_user = userId, p_name = name }, retry: true, ct);

    public Task<string[]> WatchListAsync(long userId, CancellationToken ct) =>
        RpcAsync<string[]>("watch_list", new { p_user = userId }, retry: true, ct);

    public Task<string[]> WatchNamesAsync(int limit, CancellationToken ct) =>
        RpcAsync<string[]>("watch_names", new { p_limit = limit }, retry: true, ct);

    public Task<long[]> WatchPopAsync(string name, CancellationToken ct) =>
        RpcAsync<long[]>("watch_pop", new { p_name = name }, retry: false, ct);

    // ───────────── Розсилка і статистика ─────────────

    public Task<long> BroadcastCountAsync(CancellationToken ct) =>
        RpcAsync<long>("broadcast_count", new { }, retry: true, ct);

    public Task<long[]> BroadcastTargetsAsync(long after, int limit, CancellationToken ct) =>
        RpcAsync<long[]>("broadcast_targets", new { p_after = after, p_limit = limit }, retry: true, ct);

    public Task<JsonElement> GetStatsAsync(CancellationToken ct) =>
        RpcAsync<JsonElement>("get_stats", new { }, retry: true, ct);
}
