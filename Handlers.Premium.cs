using System.Net;
using System.Text;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Payments;
using Telegram.Bot.Types.ReplyMarkups;
using static NickGenBot.Loc;

namespace NickGenBot;

// Платна частина: унікальні юзернейми за Telegram Stars
public static partial class Handlers
{
    private const string StarsCurrency = "XTR";

    // ───────────── Тексти й клавіатури ─────────────

    private static string ShopText(string lang, int credits) => P(lang,
        "💎 <b>Унікальні юзернейми</b>\n\n" +
        $"Короткі (5–7 літер), вимовні, без цифр і підкреслень — і перевірені на вільність просто зараз. У наборі їх {Shop.SetSize}.\n\n" +
        $"Твій баланс: <b>{credits}</b> {SetWord(lang, credits)}\n" +
        "Оплата — Telegram Stars ⭐\n" +
        "🎁 Безкоштовний набір щодня: /daily",

        "💎 <b>Unique usernames</b>\n\n" +
        $"Short (5–7 letters), pronounceable, no digits or underscores — and checked as available right now. A set has {Shop.SetSize}.\n\n" +
        $"Your balance: <b>{credits}</b> {SetWord(lang, credits)}\n" +
        "Payment — Telegram Stars ⭐\n" +
        "🎁 Free set every day: /daily");

    private static InlineKeyboardMarkup ShopKeyboard(string lang, int credits)
    {
        var rows = new List<InlineKeyboardButton[]>();

        if (credits > 0)
            rows.Add([InlineKeyboardButton.WithCallbackData(P(lang, $"💎 Отримати набір ({credits})", $"💎 Get a set ({credits})"), "p:go")]);

        foreach (var p in Shop.Packs)
            rows.Add([InlineKeyboardButton.WithCallbackData($"⭐ {p.Sets} {SetWord(lang, p.Sets)} — {p.Stars}", $"p:buy:{p.Id}")]);

        rows.Add([InlineKeyboardButton.WithCallbackData(P(lang, "🎁 Безкоштовний набір", "🎁 Free set"), "d")]);
        rows.Add([InlineKeyboardButton.WithCallbackData(P(lang, "⬅️ Меню", "⬅️ Menu"), "m")]);
        return new InlineKeyboardMarkup(rows);
    }

    private static string PaySupportText(string lang)
    {
        var contact = WebUtility.HtmlEncode(Environment.GetEnvironmentVariable("SUPPORT_CONTACT") ?? P(lang, "власнику бота", "the bot owner"));
        return P(lang,
            $"🛟 Проблема з оплатою чи набором? Напиши {contact} і вкажи, що сталось. Якщо набір не вдалося видати, ми його повертаємо на баланс.",
            $"🛟 Payment or set problem? Write to {contact} and describe what happened. If a set couldn't be delivered, we return it to your balance.");
    }

    // ───────────── Кнопки магазину ─────────────

    private static async Task OnPremiumCallbackAsync(
        ITelegramBotClient bot, string lang, long userId, Message msg, string[] parts, CancellationToken ct)
    {
        var action = parts.Length > 1 ? parts[1] : "";

        switch (action)
        {
            case "buy" when parts.Length == 3:
                var pack = Shop.Find(parts[2]);
                if (pack is not null) await SendInvoice(bot, lang, msg.Chat.Id, pack, ct);
                break;

            case "go":
                await GenerateUniqueAsync(bot, lang, userId, msg.Chat.Id, ct);
                break;

            default:
                var credits = await Shop.Store.GetCreditsAsync(userId, ct);
                await ReplaceOrSendAsync(bot, msg, ShopText(lang, credits), ShopKeyboard(lang, credits), ct);
                break;
        }
    }

    private static Task SendInvoice(ITelegramBotClient bot, string lang, long chatId, Pack pack, CancellationToken ct) =>
        bot.SendInvoice(
            chatId: chatId,
            title: pack.TitleFor(lang),
            description: pack.DescriptionFor(lang),
            payload: pack.Id,
            providerToken: "", // для Telegram Stars токен провайдера порожній
            currency: StarsCurrency,
            prices: new[] { new LabeledPrice(pack.TitleFor(lang), pack.Stars) },
            cancellationToken: ct);

    // ───────────── Оплата ─────────────

    private static async Task OnPreCheckoutAsync(ITelegramBotClient bot, PreCheckoutQuery q, CancellationToken ct)
    {
        var pack = Shop.Find(q.InvoicePayload);
        var lang = Users.LangCached(q.From.Id, q.From.LanguageCode); // без звернення до БД: відповісти треба за 10 с

        if (pack is null || q.Currency != StarsCurrency || q.TotalAmount != pack.Stars)
            await bot.AnswerPreCheckoutQuery(q.Id,
                errorMessage: P(lang, "Цей пакет уже недоступний. Відкрий /shop ще раз.", "This pack is no longer available. Open /shop again."),
                cancellationToken: ct);
        else
            await bot.AnswerPreCheckoutQuery(q.Id, cancellationToken: ct);
    }

