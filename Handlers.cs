using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using static NickGenBot.Loc;

namespace NickGenBot;

public static partial class Handlers
{
    /// <summary>Юзернейм бота (виставляється в Program.cs після GetMe), потрібен для підказки про інлайн-режим.</summary>
    public static string? BotUsername { get; set; }

    // Що користувач має надіслати наступним повідомленням: "mask" | "watch"
    private static readonly ConcurrentDictionary<long, string> AwaitingInput = new();

    // Останнє слово користувача — використовується для платформ і біо
    private static readonly ConcurrentDictionary<long, string> LastWord = new();

    private static string Welcome(string lang)
    {
        var inline = BotUsername is { } u
            ? P(lang, $"\n\n<i>Працюю в будь-якому чаті: напиши @{u} і слово.</i>",
                      $"\n\n<i>Works in any chat too: type @{u} and a word.</i>")
            : "";

        return P(lang,
            "👋 Привіт! Я генерую <b>ніки</b>, <b>юзернейми</b> та <b>біо</b>.\n\n" +
            "Обери, що треба, або просто <b>надішли мені слово</b> (наприклад, своє імʼя) — " +
            "зроблю з нього красиві варіанти.\n\n" +
            "🖼 Малюю <b>аватар за описом</b>\n" +
            "🧩 Підбираю ніки <b>під платформи</b>: Discord, Instagram, TikTok, Minecraft, Roblox, Steam\n" +
            "👁 Стежу за зайнятим юзернеймом і пишу, коли він звільниться\n" +
            "🎁 Щодня дарую <b>безкоштовний набір</b> унікальних юзернеймів\n" +
            "💎 А ще є платні <b>унікальні юзернейми</b>." + inline,

            "👋 Hi! I generate <b>nicknames</b>, <b>usernames</b> and <b>bios</b>.\n\n" +
            "Pick what you need, or just <b>send me a word</b> (like your name) — " +
            "I'll make nice variants out of it.\n\n" +
            "🖼 I draw <b>avatars from a description</b>\n" +
            "🧩 I make names <b>for platforms</b>: Discord, Instagram, TikTok, Minecraft, Roblox, Steam\n" +
            "👁 I watch a taken username and message you when it's free\n" +
            "🎁 Every day I give you a <b>free set</b> of unique usernames\n" +
            "💎 And there are paid <b>unique usernames</b>." + inline);
    }

    private static string Checking(string lang) =>
        P(lang, "⏳ Перевіряю, які юзернейми вільні…", "⏳ Checking which usernames are available…");

    private static string Legend(string lang) => P(lang,
        "✅ вільний · ❌ зайнятий · ❔ не вдалося перевірити\n" +
        "<i>Перевірка орієнтовна: зарезервовані чи продані на Fragment імена можуть показуватись як вільні.</i>",
        "✅ available · ❌ taken · ❔ couldn't check\n" +
        "<i>The check is approximate: names reserved or sold on Fragment may show as available.</i>");

    private static readonly (NickStyle Style, string Uk, string En)[] Styles =
    [
        (NickStyle.Cool, "😎 Крутий", "😎 Cool"),
        (NickStyle.Cute, "🌸 Мілий", "🌸 Cute"),
        (NickStyle.Gamer, "🎮 Геймерський", "🎮 Gamer"),
        (NickStyle.Dark, "🖤 Темний", "🖤 Dark"),
        (NickStyle.Anime, "⛩️ Аніме", "⛩️ Anime"),
        (NickStyle.Funny, "🤡 Смішний", "🤡 Funny"),
    ];

    // ───────────── Точки входу ─────────────

    public static async Task HandleUpdateAsync(ITelegramBotClient bot, Update update, CancellationToken ct)
    {
        try
        {
            if (update.PreCheckoutQuery is { } pcq)
                await OnPreCheckoutAsync(bot, pcq, ct);
            else if (update.InlineQuery is { } iq)
                await OnInlineQueryAsync(bot, iq, ct);
            else if (update.MyChatMember is { } mcm)
                OnMyChatMember(mcm);
            else if (update.CallbackQuery is { } cq)
                await OnCallbackAsync(bot, cq, ct);
            else if (update.Message is { SuccessfulPayment: { } payment } paidMsg)
                await OnPaymentAsync(bot, paidMsg, payment, ct);
            else if (update.Message is { Text: { } text } msg)
                await OnMessageAsync(bot, msg, text, ct);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[handler error] {ex}");
        }
    }

