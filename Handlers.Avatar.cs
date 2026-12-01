using System.Collections.Concurrent;
using System.Net;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace NickGenBot;

// Аватари за описом
public static partial class Handlers
{
    private sealed record AvatarRequest(string Prompt, AvatarStyle Style);

    // Хто зараз має надіслати опис аватара наступним повідомленням
    private static readonly ConcurrentDictionary<long, DateTime> AwaitingAvatar = new();
    private static readonly ConcurrentDictionary<long, AvatarRequest> LastAvatar = new();
    private static readonly ConcurrentDictionary<long, DateTime> LastAvatarAt = new();
    private static readonly ConcurrentDictionary<long, (DateOnly Day, int Count)> AvatarDaily = new();
    private static readonly HashSet<long> AvatarBusy = [];

    private static readonly TimeSpan AvatarCooldown = TimeSpan.FromSeconds(15);

    private static int AvatarDailyLimit =>
        int.TryParse(Environment.GetEnvironmentVariable("AVATAR_DAILY_LIMIT"), out var n) && n > 0 ? n : 10;

    private static readonly string AvatarAskText =
        "🖼 <b>Аватар за описом</b>\n\n" +
        "Опиши, яким має бути аватар, і я його намалюю. Наприклад:\n" +
        "<code>лис у космічному скафандрі, неонове світло</code>\n\n" +
        "Можна українською, але англійською зазвичай виходить точніше.\n" +
        $"Надішли опис наступним повідомленням (до {AvatarGenerator.MaxPromptLength} символів).";

    private static InlineKeyboardMarkup BackToMenu() => new(
    [
        [InlineKeyboardButton.WithCallbackData("⬅️ Меню", "m")],
    ]);

    private static InlineKeyboardMarkup AvatarKeyboard() => new(
    [
        [InlineKeyboardButton.WithCallbackData("🔄 Ще варіант", "av:same")],
        [
            InlineKeyboardButton.WithCallbackData("⛩️ Аніме", $"av:{AvatarStyle.Anime}"),
            InlineKeyboardButton.WithCallbackData("👾 Піксель", $"av:{AvatarStyle.Pixel}"),
        ],
        [
            InlineKeyboardButton.WithCallbackData("🧸 3D", $"av:{AvatarStyle.ThreeD}"),
            InlineKeyboardButton.WithCallbackData("✏️ Мультфільм", $"av:{AvatarStyle.Cartoon}"),
        ],
        [InlineKeyboardButton.WithCallbackData("📷 Реалістично", $"av:{AvatarStyle.Realistic}")],
        [
            InlineKeyboardButton.WithCallbackData("✍️ Новий опис", "a"),
            InlineKeyboardButton.WithCallbackData("⬅️ Меню", "m"),
        ],
    ]);

    /// <summary>Просимо користувача надіслати опис (кнопка «Аватар» або /avatar без тексту).</summary>
    private static async Task AskAvatarAsync(ITelegramBotClient bot, long userId, Message? source, long chatId, CancellationToken ct)
    {
        AwaitingAvatar[userId] = DateTime.UtcNow;

        if (source is not null)
            await ReplaceOrSendAsync(bot, source, AvatarAskText, BackToMenu(), ct);
        else
            await SendAsync(bot, chatId, AvatarAskText, BackToMenu(), ct);
    }