    private static async Task OnPaymentAsync(ITelegramBotClient bot, Message msg, SuccessfulPayment pay, CancellationToken ct)
    {
        var userId = msg.From?.Id ?? msg.Chat.Id;
        var lang = await Users.LangAsync(userId, msg.From?.LanguageCode, ct);
        var pack = Shop.Find(pay.InvoicePayload);

        // Ідентифікатор платежу потрібен для підтримки та можливого повернення зірок
        Console.WriteLine($"[payment] user={userId} payload={pay.InvoicePayload} amount={pay.TotalAmount} {pay.Currency} charge={pay.TelegramPaymentChargeId}");

        if (pack is null || pay.Currency != StarsCurrency)
        {
            await SendAsync(bot, msg.Chat.Id,
                P(lang, "Оплату отримано, але пакет не розпізнано. Скористайся /paysupport.",
                        "Payment received, but the pack wasn't recognized. Use /paysupport."), null, ct);
            return;
        }

        await Shop.Store.AddPurchaseAsync(userId, pack, pay.TelegramPaymentChargeId, ct);

        // Журнал для /stats і /refund; збій тут не повинен ламати видачу наборів
        try { await Shop.Store.LogPaymentAsync(userId, pack, pay.TelegramPaymentChargeId, ct); }
        catch (Exception ex) { Console.WriteLine($"[payment] log failed: {ex.Message}"); }

        var credits = await Shop.Store.GetCreditsAsync(userId, ct);

        var kb = new InlineKeyboardMarkup(
        [
            [InlineKeyboardButton.WithCallbackData(P(lang, $"💎 Отримати набір ({credits})", $"💎 Get a set ({credits})"), "p:go")],
        ]);

        await SendAsync(bot, msg.Chat.Id,
            P(lang, $"✅ Оплату отримано! Баланс: <b>{credits}</b> {SetWord(lang, credits)}.",
                    $"✅ Payment received! Balance: <b>{credits}</b> {SetWord(lang, credits)}."), kb, ct);
    }

    // ───────────── Видача набору ─────────────

    private static async Task GenerateUniqueAsync(ITelegramBotClient bot, string lang, long userId, long chatId, CancellationToken ct)
    {
        if (!Shop.TryBeginSearch(userId)) return;

        try
        {
            if (!await Shop.Store.TryConsumeAsync(userId, ct))
            {
                await SendAsync(bot, chatId, P(lang, "😕 У тебе немає наборів.", "😕 You have no sets.") + "\n\n" + ShopText(lang, 0), ShopKeyboard(lang, 0), ct);
                return;
            }

            var wait = await SendAsync(bot, chatId,
                P(lang, "⏳ Шукаю унікальні вільні юзернейми… це може зайняти до пів хвилини.",
                        "⏳ Looking for unique available usernames… this can take up to half a minute."), null, ct);

            IReadOnlyList<string> found;
            try
            {
                found = await UniqueFinder.FindAsync(GetChecker(bot), Shop.SetSize, ct);
            }
            catch
            {
                await Shop.Store.RefundAsync(userId, CancellationToken.None);
                throw;
            }

            // Не набрали повний набір — не списуємо
            var complete = found.Count >= Shop.SetSize;
            if (!complete) await Shop.Store.RefundAsync(userId, CancellationToken.None);

            var credits = await Shop.Store.GetCreditsAsync(userId, ct);

            var sb = new StringBuilder();
            sb.AppendLine(P(lang, "💎 <b>Унікальні юзернейми</b>", "💎 <b>Unique usernames</b>"));
            sb.AppendLine();

            if (found.Count == 0)
            {
                sb.AppendLine(P(lang, "Цього разу вільних не знайшлось 😕 Набір повернуто на баланс — спробуй ще раз.",
                                      "No available names this time 😕 The set was returned to your balance — try again."));
            }
            else
            {
                foreach (var name in found) sb.AppendLine($"✅ <code>{WebUtility.HtmlEncode(name)}</code>");
                sb.AppendLine();
                sb.AppendLine(P(lang, "Тапни — скопіюється. Займай швидше: ім'я може зникнути будь-якої миті.",
                                      "Tap to copy. Grab it fast: a name can disappear at any moment."));
                if (!complete)
                    sb.AppendLine(P(lang, $"Знайшлось лише {found.Count}, тому набір не списано.",
                                          $"Only {found.Count} found, so the set wasn't charged."));
                sb.AppendLine(P(lang, "<i>Перевірено щойно, але остаточно підтверджує лише Telegram.</i>",
                                      "<i>Just checked, but only Telegram can confirm it for sure.</i>"));
            }

            sb.AppendLine();
            sb.Append(P(lang, $"Залишилось: <b>{credits}</b> {SetWord(lang, credits)}",
                              $"Left: <b>{credits}</b> {SetWord(lang, credits)}"));

            var kb = new InlineKeyboardMarkup(
            [
                [credits > 0
                    ? InlineKeyboardButton.WithCallbackData(P(lang, $"💎 Ще набір ({credits})", $"💎 Another set ({credits})"), "p:go")
                    : InlineKeyboardButton.WithCallbackData(P(lang, "⭐ Докупити", "⭐ Buy more"), "p")],
                [InlineKeyboardButton.WithCallbackData(P(lang, "⬅️ Меню", "⬅️ Menu"), "m")],
            ]);

            await EditAsync(bot, wait, sb.ToString(), kb, ct);
        }
        finally
        {
            Shop.EndSearch(userId);
        }
    }
}