    public static Task HandleErrorAsync(ITelegramBotClient bot, Exception ex, CancellationToken ct)
    {
        var text = ex is ApiRequestException api
            ? $"Telegram API [{api.ErrorCode}]: {api.Message}"
            : ex.ToString();
        Console.WriteLine($"[polling error] {text}");
        return Task.CompletedTask;
    }

    // ───────────── Повідомлення ─────────────

    private static async Task OnMessageAsync(ITelegramBotClient bot, Message msg, string text, CancellationToken ct)
    {
        text = text.Trim();
        var chatId = msg.Chat.Id;
        var userId = msg.From?.Id ?? chatId;

        var cmd = "";
        var arg = "";
        var isCommand = text.StartsWith('/');
        if (isCommand)
        {
            var split = text.IndexOfAny([' ', '\n']);
            cmd = (split < 0 ? text : text[..split]).Split('@')[0].ToLowerInvariant();
            arg = split < 0 ? "" : text[(split + 1)..].Trim();
        }

        var lang = await Users.LangAsync(userId, msg.From?.LanguageCode, ct, force: cmd == "/start");

        if (isCommand)
        {
            // Будь-яка команда скасовує очікування тексту
            AwaitingAvatar.TryRemove(userId, out _);
            AwaitingInput.TryRemove(userId, out _);

            if (Users.IsAdmin(userId) && await OnAdminCommandAsync(bot, msg, userId, cmd, arg, ct))
                return;

            switch (cmd)
            {
                case "/start":
                case "/help":
                    await SendAsync(bot, chatId, Welcome(lang), MainMenu(lang), ct);
                    break;
                case "/nick":
                    await SendAsync(bot, chatId, BuildNickResult(lang, null), ResultKeyboard(lang, 'n', "r"), ct);
                    break;
                case "/username":
                    var placeholder = await SendAsync(bot, chatId, Checking(lang), null, ct);
                    await EditAsync(bot, placeholder, await BuildUsernameResultAsync(bot, lang, null, ct), ResultKeyboard(lang, 'u', "r"), ct);
                    break;
                case "/shop":
                case "/balance":
                    var credits = await Shop.Store.GetCreditsAsync(userId, ct);
                    await SendAsync(bot, chatId, ShopText(lang, credits), ShopKeyboard(lang, credits), ct);
                    break;
                case "/paysupport":
                    await SendAsync(bot, chatId, PaySupportText(lang), null, ct);
                    break;
                case "/avatar":
                    if (arg.Length == 0)
                        await AskAvatarAsync(bot, lang, userId, null, chatId, ct);
                    else
                        StartAvatar(bot, lang, userId, chatId, arg, AvatarStyle.Auto, ct);
                    break;
                case "/about":
                    await SendAsync(bot, chatId, AboutText(lang), AboutKeyboard(lang), ct);
                    break;
                case "/daily":
                    await ClaimDailyAsync(bot, lang, userId, chatId, null, ct);
                    break;
                case "/watch":
                    if (arg.Length == 0)
                        await ShowWatchlistAsync(bot, lang, userId, chatId, null, ct);
                    else
                        await StartWatchAsync(bot, lang, userId, chatId, arg, ct);
                    break;
                case "/unwatch":
                    await UnwatchAsync(bot, lang, userId, chatId, arg, ct);
                    break;
                case "/mask":
                    if (arg.Length == 0)
                        await AskMaskAsync(bot, lang, userId, null, chatId, ct);
                    else
                        await StartMaskAsync(bot, lang, userId, chatId, arg, ct);
                    break;
                case "/platform":
                    await OnPlatformCommandAsync(bot, lang, userId, chatId, arg, ct);
                    break;
                case "/bio":
                    if (arg.Length is > 0 and <= 32) LastWord[userId] = arg;
                    await SendAsync(bot, chatId, BuildBioResult(lang, null, userId), ResultKeyboard(lang, 'b', "r"), ct);
                    Users.Hit("feat:bio");
                    break;
                case "/myid":
                    await SendAsync(bot, chatId,
                        $"🆔 <code>{userId}</code>\n" + (Users.IsAdmin(userId)
                            ? "✅ Ти в списку адмінів (ADMIN_IDS)."
                            : "Додай цей номер у змінну <code>ADMIN_IDS</code> на Render, щоб отримати адмін-команди."),
                        null, ct);
                    break;
                case "/lang":
                    await SendAsync(bot, chatId, LangText(), LangKeyboard(lang), ct);
                    break;
                default:
                    await SendAsync(bot, chatId, P(lang, "Не знаю такої команди 🤷 Спробуй /start", "I don't know that command 🤷 Try /start"), null, ct);
                    break;
            }
            return;
        }

        if (AwaitingAvatar.ContainsKey(userId))
        {
            StartAvatar(bot, lang, userId, chatId, text, AvatarStyle.Auto, ct);
            return;
        }

        if (AwaitingInput.TryRemove(userId, out var awaiting))
        {
            if (awaiting == "mask") await StartMaskAsync(bot, lang, userId, chatId, text, ct);
            else if (awaiting == "watch") await StartWatchAsync(bot, lang, userId, chatId, text, ct);
            return;
        }

        if (text.Length > 32)
        {
            await SendAsync(bot, chatId, P(lang, "Занадто довго 😅 Надішли слово до 32 символів.", "Too long 😅 Send a word up to 32 characters."), null, ct);
            return;
        }

        LastWord[userId] = text;

        var wait = await SendAsync(bot, chatId, Checking(lang), null, ct);
        var nicks = NickGenerator.NicknamesFromWord(text);
        var checkedUsers = await GetChecker(bot).CheckManyAsync(NickGenerator.UsernamesFromWord(text, 10), ct);
        var users = checkedUsers.OrderBy(u => u.Status).Take(8).ToList();

        var sb = new StringBuilder();
        sb.AppendLine(P(lang, $"✨ Варіанти для «{WebUtility.HtmlEncode(text)}»", $"✨ Variants for “{WebUtility.HtmlEncode(text)}”"));
        sb.AppendLine();
        sb.AppendLine(P(lang, "🎭 <b>Ніки</b>", "🎭 <b>Nicknames</b>"));
        foreach (var n in nicks) sb.AppendLine($"<code>{WebUtility.HtmlEncode(n)}</code>");
        sb.AppendLine();
        sb.AppendLine(P(lang, "🔗 <b>Юзернейми</b>", "🔗 <b>Usernames</b>"));
        if (users.Count == 0)
            sb.AppendLine(P(lang, "З цього слова юзернейм не вийшов — потрібні латинські літери чи цифри.",
                                  "Couldn't make a username from this word — Latin letters or digits are needed."));
        foreach (var (name, status) in users) sb.AppendLine(UsernameLine(name, status));
        sb.AppendLine();
        sb.AppendLine(P(lang, "Тапни на варіант — скопіюється.", "Tap a variant to copy it."));
        if (users.Count > 0) sb.Append(Legend(lang));

        await EditAsync(bot, wait, sb.ToString(), MainMenu(lang), ct);
    }

