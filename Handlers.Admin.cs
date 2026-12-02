using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using static NickGenBot.Loc;

namespace NickGenBot;

// Команди власника: /stats, /broadcast, /refund. Доступні лише ID з ADMIN_IDS. Тексти — українською.
public static partial class Handlers
{
    private static readonly ConcurrentDictionary<long, string> PendingBroadcast = new();
    private static int _broadcastRunning;

    /// <summary>true — команду оброблено.</summary>
    private static async Task<bool> OnAdminCommandAsync(
        ITelegramBotClient bot, Message msg, long userId, string cmd, string arg, CancellationToken ct)
    {
        var chatId = msg.Chat.Id;

        switch (cmd)
        {
            case "/stats":
                await SendStatsAsync(bot, chatId, ct);
                return true;

            case "/broadcast":
                await PrepareBroadcastAsync(bot, userId, chatId, arg, ct);
                return true;

            case "/gifts":
            case "/gift":
                await GiftsCommandAsync(bot, chatId, arg, ct);
                return true;

            case "/refund":
                await RefundCommandAsync(bot, chatId, arg, ct);
                return true;

            default:
                return false;
        }
    }

    // ═════════════ 📊 /stats ═════════════

    private static async Task SendStatsAsync(ITelegramBotClient bot, long chatId, CancellationToken ct)
    {
        JsonElement r;
        try
        {
            r = await Shop.Store.GetStatsAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await SendAsync(bot, chatId, $"❌ Не вдалося отримати статистику: {WebUtility.HtmlEncode(ex.Message)}", null, ct);
            return;
        }

        static string Lines(JsonElement e, string prop, string stripPrefix)
        {
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(prop, out var arr) || arr.ValueKind != JsonValueKind.Array)
                return "—";

            var items = arr.EnumerateArray()
                .Select(x => $"{WebUtility.HtmlEncode(x.Str("key").Replace(stripPrefix, ""))}: <b>{x.Num("hits")}</b>")
                .ToList();
            return items.Count == 0 ? "—" : string.Join("\n", items.Select(i => "• " + i));
        }

        var sb = new StringBuilder();
        sb.AppendLine("📊 <b>Статистика NickGenBot</b>");
        sb.AppendLine();
        sb.AppendLine($"👥 Користувачів: <b>{r.Num("users")}</b> (нових: 24 год — {r.Num("new_24h")}, 7 днів — {r.Num("new_7d")})");
        sb.AppendLine($"🟢 Активних за 24 год: <b>{r.Num("active_24h")}</b>");
        sb.AppendLine($"🚫 Заблокували бота: <b>{r.Num("blocked")}</b> · 🇬🇧 англійською: <b>{r.Num("en_users")}</b>");
        sb.AppendLine();
        sb.AppendLine($"💰 Оплат: <b>{r.Num("pay_count")}</b> від <b>{r.Num("buyers")}</b> покупців");
        sb.AppendLine($"⭐ Зірок: <b>{r.Num("pay_stars")}</b> (24 год — {r.Num("pay_stars_24h")}, 7 днів — {r.Num("pay_stars_7d")})");
        sb.AppendLine($"↩️ Повернень: <b>{r.Num("refunds")}</b> на ⭐{r.Num("refund_stars")}");
        sb.AppendLine();
        sb.AppendLine($"🎁 Щоденних наборів сьогодні: <b>{r.Num("daily_today")}</b>");
        sb.AppendLine($"👁 Моніторинг: <b>{r.Num("watch_rows")}</b> підписок на <b>{r.Num("watch_names")}</b> імен");
        sb.AppendLine();
        sb.AppendLine("🎨 <b>Популярні стилі (7 днів)</b>");
        sb.AppendLine(Lines(r, "styles", "style:"));
        sb.AppendLine();
        sb.AppendLine("🧰 <b>Функції (7 днів)</b>");
        sb.AppendLine(Lines(r, "features", "feat:"));
        sb.AppendLine();
        sb.Append("<i>Оплати враховуються з моменту, коли ввімкнено журнал star_payments.</i>");

