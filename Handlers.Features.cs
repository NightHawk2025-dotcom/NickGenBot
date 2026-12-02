using System.Net;
using System.Text;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;
using static NickGenBot.Loc;

namespace NickGenBot;

// Щоденний набір, моніторинг юзернеймів, пошук за маскою
public static partial class Handlers
{
    /// <summary>Редагує повідомлення з кнопкою, а якщо його немає (команда) — надсилає нове.</summary>
    private static Task ShowAsync(ITelegramBotClient bot, Message? source, long chatId, string text, InlineKeyboardMarkup? kb, CancellationToken ct) =>
        source is not null ? ReplaceOrSendAsync(bot, source, text, kb, ct) : SendAsync(bot, chatId, text, kb, ct);

    private static InlineKeyboardMarkup MenuOnly(string lang) => new(
    [
        [InlineKeyboardButton.WithCallbackData(P(lang, "⬅️ Меню", "⬅️ Menu"), "m")],
    ]);

    // ═════════════ 🎁 Щоденний набір ═════════════

    private static async Task ClaimDailyAsync(
        ITelegramBotClient bot, string lang, long userId, long chatId, Message? source, CancellationToken ct)
    {
        System.Text.Json.JsonElement r;
        try
        {
            r = await Shop.Store.ClaimDailyAsync(userId, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Console.WriteLine($"[daily] {ex.Message}");
            await ShowAsync(bot, source, chatId,
                P(lang, "😕 Не вдалося перевірити подарунок. Спробуй за хвилину.", "😕 Couldn't check your gift. Try again in a minute."),
                MenuOnly(lang), ct);
            return;
        }

        var ok = r.Flag("ok");
        var streak = (int)r.Num("streak");
        var sets = (int)r.Num("sets");
        var left = (int)r.Num("seconds_left");
        var credits = await Shop.Store.GetCreditsAsync(userId, ct);

        string text;
        if (ok)
        {
            Users.Hit("feat:daily");
            var bonus = streak % 7 == 0
                ? P(lang, " 🔥 Бонус за 7 днів поспіль!", " 🔥 7-day streak bonus!")
                : sets > 1 ? P(lang, " 🍀 Пощастило!", " 🍀 Lucky you!") : "";

            text = P(lang,
                $"🎁 <b>Безкоштовний набір!</b>\n\n+{sets} {SetWord(lang, sets)} на баланс.{bonus}\n" +
                $"Стрік: <b>{streak}</b> {DayWord(lang, streak)}. Кожен 7-й день — ще +1 набір.\n\n" +
                $"Баланс: <b>{credits}</b> {SetWord(lang, credits)}",
                $"🎁 <b>Free set!</b>\n\n+{sets} {SetWord(lang, sets)} added to your balance.{bonus}\n" +
                $"Streak: <b>{streak}</b> {DayWord(lang, streak)}. Every 7th day gives +1 more set.\n\n" +
                $"Balance: <b>{credits}</b> {SetWord(lang, credits)}");
        }
        else
        {
            var wait = Duration(lang, left);
            text = P(lang,
                $"✅ Сьогоднішній набір уже отримано.\nНаступний — через <b>{wait}</b> (о 00:00 за Києвом).\n" +
                $"Стрік: <b>{streak}</b> {DayWord(lang, streak)}.\n\nБаланс: <b>{credits}</b> {SetWord(lang, credits)}",
                $"✅ You've already claimed today's set.\nNext one in <b>{wait}</b> (at 00:00 Kyiv time).\n" +
                $"Streak: <b>{streak}</b> {DayWord(lang, streak)}.\n\nBalance: <b>{credits}</b> {SetWord(lang, credits)}");
        }

        var rows = new List<InlineKeyboardButton[]>();
        if (credits > 0)
            rows.Add([InlineKeyboardButton.WithCallbackData(P(lang, $"💎 Отримати набір ({credits})", $"💎 Get a set ({credits})"), "p:go")]);
        rows.Add([InlineKeyboardButton.WithCallbackData(P(lang, "⬅️ Меню", "⬅️ Menu"), "m")]);

        await ShowAsync(bot, source, chatId, text, new InlineKeyboardMarkup(rows), ct);
    }

    // ═════════════ 👁 Моніторинг юзернеймів ═════════════

    private static string NormalizeUsername(string input)
    {
        var s = input.Trim().ToLowerInvariant();
        foreach (var prefix in new[] { "https://t.me/", "http://t.me/", "t.me/" })
            if (s.StartsWith(prefix)) s = s[prefix.Length..];
        return s.TrimStart('@').Trim();
    }

    private static async Task ShowWatchlistAsync(
        ITelegramBotClient bot, string lang, long userId, long chatId, Message? source, CancellationToken ct)
    {
        var names = await Shop.Store.WatchListAsync(userId, ct);

        var sb = new StringBuilder();
        sb.AppendLine(P(lang, "👁 <b>Моніторинг юзернеймів</b>", "👁 <b>Username watchlist</b>"));
        sb.AppendLine();
        sb.AppendLine(P(lang,
            "Додай зайнятий юзернейм — я періодично перевіряю його і напишу, щойно він звільниться. " +
            "Вартість: 1 набір за імʼя (до 10 імен одночасно).",
            "Add a taken username — I'll check it regularly and message you as soon as it's free. " +
            "Cost: 1 set per name (up to 10 names at a time)."));
        sb.AppendLine();

        if (names.Length == 0)
        {
            sb.Append(P(lang, "Список порожній.", "Your list is empty."));
        }
        else
        {
            sb.AppendLine(P(lang, "<b>Стежу за:</b>", "<b>Watching:</b>"));
            foreach (var n in names) sb.AppendLine($"• <code>@{WebUtility.HtmlEncode(n)}</code>");
        }

        var rows = new List<InlineKeyboardButton[]>();
        for (var i = 0; i < names.Length; i += 2)
        {
            rows.Add(names.Skip(i).Take(2)
                .Select(n => InlineKeyboardButton.WithCallbackData($"🗑 @{n}", $"w:del:{n}"))
                .ToArray());
        }
        rows.Add([InlineKeyboardButton.WithCallbackData(P(lang, "➕ Додати юзернейм (1 набір)", "➕ Add a username (1 set)"), "w:add")]);
        rows.Add([InlineKeyboardButton.WithCallbackData(P(lang, "⬅️ Меню", "⬅️ Menu"), "m")]);

        await ShowAsync(bot, source, chatId, sb.ToString(), new InlineKeyboardMarkup(rows), ct);
    }

    private static async Task OnWatchCallbackAsync(
        ITelegramBotClient bot, string lang, long userId, Message msg, string[] parts, CancellationToken ct)
    {
        var action = parts.Length > 1 ? parts[1] : "";

        switch (action)
        {
            case "add":
                AwaitingAvatar.TryRemove(userId, out _);
                AwaitingInput[userId] = "watch";
                await ShowAsync(bot, msg, msg.Chat.Id,
                    P(lang,
                        "👁 Надішли юзернейм, за яким стежити, наприклад <code>@wolf_king</code>.\nВартість — 1 набір.",
                        "👁 Send the username to watch, for example <code>@wolf_king</code>.\nCost — 1 set."),
                    new InlineKeyboardMarkup([[InlineKeyboardButton.WithCallbackData(P(lang, "⬅️ Назад", "⬅️ Back"), "w")]]), ct);
                break;

            case "del" when parts.Length == 3:
                await Shop.Store.WatchRemoveAsync(userId, parts[2], ct);
                await ShowWatchlistAsync(bot, lang, userId, msg.Chat.Id, msg, ct);
                break;

            default:
                AwaitingInput.TryRemove(userId, out _);
                await ShowWatchlistAsync(bot, lang, userId, msg.Chat.Id, msg, ct);
                break;
        }
    }

    private static async Task UnwatchAsync(
        ITelegramBotClient bot, string lang, long userId, long chatId, string arg, CancellationToken ct)
    {
        var name = NormalizeUsername(arg);
        if (name.Length == 0)
        {
            await ShowWatchlistAsync(bot, lang, userId, chatId, null, ct);
            return;
        }

        var removed = await Shop.Store.WatchRemoveAsync(userId, name, ct);
        await SendAsync(bot, chatId,
            removed
                ? P(lang, $"🗑 Більше не стежу за <code>@{WebUtility.HtmlEncode(name)}</code>.", $"🗑 No longer watching <code>@{WebUtility.HtmlEncode(name)}</code>.")
                : P(lang, "Цього імені немає у твоєму списку.", "That name isn't on your list."),
            MenuOnly(lang), ct);
    }

    private static async Task StartWatchAsync(
        ITelegramBotClient bot, string lang, long userId, long chatId, string input, CancellationToken ct)
    {
        var name = NormalizeUsername(input);
        var back = new InlineKeyboardMarkup([[InlineKeyboardButton.WithCallbackData(P(lang, "👁 До списку", "👁 To the list"), "w")]]);

        if (!NickGenerator.IsValidUsername(name))
        {
            await SendAsync(bot, chatId,
                P(lang, "Некоректний юзернейм 🤔 Потрібно 5–32 символи: a–z, 0–9, _; починається з літери, не закінчується на _.",
                        "Invalid username 🤔 It needs 5–32 characters: a–z, 0–9, _; starts with a letter, doesn't end with _."),
                back, ct);
            return;
        }

        if (!Shop.TryBeginSearch(userId)) return;

        try
        {
            var safe = WebUtility.HtmlEncode(name);
            var status = await GetChecker(bot).CheckFreshAsync(name, ct);

            if (status == UsernameStatus.Free)
            {
                await SendAsync(bot, chatId,
                    P(lang, $"✅ <code>@{safe}</code> зараз вільний — стежити нема за чим. Займай швидше! Набір не списано.",
                            $"✅ <code>@{safe}</code> is free right now — nothing to watch. Grab it! No set was charged."),
                    back, ct);
                return;
            }

            if (status == UsernameStatus.Unknown)
            {
                await SendAsync(bot, chatId,
                    P(lang, "❔ Зараз не вдалося перевірити це імʼя. Спробуй за хвилину. Набір не списано.",
                            "❔ Couldn't check this name right now. Try again in a minute. No set was charged."),
                    back, ct);
                return;
            }

            var added = await Shop.Store.WatchAddAsync(userId, name, ct);

            if (added == "exists")
            {
                await SendAsync(bot, chatId,
                    P(lang, $"Ти вже стежиш за <code>@{safe}</code> 👁", $"You're already watching <code>@{safe}</code> 👁"), back, ct);
                return;
            }

            if (added == "limit")
            {
                await SendAsync(bot, chatId,
                    P(lang, "Досягнуто ліміт — 10 імен одночасно. Видали щось зі списку.",
                            "Limit reached — 10 names at a time. Remove something from the list."),
                    back, ct);
                return;
            }

            if (!Users.IsAdmin(userId) && !await Shop.Store.TryConsumeAsync(userId, ct))
            {
                // Нема чим платити — відкочуємо додавання
                await Shop.Store.WatchRemoveAsync(userId, name, CancellationToken.None);
                await SendAsync(bot, chatId,
                    P(lang, "😕 У тебе немає наборів для моніторингу.\n\n", "😕 You have no sets for monitoring.\n\n") + ShopText(lang, 0),
                    ShopKeyboard(lang, 0), ct);
                return;
            }

            Users.Hit("feat:watch");
            var credits = await Shop.Store.GetCreditsAsync(userId, ct);

            await SendAsync(bot, chatId,
                P(lang,
                    $"👁 Стежу за <code>@{safe}</code>! Напишу, щойно він звільниться.\n\nЗалишилось: <b>{credits}</b> {SetWord(lang, credits)}",
                    $"👁 Watching <code>@{safe}</code>! I'll message you as soon as it's free.\n\nLeft: <b>{credits}</b> {SetWord(lang, credits)}"),
                back, ct);
        }
        finally
        {
            Shop.EndSearch(userId);
        }
    }

    // ═════════════ 🔎 Пошук за маскою ═════════════

    private static async Task AskMaskAsync(
        ITelegramBotClient bot, string lang, long userId, Message? source, long chatId, CancellationToken ct)
    {
        AwaitingAvatar.TryRemove(userId, out _);
        AwaitingInput[userId] = "mask";

        await ShowAsync(bot, source, chatId,
            P(lang,
                "🔎 <b>Пошук за маскою</b>\n\n" +
                "<code>?</code> — одна невідома літера, <code>*</code> — початок або кінець імені.\n\n" +
                "<code>ab?de</code> — 5 літер, третя будь-яка\n" +
                "<code>kira*</code> — починається на kira\n" +
                "<code>*wolf</code> — закінчується на wolf\n" +
                "<code>bdgdons</code> — без ? і * додам літери з боків\n\n" +
                $"Вартість — 1 набір ({Shop.SetSize} вільних імен). Якщо нічого не знайдено, набір повертається.\n" +
                "Надішли маску наступним повідомленням.",
                "🔎 <b>Mask search</b>\n\n" +
                "<code>?</code> — one unknown letter, <code>*</code> — the start or end of the name.\n\n" +
                "<code>ab?de</code> — 5 letters, the third is anything\n" +
                "<code>kira*</code> — starts with kira\n" +
                "<code>*wolf</code> — ends with wolf\n" +
                "<code>bdgdons</code> — with no ? or *, I add letters on the sides\n\n" +
                $"Cost — 1 set ({Shop.SetSize} available names). If nothing is found, the set is returned.\n" +
                "Send the mask in your next message."),
            MenuOnly(lang), ct);
    }

    private static async Task OnMaskCallbackAsync(
        ITelegramBotClient bot, string lang, long userId, Message msg, string[] parts, CancellationToken ct)
    {
        if (parts.Length == 3 && parts[1] == "run")
        {
            await StartMaskAsync(bot, lang, userId, msg.Chat.Id, parts[2], ct);
            return;
        }

        await AskMaskAsync(bot, lang, userId, msg, msg.Chat.Id, ct);
    }

    private static async Task StartMaskAsync(
        ITelegramBotClient bot, string lang, long userId, long chatId, string input, CancellationToken ct)
    {
        var mask = MaskFinder.Parse(input, out var error);
        if (mask is null)
        {
            AwaitingInput[userId] = "mask"; // дати шанс виправити одразу
            var why = error switch
            {
                "chars" => P(lang, "Дозволені лише a–z, 0–9, _, ? та *.", "Only a–z, 0–9, _, ? and * are allowed."),
                "star" => P(lang, "Зірочка може бути лише одна — на початку або в кінці.", "Use a single * — at the start or the end."),
                "fixed" => P(lang, "З * вкажи від 1 до 28 символів (наприклад kira*).", "With *, give 1 to 28 characters (for example kira*)."),
                "len" => P(lang, "Маска задовга або закоротка: з ? потрібно 5–32 символи, без ? і * — до 28.", "Mask is too long or short: with ? use 5–32 characters, without ? and * up to 28."),
                _ => P(lang, "Додай хоча б один ? (невідома літера) або *.", "Add at least one ? (unknown letter) or *."),
            };
            await SendAsync(bot, chatId, P(lang, "🤔 Маска не підійшла. ", "🤔 That mask doesn't work. ") + why + P(lang, "\nСпробуй ще раз:", "\nTry again:"), MenuOnly(lang), ct);
            return;
        }

        if (!Shop.TryBeginSearch(userId)) return;

        try
        {
            if (!Users.IsAdmin(userId) && !await Shop.Store.TryConsumeAsync(userId, ct))
            {
                await SendAsync(bot, chatId,
                    P(lang, "😕 У тебе немає наборів.\n\n", "😕 You have no sets.\n\n") + ShopText(lang, 0), ShopKeyboard(lang, 0), ct);
                return;
            }

            var wait = await SendAsync(bot, chatId,
                P(lang, "⏳ Шукаю вільні імена за маскою… це може зайняти до пів хвилини.",
                        "⏳ Searching available names by mask… this can take up to half a minute."), null, ct);

            IReadOnlyList<string> found;
            try
            {
                found = await MaskFinder.FindAsync(GetChecker(bot), mask, Shop.SetSize, ct);
            }
            catch
            {
                await Shop.Store.RefundAsync(userId, CancellationToken.None);
                throw;
            }

            // Масок з обмеженою кількістю варіантів багато, тому списуємо, якщо знайшли хоча б одне імʼя
            if (found.Count == 0 && !Users.IsAdmin(userId)) await Shop.Store.RefundAsync(userId, CancellationToken.None);
            else Users.Hit("feat:mask");

            var credits = await Shop.Store.GetCreditsAsync(userId, ct);
            var safeMask = WebUtility.HtmlEncode(mask.Pattern);

            var sb = new StringBuilder();
            sb.AppendLine(P(lang, $"🔎 <b>Маска</b> <code>{safeMask}</code>", $"🔎 <b>Mask</b> <code>{safeMask}</code>"));
            sb.AppendLine();

            if (found.Count == 0)
            {
                sb.AppendLine(P(lang, "Вільних імен за цією маскою не знайшлось 😕 Набір повернуто на баланс.",
                                      "No available names for this mask 😕 The set was returned to your balance."));
            }
            else
            {
                foreach (var name in found) sb.AppendLine($"✅ <code>{WebUtility.HtmlEncode(name)}</code>");
                sb.AppendLine();
                sb.AppendLine(P(lang, "Тапни — скопіюється. Займай швидше: ім'я може зникнути будь-якої миті.",
                                      "Tap to copy. Grab it fast: a name can disappear at any moment."));
                sb.AppendLine(P(lang, "<i>Перевірено щойно, але остаточно підтверджує лише Telegram.</i>",
                                      "<i>Just checked, but only Telegram can confirm it for sure.</i>"));
            }

            sb.AppendLine();
            sb.Append(P(lang, $"Залишилось: <b>{credits}</b> {SetWord(lang, credits)}", $"Left: <b>{credits}</b> {SetWord(lang, credits)}"));

            var rows = new List<InlineKeyboardButton[]>();
            // callback_data ≤ 64 байт: "mk:run:" + маска (до 32 символів) вкладається
            rows.Add([InlineKeyboardButton.WithCallbackData(P(lang, "🔄 Ще з цією маскою (1 набір)", "🔄 Again with this mask (1 set)"), $"mk:run:{mask.Pattern}")]);
            rows.Add([InlineKeyboardButton.WithCallbackData(P(lang, "✍️ Інша маска", "✍️ Another mask"), "mk")]);
            rows.Add([InlineKeyboardButton.WithCallbackData(P(lang, "⬅️ Меню", "⬅️ Menu"), "m")]);

            await EditAsync(bot, wait, sb.ToString(), new InlineKeyboardMarkup(rows), ct);
        }
        finally
        {
            Shop.EndSearch(userId);
        }
    }
}