    // ───────────── Кнопки ─────────────

    private static async Task OnCallbackAsync(ITelegramBotClient bot, CallbackQuery cq, CancellationToken ct)
    {
        await bot.AnswerCallbackQuery(cq.Id, cancellationToken: ct);

        if (cq.Message is not { } msg) return;

        var userId = cq.From.Id;
        var lang = await Users.LangAsync(userId, cq.From.LanguageCode, ct);
        var parts = (cq.Data ?? "").Split(':');

        switch (parts[0])
        {
            case "p":
                await OnPremiumCallbackAsync(bot, lang, userId, msg, parts, ct);
                break;

            case "m":
                AwaitingAvatar.TryRemove(userId, out _);
                AwaitingInput.TryRemove(userId, out _);
                await ReplaceOrSendAsync(bot, msg, Welcome(lang), MainMenu(lang), ct);
                break;

            case "a":
                await AskAvatarAsync(bot, lang, userId, msg, msg.Chat.Id, ct);
                break;

            case "av":
                await OnAvatarCallbackAsync(bot, lang, userId, msg, parts, ct);
                break;

            case "i":
                await ReplaceOrSendAsync(bot, msg, AboutText(lang), AboutKeyboard(lang), ct);
                break;

            case "d":
                await ClaimDailyAsync(bot, lang, userId, msg.Chat.Id, msg, ct);
                break;

            case "w":
                await OnWatchCallbackAsync(bot, lang, userId, msg, parts, ct);
                break;

            case "mk":
                await OnMaskCallbackAsync(bot, lang, userId, msg, parts, ct);
                break;

            case "pf":
                await OnPlatformCallbackAsync(bot, lang, userId, msg, parts, ct);
                break;

            case "l":
                await OnLangCallbackAsync(bot, lang, userId, msg, parts, ct);
                break;

            case "x":
                await OnAdminCallbackAsync(bot, userId, msg, parts, ct);
                break;

            case "k" when parts.Length == 2:
                await EditAsync(bot, msg, P(lang, "🎨 Обери стиль:", "🎨 Pick a style:"), StylePicker(lang, parts[1][0]), ct);
                break;

            case "g" when parts.Length == 3:
                var kind = parts[1][0];
                var style = ParseStyle(parts[2]);
                Users.Hit($"style:{style?.ToString() ?? "Any"}");

                if (kind == 'u')
                {
                    // Прибираємо кнопки на час перевірки, щоб не натискали двічі
                    await EditAsync(bot, msg, Checking(lang), null, ct);
                    await EditAsync(bot, msg, await BuildUsernameResultAsync(bot, lang, style, ct), ResultKeyboard(lang, kind, parts[2]), ct);
                }
                else if (kind == 'b')
                {
                    Users.Hit("feat:bio");
                    await EditAsync(bot, msg, BuildBioResult(lang, style, userId), ResultKeyboard(lang, kind, parts[2]), ct);
                }
                else
                {
                    await EditAsync(bot, msg, BuildNickResult(lang, style), ResultKeyboard(lang, kind, parts[2]), ct);
                }
                break;
        }
    }