        await SendAsync(bot, chatId, sb.ToString(), null, ct);
    }

    // ═════════════ 📣 /broadcast ═════════════

    private static async Task PrepareBroadcastAsync(
        ITelegramBotClient bot, long userId, long chatId, string text, CancellationToken ct)
    {
        if (text.Length == 0)
        {
            await SendAsync(bot, chatId,
                "📣 <b>Розсилка</b>\n\nНапиши: <code>/broadcast текст повідомлення</code>\n" +
                "Підтримується HTML: &lt;b&gt;, &lt;i&gt;, &lt;code&gt;, &lt;a href=\"…\"&gt;. Перед відправкою покажу попередній перегляд.",
                null, ct);
            return;
        }

        // Показуємо точно те, що отримають користувачі; якщо HTML зламаний — зрозуміємо одразу
        try
        {
            await SendAsync(bot, chatId, text, null, ct);
        }
        catch (ApiRequestException ex)
        {
            await SendAsync(bot, chatId,
                $"❌ Telegram не прийняв текст: {WebUtility.HtmlEncode(ex.Message)}\nПеревір HTML-теги й екрануй &lt; та &amp; як окремі символи.", null, ct);
            return;
        }

        var count = await Shop.Store.BroadcastCountAsync(ct);
        PendingBroadcast[userId] = text;

        var kb = new InlineKeyboardMarkup(
        [
            [
                InlineKeyboardButton.WithCallbackData($"✅ Надіслати ({count})", "x:bc:go"),
                InlineKeyboardButton.WithCallbackData("❌ Скасувати", "x:bc:no"),
            ],
        ]);

        await SendAsync(bot, chatId,
            $"Це попередній перегляд. Надіслати <b>{count}</b> користувачам (без тих, хто заблокував бота)?\n" +
            "<i>У розсилці лише ті, хто вже писав боту після оновлення з таблицею bot_users.</i>", kb, ct);
    }

    private static async Task OnAdminCallbackAsync(
        ITelegramBotClient bot, long userId, Message msg, string[] parts, CancellationToken ct)
    {
        if (!Users.IsAdmin(userId)) return;
        if (parts.Length != 3 || parts[1] != "bc") return;

        if (parts[2] == "no")
        {
            PendingBroadcast.TryRemove(userId, out _);
            await EditAsync(bot, msg, "❌ Розсилку скасовано.", null, ct);
            return;
        }

        if (!PendingBroadcast.TryRemove(userId, out var text))
        {
            await EditAsync(bot, msg, "Немає тексту для розсилки (можливо, бот перезапускався). Надішли /broadcast ще раз.", null, ct);
            return;
        }

        await EditAsync(bot, msg, "🚀 Розсилку запущено…", null, ct);

        var chatId = msg.Chat.Id;
        _ = Task.Run(async () =>
        {
            try { await RunBroadcastAsync(bot, chatId, text); }
            catch (Exception ex) { Console.WriteLine($"[broadcast error] {ex}"); }
        });
    }

    private enum SendResult { Sent, Blocked, Failed }

    private static async Task RunBroadcastAsync(ITelegramBotClient bot, long adminChat, string text)
    {
        if (Interlocked.CompareExchange(ref _broadcastRunning, 1, 0) != 0)
        {
            await SendAsync(bot, adminChat, "⚠️ Інша розсилка ще триває. Дочекайся її завершення.", null, CancellationToken.None);
            return;
        }

        try
        {
            var total = await Shop.Store.BroadcastCountAsync(CancellationToken.None);
            var progress = await SendAsync(bot, adminChat, $"📣 Розсилка: 0 / {total}", null, CancellationToken.None);

            long after = 0;
            int sent = 0, blocked = 0, failed = 0;
            var started = DateTime.UtcNow;

            while (true)
            {
                var ids = await Shop.Store.BroadcastTargetsAsync(after, 200, CancellationToken.None);
                if (ids.Length == 0) break;

                foreach (var id in ids)
                {
                    after = id;

                    switch (await TrySendAsync(bot, id, text))
                    {
                        case SendResult.Sent: sent++; break;
                        case SendResult.Blocked: blocked++; break;
                        default: failed++; break;
                    }

                    // ~25 повідомлень на секунду: безпечно нижче ліміту Telegram (30/с)
                    await Task.Delay(TimeSpan.FromMilliseconds(40));

                    var done = sent + blocked + failed;
                    if (done % 250 == 0)
                    {
                        try { await EditAsync(bot, progress, $"📣 Розсилка: {done} / {total}", null, CancellationToken.None); }
                        catch { /* не критично */ }
                    }
                }
            }

            var secs = (int)(DateTime.UtcNow - started).TotalSeconds;
            await SendAsync(bot, adminChat,
                $"✅ <b>Розсилку завершено</b> за {secs} с\n\n📨 Доставлено: <b>{sent}</b>\n🚫 Заблокували бота: <b>{blocked}</b> (позначено, більше не отримують)\n⚠️ Інші помилки: <b>{failed}</b>",
                null, CancellationToken.None);
        }
        finally
        {
            Interlocked.Exchange(ref _broadcastRunning, 0);
        }
    }

    private static async Task<SendResult> TrySendAsync(ITelegramBotClient bot, long userId, string text)
    {
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                await bot.SendMessage(userId, text, parseMode: ParseMode.Html);
                return SendResult.Sent;
            }
            catch (ApiRequestException ex) when (ex.ErrorCode == 429)
            {
                var wait = ex.Parameters?.RetryAfter ?? 5;
                await Task.Delay(TimeSpan.FromSeconds(wait + 1));
            }
            catch (ApiRequestException ex) when (
                ex.ErrorCode == 403 ||
                (ex.ErrorCode == 400 && ex.Message.Contains("chat not found", StringComparison.OrdinalIgnoreCase)))
            {
                // 403: користувач заблокував бота або акаунт видалено
                Users.MarkBlocked(userId);
                return SendResult.Blocked;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[broadcast] {userId}: {ex.Message}");
                return SendResult.Failed;
            }
        }

        return SendResult.Failed;
    }

    // ═════════════ 🎁 /gifts, /gift ═════════════

    private static async Task GiftsCommandAsync(ITelegramBotClient bot, long chatId, string arg, CancellationToken ct)
    {
        var split = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (split.Length == 2 && int.TryParse(split[0], out var sets) && int.TryParse(split[1], out var weight)
            && sets is >= 1 and <= 50 && weight is >= 0 and <= 1000)
        {
            await Shop.Store.GiftSetAsync(sets, weight, ct);
        }
        else if (split.Length > 0)
        {
            await SendAsync(bot, chatId,
                "Формат: <code>/gift НАБОРІВ ВАГА</code>\nПриклад: <code>/gift 2 25</code> — подарунок «2 набори» з вагою 25.\n" +
                "Вага 0 прибирає подарунок. Набори: 1–50.", null, ct);
            return;
        }

        var list = await Shop.Store.GiftsListAsync(ct);
        long total = 0;
        if (list.ValueKind == JsonValueKind.Array)
            foreach (var g in list.EnumerateArray()) total += g.Num("weight");

        var sb = new StringBuilder();
        sb.AppendLine("🎁 <b>Щоденні подарунки</b>");
        sb.AppendLine("Кожному користувачу раз на добу випадає один із них (шанс = вага / сума ваг).");
        sb.AppendLine();

        if (total == 0)
            sb.AppendLine("Пул порожній — видається 1 набір.");
        else
            foreach (var g in list.EnumerateArray())
                sb.AppendLine($"• <b>{g.Num("sets")}</b> {SetWord(Uk, (int)g.Num("sets"))} — вага {g.Num("weight")} (<b>{g.Num("weight") * 100.0 / total:0.#}%</b>)");

        sb.AppendLine();
        sb.Append("Змінити: <code>/gift 3 5</code> · прибрати: <code>/gift 3 0</code>. Кожен 7-й день стріку додає ще +1 набір.");
        await SendAsync(bot, chatId, sb.ToString(), null, ct);
    }

    // ═════════════ ↩️ /refund ═════════════

    private static async Task RefundCommandAsync(ITelegramBotClient bot, long chatId, string arg, CancellationToken ct)
    {
        if (arg.Length == 0)
        {
            var recent = await Shop.Store.RecentPaymentsAsync(10, ct);

            var sb = new StringBuilder();
            sb.AppendLine("↩️ <b>Повернення Stars</b>");
            sb.AppendLine();
            sb.AppendLine("Напиши: <code>/refund charge_id</code>");
            sb.AppendLine();
            sb.AppendLine("<b>Останні оплати:</b>");

            var any = false;
            if (recent.ValueKind == JsonValueKind.Array)
            {
                foreach (var p in recent.EnumerateArray())
                {
                    any = true;
                    var mark = p.Flag("refunded") ? " ↩️ повернено" : "";
                    sb.AppendLine($"<code>{WebUtility.HtmlEncode(p.Str("charge_id"))}</code>");
                    sb.AppendLine($"   користувач <code>{p.Num("user_id")}</code> · ⭐{p.Num("stars")} · {p.Num("sets")} наб.{mark}");
                }
            }
            if (!any) sb.AppendLine("Поки порожньо. Журнал веде оплати з моменту оновлення.");

            await SendAsync(bot, chatId, sb.ToString(), null, ct);
            return;
        }

        var charge = arg.Trim();
        var mark2 = await Shop.Store.RefundMarkAsync(charge, ct);

        if (!mark2.Flag("ok"))
        {
            var reason = mark2.Str("reason") == "already_refunded"
                ? "Цей платіж уже повернуто."
                : "Платіж із таким charge_id не знайдено в журналі star_payments.";
            await SendAsync(bot, chatId, $"❌ {reason}", null, ct);
            return;
        }

        var userId = mark2.Num("user_id");
        var sets = (int)mark2.Num("sets");
        var stars = mark2.Num("stars");

        try
        {
            await bot.RefundStarPayment(userId, charge, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Telegram не повернув зірки — знімаємо позначку, щоб можна було спробувати ще раз
            await Shop.Store.RefundUnmarkAsync(charge, CancellationToken.None);
            await SendAsync(bot, chatId, $"❌ Telegram не виконав повернення: {WebUtility.HtmlEncode(ex.Message)}", null, ct);
            return;
        }

        // Забираємо куплені набори з балансу, скільки ще не витрачено
        var removed = 0;
        for (var i = 0; i < sets; i++)
        {
            try
            {
                if (!await Shop.Store.TryConsumeAsync(userId, ct)) break;
                removed++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Console.WriteLine($"[refund] consume failed: {ex.Message}");
                break;
            }
        }

        await SendAsync(bot, chatId,
            $"✅ Повернено ⭐{stars} користувачу <code>{userId}</code>.\n" +
            $"З балансу знято наборів: <b>{removed}</b> з {sets}" +
            (removed < sets ? " (решту користувач уже витратив)." : "."), null, ct);

        // Попередити користувача його мовою
        try
        {
            var lang = await Users.LangAsync(userId, null, ct);
            await SendAsync(bot, userId,
                P(lang, $"↩️ Платіж повернуто: ⭐{stars} знову на твоєму рахунку Telegram.",
                        $"↩️ Payment refunded: ⭐{stars} are back on your Telegram balance."), null, ct);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[refund] не вдалося повідомити користувача: {ex.Message}");
        }
    }
}
