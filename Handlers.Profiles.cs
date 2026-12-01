using System.Net;
using System.Text;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;
using static NickGenBot.Loc;

namespace NickGenBot;

// Ніки під платформи (Discord, Instagram, ...) і генератор біо
public static partial class Handlers
{
    // ═════════════ 🧩 Платформи ═════════════

    private static string BaseWordLine(string lang, long userId) =>
        LastWord.TryGetValue(userId, out var w)
            ? P(lang, $"\nБаза: «{WebUtility.HtmlEncode(w)}»", $"\nBase: “{WebUtility.HtmlEncode(w)}”")
            : "";

    private static async Task ShowPlatformMenuAsync(
        ITelegramBotClient bot, string lang, long userId, long chatId, Message? source, CancellationToken ct)
    {
        var text = P(lang,
            "🧩 <b>Ніки під платформи</b>\n\nОбери платформу — підберу імена з урахуванням її правил (довжина, символи).\n" +
            "<i>Надішли мені слово, і воно стане основою для імен.</i>",
            "🧩 <b>Names for platforms</b>\n\nPick a platform — I'll make names that follow its rules (length, characters).\n" +
            "<i>Send me a word and it will become the base for the names.</i>") + BaseWordLine(lang, userId);

        var rows = new List<InlineKeyboardButton[]>();
        for (var i = 0; i < Platforms.All.Length; i += 2)
        {
            rows.Add(Platforms.All.Skip(i).Take(2)
                .Select(p => InlineKeyboardButton.WithCallbackData($"{p.Emoji} {p.Name}", $"pf:{p.Id}"))
                .ToArray());
        }
        rows.Add([InlineKeyboardButton.WithCallbackData(P(lang, "⬅️ Меню", "⬅️ Menu"), "m")]);

        await ShowAsync(bot, source, chatId, text, new InlineKeyboardMarkup(rows), ct);
    }

    private static async Task ShowPlatformResultAsync(
        ITelegramBotClient bot, string lang, long userId, long chatId, Message? source, Platform platform, CancellationToken ct)
    {
        LastWord.TryGetValue(userId, out var word);
        var names = Platforms.Generate(platform, word);
        Users.Hit($"feat:platform:{platform.Id}");

        var sb = new StringBuilder();
        sb.AppendLine($"{platform.Emoji} <b>{platform.Name}</b>");
        sb.AppendLine($"<i>{WebUtility.HtmlEncode(P(lang, platform.RulesUk, platform.RulesEn))}</i>");
        sb.AppendLine();

        if (names.Count == 0)
            sb.AppendLine(P(lang, "Не вдалося підібрати імена з цього слова — спробуй інше або «Випадкові».",
                                  "Couldn't make names from this word — try another one or “Random”."));
        foreach (var n in names) sb.AppendLine($"<code>{WebUtility.HtmlEncode(n)}</code>");

        sb.AppendLine();
        sb.Append(P(lang, "Тапни на імʼя — скопіюється. Доступність на самій платформі не перевіряється.",
                          "Tap a name to copy it. Availability on the platform itself isn't checked."));
        sb.Append(BaseWordLine(lang, userId));

        var rows = new List<InlineKeyboardButton[]>
        {
            new[] { InlineKeyboardButton.WithCallbackData(P(lang, "🔄 Ще", "🔄 More"), $"pf:{platform.Id}") },
        };
        if (word is not null)
            rows.Add([InlineKeyboardButton.WithCallbackData(P(lang, "🎲 Випадкові (без слова)", "🎲 Random (no word)"), $"pf:{platform.Id}:r")]);
        rows.Add([InlineKeyboardButton.WithCallbackData(P(lang, "🧩 Інша платформа", "🧩 Another platform"), "pf")]);
        rows.Add([InlineKeyboardButton.WithCallbackData(P(lang, "⬅️ Меню", "⬅️ Menu"), "m")]);

        await ShowAsync(bot, source, chatId, sb.ToString(), new InlineKeyboardMarkup(rows), ct);
    }

    private static async Task OnPlatformCommandAsync(
        ITelegramBotClient bot, string lang, long userId, long chatId, string arg, CancellationToken ct)
    {
        // /platform  |  /platform discord  |  /platform discord слово
        var split = arg.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var platform = split.Length > 0 ? Platforms.Find(split[0].ToLowerInvariant()) : null;

        if (platform is null)
        {
            await ShowPlatformMenuAsync(bot, lang, userId, chatId, null, ct);
            return;
        }

        if (split.Length > 1 && split[1].Length <= 32) LastWord[userId] = split[1];
        await ShowPlatformResultAsync(bot, lang, userId, chatId, null, platform, ct);
    }

    private static async Task OnPlatformCallbackAsync(
        ITelegramBotClient bot, string lang, long userId, Message msg, string[] parts, CancellationToken ct)
    {
        var platform = parts.Length > 1 ? Platforms.Find(parts[1]) : null;

        if (platform is null)
        {
            await ShowPlatformMenuAsync(bot, lang, userId, msg.Chat.Id, msg, ct);
            return;
        }

        if (parts.Length > 2 && parts[2] == "r") LastWord.TryRemove(userId, out _);
        await ShowPlatformResultAsync(bot, lang, userId, msg.Chat.Id, msg, platform, ct);
    }

    // ═════════════ 📝 Біо ═════════════

    private static string BuildBioResult(string lang, NickStyle? style, long userId)
    {
        LastWord.TryGetValue(userId, out var word);
        var bios = BioGenerator.Generate(style, lang, word);

        var sb = new StringBuilder();
        sb.AppendLine($"📝 <b>{P(lang, "Біо", "Bio")}</b> · {StyleLabel(lang, style)}");
        sb.AppendLine();
        foreach (var bio in bios) sb.AppendLine($"<code>{WebUtility.HtmlEncode(bio)}</code>");
        sb.AppendLine();
        sb.Append(P(lang,
            $"Тапни — скопіюється. Усі до {BioGenerator.MaxLength} символів: влізуть у біо Telegram.",
            $"Tap to copy. All within {BioGenerator.MaxLength} characters, so they fit a Telegram bio."));
        sb.Append(BaseWordLine(lang, userId));
        return sb.ToString();
    }
}