    /// <summary>
    /// Запускає генерацію у фоні, щоб довгий запит до API не блокував обробку інших оновлень.
    /// </summary>
    private static void StartAvatar(ITelegramBotClient bot, long userId, long chatId, string description, AvatarStyle style, CancellationToken ct)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await GenerateAvatarAsync(bot, userId, chatId, description, style, ct);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[avatar error] {ex}");
            }
        }, CancellationToken.None);
    }

    private static async Task GenerateAvatarAsync(
        ITelegramBotClient bot, long userId, long chatId, string description, AvatarStyle style, CancellationToken ct)
    {
        description = description.Trim();

        if (description.Length < 3)
        {
            await SendAsync(bot, chatId, "Опиши трохи детальніше 🙂 Хоча б кілька слів.", BackToMenu(), ct);
            return;
        }

        if (description.Length > AvatarGenerator.MaxPromptLength)
        {
            await SendAsync(bot, chatId,
                $"Занадто довгий опис 😅 Вкладись у {AvatarGenerator.MaxPromptLength} символів (зараз {description.Length}).", BackToMenu(), ct);
            AwaitingAvatar[userId] = DateTime.UtcNow;
            return;
        }

        var now = DateTime.UtcNow;

        if (LastAvatarAt.TryGetValue(userId, out var last) && now - last < AvatarCooldown)
        {
            var left = (int)Math.Ceiling((AvatarCooldown - (now - last)).TotalSeconds);
            await SendAsync(bot, chatId, $"⏳ Зачекай {left} с перед наступним аватаром.", null, ct);
            return;
        }

        var today = DateOnly.FromDateTime(now);
        var used = AvatarDaily.TryGetValue(userId, out var daily) && daily.Day == today ? daily.Count : 0;
        if (used >= AvatarDailyLimit)
        {
            await SendAsync(bot, chatId,
                $"На сьогодні ліміт аватарів вичерпано ({AvatarDailyLimit}). Повертайся завтра 🌙", BackToMenu(), ct);
            return;
        }

        // Один запит на користувача одночасно
        lock (AvatarBusy)
        {
            if (!AvatarBusy.Add(userId)) return;
        }

        try
        {
            LastAvatarAt[userId] = now;
            LastAvatar[userId] = new AvatarRequest(description, style);
            AwaitingAvatar.TryRemove(userId, out _);

            var wait = await SendAsync(bot, chatId, "🎨 Малюю аватар… це може зайняти до хвилини.", null, ct);

            byte[] image;
            try
            {
                image = await AvatarGenerator.GenerateAsync(description, style, ct);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[avatar] generation failed: {ex.Message}");
                var retry = new InlineKeyboardMarkup(
                [
                    [InlineKeyboardButton.WithCallbackData("🔄 Спробувати ще раз", "av:same")],
                    [InlineKeyboardButton.WithCallbackData("⬅️ Меню", "m")],
                ]);
                await EditAsync(bot, wait, "😕 Не вдалося намалювати аватар. Сервіс зображень зараз недоступний чи перевантажений — спробуй за хвилину.", retry, ct);
                return;
            }

            var caption = $"🖼 <i>{WebUtility.HtmlEncode(description)}</i>";
            await using var stream = new MemoryStream(image);
            await bot.SendPhoto(
                chatId,
                InputFile.FromStream(stream, "avatar.jpg"),
                caption: caption,
                parseMode: ParseMode.Html,
                replyMarkup: AvatarKeyboard(),
                cancellationToken: ct);

            AvatarDaily[userId] = (today, used + 1);

            try { await bot.DeleteMessage(chatId, wait.MessageId, cancellationToken: ct); }
            catch { /* не критично */ }
        }
        finally
        {
            lock (AvatarBusy) AvatarBusy.Remove(userId);
        }
    }

    private static async Task OnAvatarCallbackAsync(
        ITelegramBotClient bot, long userId, Message msg, string[] parts, CancellationToken ct)
    {
        if (!LastAvatar.TryGetValue(userId, out var last))
        {
            await AskAvatarAsync(bot, userId, msg, msg.Chat.Id, ct);
            return;
        }

        var style = last.Style;
        if (parts.Length > 1 && parts[1] != "same" && Enum.TryParse<AvatarStyle>(parts[1], out var parsed))
            style = parsed;

        // Прибираємо кнопки зі старого фото, щоб не натискали двічі
        try { await bot.EditMessageReplyMarkup(msg.Chat.Id, msg.MessageId, null, cancellationToken: ct); }
        catch { /* не критично */ }

        StartAvatar(bot, userId, msg.Chat.Id, last.Prompt, style, ct);
    }

    /// <summary>
    /// Якщо повідомлення — фото (результат аватара), текст не відредагуєш: прибираємо кнопки і шлемо нове.
    /// Інакше — звичайне редагування.
    /// </summary>
    private static async Task ReplaceOrSendAsync(
        ITelegramBotClient bot, Message msg, string text, InlineKeyboardMarkup? kb, CancellationToken ct)
    {
        if (msg.Photo is { Length: > 0 })
        {
            try { await bot.EditMessageReplyMarkup(msg.Chat.Id, msg.MessageId, null, cancellationToken: ct); }
            catch { /* не критично */ }

            await SendAsync(bot, msg.Chat.Id, text, kb, ct);
        }
        else
        {
            await EditAsync(bot, msg, text, kb, ct);
        }
    }
}