    // ───────────── Побудова відповідей ─────────────

    private static string BuildNickResult(string lang, NickStyle? style)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"🎭 <b>{P(lang, "Ніки", "Nicknames")}</b> · {StyleLabel(lang, style)}");
        sb.AppendLine();
        foreach (var n in NickGenerator.Nicknames(style)) sb.AppendLine($"<code>{WebUtility.HtmlEncode(n)}</code>");
        sb.AppendLine();
        sb.Append(P(lang, "Тапни на нік — скопіюється.", "Tap a nickname to copy it."));
        return sb.ToString();
    }

    private static async Task<string> BuildUsernameResultAsync(ITelegramBotClient bot, string lang, NickStyle? style, CancellationToken ct)
    {
        // Беремо з запасом і показуємо лише вільні та неперевірені
        var candidates = await GetChecker(bot).CheckManyAsync(NickGenerator.Usernames(style, 16), ct);
        var shown = candidates
            .Where(c => c.Status != UsernameStatus.Taken)
            .OrderBy(c => c.Status)
            .Take(8)
            .ToList();

        var sb = new StringBuilder();
        sb.AppendLine($"🔗 <b>{P(lang, "Юзернейми", "Usernames")}</b> · {StyleLabel(lang, style)}");
        sb.AppendLine();
        if (shown.Count == 0) sb.AppendLine(P(lang, "Усі варіанти виявились зайнятими 😅 Натисни «Ще».", "All variants turned out to be taken 😅 Tap “More”."));
        foreach (var (name, status) in shown) sb.AppendLine(UsernameLine(name, status));
        sb.AppendLine();
        sb.AppendLine(P(lang, "Тапни на юзернейм — скопіюється.", "Tap a username to copy it."));
        sb.Append(Legend(lang));
        return sb.ToString();
    }

    private static string UsernameLine(string name, UsernameStatus status)
    {
        var mark = status switch
        {
            UsernameStatus.Free => "✅",
            UsernameStatus.Taken => "❌",
            _ => "❔",
        };
        return $"{mark} <code>{WebUtility.HtmlEncode(name)}</code>";
    }

    private static UsernameChecker? _checker;
    internal static UsernameChecker GetChecker(ITelegramBotClient bot) => _checker ??= new UsernameChecker(bot);

    private static InlineKeyboardMarkup MainMenu(string lang) => new(
    [
        [
            InlineKeyboardButton.WithCallbackData(P(lang, "🎭 Ніки", "🎭 Nicknames"), "k:n"),
            InlineKeyboardButton.WithCallbackData(P(lang, "🔗 Юзернейми", "🔗 Usernames"), "k:u"),
        ],
        [
            InlineKeyboardButton.WithCallbackData(P(lang, "🧩 Під платформу", "🧩 For a platform"), "pf"),
            InlineKeyboardButton.WithCallbackData(P(lang, "📝 Біо", "📝 Bio"), "k:b"),
        ],
        [InlineKeyboardButton.WithCallbackData(P(lang, "🖼 Аватар за описом", "🖼 Avatar from a description"), "a")],
        [
            InlineKeyboardButton.WithCallbackData(P(lang, "🔎 Пошук за маскою", "🔎 Mask search"), "mk"),
            InlineKeyboardButton.WithCallbackData(P(lang, "👁 Моніторинг", "👁 Watchlist"), "w"),
        ],
        [InlineKeyboardButton.WithCallbackData(P(lang, "🎁 Безкоштовний набір щодня", "🎁 Free daily set"), "d")],
        [InlineKeyboardButton.WithCallbackData(P(lang, "💎 Унікальні юзернейми (платно)", "💎 Unique usernames (paid)"), "p")],
        [
            InlineKeyboardButton.WithCallbackData(P(lang, "ℹ️ Про бота", "ℹ️ About"), "i"),
            InlineKeyboardButton.WithCallbackData("🌐 Language", "l"),
        ],
    ]);

    private static InlineKeyboardMarkup StylePicker(string lang, char kind)
    {
        var rows = new List<InlineKeyboardButton[]>();

        for (var i = 0; i < Styles.Length; i += 2)
        {
            rows.Add(Styles.Skip(i).Take(2)
                .Select(s => InlineKeyboardButton.WithCallbackData(P(lang, s.Uk, s.En), $"g:{kind}:{s.Style}"))
                .ToArray());
        }

        rows.Add([InlineKeyboardButton.WithCallbackData(P(lang, "🎲 Будь-який", "🎲 Any"), $"g:{kind}:r")]);
        rows.Add([InlineKeyboardButton.WithCallbackData(P(lang, "⬅️ Меню", "⬅️ Menu"), "m")]);
        return new InlineKeyboardMarkup(rows);
    }

    private static InlineKeyboardMarkup ResultKeyboard(string lang, char kind, string styleCode)
    {
        var more = InlineKeyboardButton.WithCallbackData(P(lang, "🔄 Ще", "🔄 More"), $"g:{kind}:{styleCode}");
        var styleBtn = InlineKeyboardButton.WithCallbackData(P(lang, "🎨 Стиль", "🎨 Style"), $"k:{kind}");
        var menu = InlineKeyboardButton.WithCallbackData(P(lang, "⬅️ Меню", "⬅️ Menu"), "m");

        if (kind == 'b')
            return new InlineKeyboardMarkup([[more], [styleBtn], [menu]]);

        var other = kind == 'n' ? 'u' : 'n';
        var otherLabel = kind == 'n' ? P(lang, "🔗 Юзернейми", "🔗 Usernames") : P(lang, "🎭 Ніки", "🎭 Nicknames");

        return new InlineKeyboardMarkup(
        [
            [more],
            [styleBtn, InlineKeyboardButton.WithCallbackData(otherLabel, $"g:{other}:{styleCode}")],
            [menu],
        ]);
    }

    private static NickStyle? ParseStyle(string code) =>
        Enum.TryParse<NickStyle>(code, out var s) ? s : null;

    private static string StyleLabel(string lang, NickStyle? style)
    {
        if (style is null) return P(lang, "🎲 Будь-який", "🎲 Any");
        var s = Styles.First(x => x.Style == style);
        return P(lang, s.Uk, s.En);
    }

    // ───────────── Мова ─────────────

    private static string LangText() => "🌐 <b>Мова / Language</b>\n\nОбери мову інтерфейсу.\nChoose the interface language.";

    private static InlineKeyboardMarkup LangKeyboard(string lang) => new(
    [
        [
            InlineKeyboardButton.WithCallbackData((lang == Uk ? "✅ " : "") + "🇺🇦 Українська", "l:uk"),
            InlineKeyboardButton.WithCallbackData((lang == En ? "✅ " : "") + "🇬🇧 English", "l:en"),
        ],
        [InlineKeyboardButton.WithCallbackData(P(lang, "⬅️ Меню", "⬅️ Menu"), "m")],
    ]);

    private static async Task OnLangCallbackAsync(
        ITelegramBotClient bot, string lang, long userId, Message msg, string[] parts, CancellationToken ct)
    {
        if (parts.Length == 2 && parts[1] is "uk" or "en")
        {
            lang = Norm(parts[1]);
            await Users.SetLangAsync(userId, lang, ct);
            await ReplaceOrSendAsync(bot, msg, Welcome(lang), MainMenu(lang), ct);
            return;
        }

        await ReplaceOrSendAsync(bot, msg, LangText(), LangKeyboard(lang), ct);
    }

    // ───────────── Відправка / редагування ─────────────

    private static Task<Message> SendAsync(ITelegramBotClient bot, long chatId, string text, InlineKeyboardMarkup? kb, CancellationToken ct) =>
        bot.SendMessage(chatId, text, parseMode: ParseMode.Html, replyMarkup: kb, cancellationToken: ct);

    private static async Task EditAsync(ITelegramBotClient bot, Message msg, string text, InlineKeyboardMarkup? kb, CancellationToken ct)
    {
        try
        {
            await bot.EditMessageText(msg.Chat.Id, msg.MessageId, text, parseMode: ParseMode.Html, replyMarkup: kb, cancellationToken: ct);
        }
        catch (ApiRequestException ex) when (ex.Message.Contains("message is not modified"))
        {
            // той самий текст — нічого страшного
        }
    }
}