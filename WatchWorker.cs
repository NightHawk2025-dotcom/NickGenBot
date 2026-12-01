using System.Net;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types.Enums;

namespace NickGenBot;

/// <summary>
/// Фоновий моніторинг: періодично перевіряє імена зі списків спостереження
/// і пише користувачам, коли ім'я звільнилося.
/// Змінні середовища: WATCH_INTERVAL_MIN (за замовчуванням 5), WATCH_BATCH (імен за цикл, 40).
/// </summary>
public static class WatchWorker
{
    public static async Task RunAsync(ITelegramBotClient bot, UsernameChecker checker, CancellationToken ct)
    {
        var intervalMin = int.TryParse(Environment.GetEnvironmentVariable("WATCH_INTERVAL_MIN"), out var i) && i > 0 ? i : 5;
        var batch = int.TryParse(Environment.GetEnvironmentVariable("WATCH_BATCH"), out var b) && b > 0 ? b : 40;

        Console.WriteLine($"[watch] моніторинг: кожні {intervalMin} хв, до {batch} імен за цикл");

        // Невелика затримка на старті, щоб бот встиг піднятися
        try { await Task.Delay(TimeSpan.FromSeconds(20), ct); }
        catch (OperationCanceledException) { return; }

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await CycleAsync(bot, checker, batch, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[watch] помилка циклу: {ex.Message}");
            }

            try { await Task.Delay(TimeSpan.FromMinutes(intervalMin), ct); }
            catch (OperationCanceledException) { return; }
        }
    }

    private static async Task CycleAsync(ITelegramBotClient bot, UsernameChecker checker, int batch, CancellationToken ct)
    {
        var names = await Shop.Store.WatchNamesAsync(batch, ct);
        if (names.Length == 0) return;

        foreach (var name in names)
        {
            ct.ThrowIfCancellationRequested();

            // Вільним вважаємо лише якщо два перевірки підряд (з паузою) це підтвердили
            if (await checker.CheckFreshAsync(name, ct) != UsernameStatus.Free) continue;
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            if (await checker.CheckFreshAsync(name, ct) != UsernameStatus.Free) continue;

            var users = await Shop.Store.WatchPopAsync(name, ct);
            Console.WriteLine($"[watch] @{name} вільний, сповіщаю {users.Length}");

            foreach (var userId in users)
            {
                await NotifyAsync(bot, userId, name, ct);
                await Task.Delay(TimeSpan.FromMilliseconds(50), ct);
            }
        }
    }

    private static async Task NotifyAsync(ITelegramBotClient bot, long userId, string name, CancellationToken ct)
    {
        var lang = await Users.LangAsync(userId, null, ct);
        var safe = WebUtility.HtmlEncode(name);

        var text = Loc.P(lang,
            $"🔔 <b>@{safe}</b> звільнився!\n\nШвидше створюй його в налаштуваннях Telegram, поки не забрав хтось інший.\n" +
            "<i>Перевірено щойно, але остаточно підтверджує лише Telegram.</i>",
            $"🔔 <b>@{safe}</b> is free now!\n\nGrab it in Telegram settings before someone else does.\n" +
            "<i>Just checked, but only Telegram can confirm it for sure.</i>");

        try
        {
            await bot.SendMessage(userId, text, parseMode: ParseMode.Html, cancellationToken: ct);
        }
        catch (ApiRequestException ex) when (ex.ErrorCode == 403)
        {
            Users.MarkBlocked(userId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Console.WriteLine($"[watch] не вдалося сповістити {userId}: {ex.Message}");
        }
    }
}
