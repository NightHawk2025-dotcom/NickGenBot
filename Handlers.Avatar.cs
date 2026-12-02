using System.Collections.Concurrent;
using System.Net;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using static NickGenBot.Loc;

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

    private static string AvatarAskText(string lang) => P(lang,
        "🖼 <b>Аватар за описом</b>\n\n" +
        "Опиши, яким має бути аватар, і я його намалюю. Наприклад:\n" +
        "<code>лис у космічному скафандрі, неонове світло</code>\n\n" +
        "Можна українською, але англійською зазвичай виходить точніше.\n" +
        $"Надішли опис наступним повідомленням (до {AvatarGenerator.MaxPromptLength} символів).",

        "🖼 <b>Avatar from a description</b>\n\n" +
        "Describe what the avatar should look like and I'll draw it. For example:\n" +
        "<code>a fox in a space suit, neon light</code>\n\n" +
        "English usually gives more accurate results.\n" +
        $"Send the description in your next message (up to {AvatarGenerator.MaxPromptLength} characters).");

    private static InlineKeyboardMarkup BackToMenu(string lang) => new(
    [
        [InlineKeyboardButton.WithCallbackData(P(lang, "⬅️ Меню", "⬅️ Menu"), "m")],
    ]);

    private static InlineKeyboardMarkup AvatarKeyboard(string lang) => new(
    [
        [InlineKeyboardButton.WithCallbackData(P(lang, "🔄 Ще варіант", "🔄 Another one"), "av:same")],
        [
            InlineKeyboardButton.WithCallbackData(P(lang, "⛩️ Аніме", "⛩️ Anime"), $"av:{AvatarStyle.Anime}"),
            InlineKeyboardButton.WithCallbackData(P(lang, "👾 Піксель", "👾 Pixel"), $"av:{AvatarStyle.Pixel}"),
        ],
        [
            InlineKeyboardButton.WithCallbackData("🧸 3D", $"av:{AvatarStyle.ThreeD}"),
            InlineKeyboardButton.WithCallbackData(P(lang, "✏️ Мультфільм", "✏️ Cartoon"), $"av:{AvatarStyle.Cartoon}"),
        ],
        [
            InlineKeyboardButton.WithCallbackData(P(lang, "📷 Реалістично", "📷 Realistic"), $"av:{AvatarStyle.Realistic}"),
            InlineKeyboardButton.WithCallbackData(P(lang, "🏷 Логотип", "🏷 Logo"), $"av:{AvatarStyle.Logo}"),
        ],
        [
            InlineKeyboardButton.WithCallbackData(P(lang, "✍️ Новий опис", "✍️ New description"), "a"),
            InlineKeyboardButton.WithCallbackData(P(lang, "⬅️ Меню", "⬅️ Menu"), "m"),
        ],
    ]);

    /// <summary>Просимо користувача надіслати опис (кнопка «Аватар» або /avatar без тексту).</summary>
    private static async Task AskAvatarAsync(ITelegramBotClient bot, string lang, long userId, Message? source, long chatId, CancellationToken ct)
    {
        AwaitingAvatar[userId] = DateTime.UtcNow;

        if (source is not null)
            await ReplaceOrSendAsync(bot, source, AvatarAskText(lang), BackToMenu(lang), ct);
        else
            await SendAsync(bot, chatId, AvatarAskText(lang), BackToMenu(lang), ct);
    }

    /// <summary>
    /// Запускає генерацію у фоні, щоб довгий запит до API не блокував обробку інших оновлень.
    /// </summary>
    private static void StartAvatar(ITelegramBotClient bot, string lang, long userId, long chatId, string description, AvatarStyle style, CancellationToken ct)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await GenerateAvatarAsync(bot, lang, userId, chatId, description, style, ct);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[avatar error] {ex}");
            }
        }, CancellationToken.None);
    }

    private static async Task GenerateAvatarAsync(
        ITelegramBotClient bot, string lang, long userId, long chatId, string description, AvatarStyle style, CancellationToken ct)
    {
        description = description.Trim();

        if (description.Length < 3)
        {
            await SendAsync(bot, chatId, P(lang, "Опиши трохи детальніше 🙂 Хоча б кілька слів.", "Describe it in a bit more detail 🙂 At least a few words."), BackToMenu(lang), ct);
            return;
        }

        if (description.Length > AvatarGenerator.MaxPromptLength)
        {
            await SendAsync(bot, chatId,
                P(lang, $"Занадто довгий опис 😅 Вкладись у {AvatarGenerator.MaxPromptLength} символів (зараз {description.Length}).",
                        $"Description is too long 😅 Keep it within {AvatarGenerator.MaxPromptLength} characters (now {description.Length})."), BackToMenu(lang), ct);
            AwaitingAvatar[userId] = DateTime.UtcNow;
            return;
        }

        var now = DateTime.UtcNow;

        if (LastAvatarAt.TryGetValue(userId, out var last) && now - last < AvatarCooldown)
        {
            var left = (int)Math.Ceiling((AvatarCooldown - (now - last)).TotalSeconds);
            await SendAsync(bot, chatId, P(lang, $"⏳ Зачекай {left} с перед наступним аватаром.", $"⏳ Wait {left} s before the next avatar."), null, ct);
            return;
        }

        var today = DateOnly.FromDateTime(now);
        var used = AvatarDaily.TryGetValue(userId, out var daily) && daily.Day == today ? daily.Count : 0;
        if (used >= AvatarDailyLimit)
        {
            await SendAsync(bot, chatId,
                P(lang, $"На сьогодні ліміт аватарів вичерпано ({AvatarDailyLimit}). Повертайся завтра 🌙",
                        $"Today's avatar limit is used up ({AvatarDailyLimit}). Come back tomorrow 🌙"), BackToMenu(lang), ct);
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

            var wait = await SendAsync(bot, chatId, P(lang, "🎨 Малюю аватар… це може зайняти до хвилини.", "🎨 Drawing the avatar… this can take up to a minute."), null, ct);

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
                    [InlineKeyboardButton.WithCallbackData(P(lang, "🔄 Спробувати ще раз", "🔄 Try again"), "av:same")],
                    [InlineKeyboardButton.WithCallbackData(P(lang, "⬅️ Меню", "⬅️ Menu"), "m")],
                ]);
                await EditAsync(bot, wait,
                    P(lang, "😕 Не вдалося намалювати аватар. Сервіс зображень зараз недоступний чи перевантажений — спробуй за хвилину.",
                            "😕 Couldn't draw the avatar. The image service is unavailable or overloaded — try again in a minute."), retry, ct);
                return;
            }

            var caption = $"🖼 <i>{WebUtility.HtmlEncode(description)}</i>";
            await using var stream = new MemoryStream(image);
            await bot.SendPhoto(
                chatId,
                InputFile.FromStream(stream, "avatar.jpg"),
                caption: caption,
                parseMode: ParseMode.Html,
                replyMarkup: AvatarKeyboard(lang),
                cancellationToken: ct);

            AvatarDaily[userId] = (today, used + 1);
            Users.Hit("feat:avatar");

            try { await bot.DeleteMessage(chatId, wait.MessageId, cancellationToken: ct); }
            catch { /* не критично */ }
        }
        finally
        {
            lock (AvatarBusy) AvatarBusy.Remove(userId);
        }
    }

    private static async Task OnAvatarCallbackAsync(
        ITelegramBotClient bot, string lang, long userId, Message msg, string[] parts, CancellationToken ct)
    {
        if (!LastAvatar.TryGetValue(userId, out var last))
        {
            await AskAvatarAsync(bot, lang, userId, msg, msg.Chat.Id, ct);
            return;
        }

        var style = last.Style;
        if (parts.Length > 1 && parts[1] != "same" && Enum.TryParse<AvatarStyle>(parts[1], out var parsed))
            style = parsed;

        // Прибираємо кнопки зі старого фото, щоб не натискали двічі
        try { await bot.EditMessageReplyMarkup(msg.Chat.Id, msg.MessageId, null, cancellationToken: ct); }
        catch { /* не критично */ }

        StartAvatar(bot, lang, userId, msg.Chat.Id, last.Prompt, style, ct);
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
