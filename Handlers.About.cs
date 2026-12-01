using System.Net;
using Telegram.Bot.Types.ReplyMarkups;
using static NickGenBot.Loc;

namespace NickGenBot;

// Розділ «Про бота»: про проєкт, розробника і студію XGroup SoftWare
public static partial class Handlers
{
    // Усі посилання в одному місці — легко міняти
    private const string SiteUrl = "https://xgroupsoftware.xyz";
    private const string MelodustUrl = "https://melodust.xgroupsoftware.xyz";

    // Необов'язкові змінні середовища:
    //   CHANNEL_URL     — посилання на Telegram-канал (напр. https://t.me/your_channel)
    //   SUPPORT_CONTACT — @username підтримки (вже використовується в /paysupport)
    private static string? ChannelUrl => NullIfEmpty(Environment.GetEnvironmentVariable("CHANNEL_URL"));
    private static string? SupportContact => NullIfEmpty(Environment.GetEnvironmentVariable("SUPPORT_CONTACT"));

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string AboutText(string lang)
    {
        var contact = SupportContact is { } s ? WebUtility.HtmlEncode(s) : null;
        var supportUk = contact is null ? "" : $"\n💬 Підтримка: {contact}";
        var supportEn = contact is null ? "" : $"\n💬 Support: {contact}";

        return P(lang,
            "ℹ️ <b>Про NickGenBot</b>\n\n" +
            "Telegram-бот, який допомагає придумати нік, знайти вільний юзернейм " +
            "і намалювати аватар за описом.\n\n" +

            "<b>Що вміє</b>\n" +
            "🎭 Ніки в 6 стилях — з декором і юнікод-шрифтами\n" +
            "🔗 Юзернейми з перевіркою, чи вони вільні\n" +
            "🧩 Імена під Discord, Instagram, TikTok, Minecraft, Roblox, Steam\n" +
            "📝 Короткі біо для профілю\n" +
            "🔎 Пошук вільних юзернеймів за маскою\n" +
            "👁 Моніторинг: напишу, коли зайнятий юзернейм звільниться\n" +
            "🎁 Безкоштовний набір унікальних юзернеймів щодня\n" +
            "💎 Унікальні короткі юзернейми за Telegram Stars\n" +
            "🖼 Аватари за текстовим описом у різних стилях\n\n" +

            "<b>Розробник</b>\n" +
            "Бота створив <b>XGroup SoftWare</b> (Danil) — незалежна студія, " +
            "яка робить програми для Windows, веб-сервіси та Telegram- і Discord-ботів.\n\n" +

            "<b>Інші проєкти XGroup SoftWare</b>\n" +
            "🎵 <b>Melodust</b> — музичний плеєр: бібліотека, тексти пісень, візуалізатор, " +
            "8D-звук, еквалайзер і теми. Є версія для ПК та веб-версія.\n" +
            "🏝 <b>XGroup Islet</b> — «Dynamic Island» для Windows.\n" +
            "🛠 <b>XGroup Editor</b> — редактор модів для Melodust.\n\n" +

            $"🌐 Сайт: {SiteUrl}" + supportUk + "\n\n" +
            "<i>Зроблено на .NET 8 і Telegram.Bot.</i>",

            "ℹ️ <b>About NickGenBot</b>\n\n" +
            "A Telegram bot that helps you come up with a nickname, find an available username " +
            "and draw an avatar from a description.\n\n" +

            "<b>What it does</b>\n" +
            "🎭 Nicknames in 6 styles — with decorations and unicode fonts\n" +
            "🔗 Usernames checked for availability\n" +
            "🧩 Names for Discord, Instagram, TikTok, Minecraft, Roblox, Steam\n" +
            "📝 Short profile bios\n" +
            "🔎 Mask search for available usernames\n" +
            "👁 Watchlist: I'll message you when a taken username becomes free\n" +
            "🎁 A free set of unique usernames every day\n" +
            "💎 Unique short usernames for Telegram Stars\n" +
            "🖼 Avatars from a text description in different styles\n\n" +

            "<b>Developer</b>\n" +
            "Made by <b>XGroup SoftWare</b> (Danil) — an independent studio " +
            "building Windows apps, web services and Telegram and Discord bots.\n\n" +

            "<b>Other XGroup SoftWare projects</b>\n" +
            "🎵 <b>Melodust</b> — a music player: library, lyrics, visualizer, " +
            "8D audio, equalizer and themes. Desktop and web versions.\n" +
            "🏝 <b>XGroup Islet</b> — a “Dynamic Island” for Windows.\n" +
            "🛠 <b>XGroup Editor</b> — a mod editor for Melodust.\n\n" +

            $"🌐 Website: {SiteUrl}" + supportEn + "\n\n" +
            "<i>Built with .NET 8 and Telegram.Bot.</i>");
    }

    private static InlineKeyboardMarkup AboutKeyboard(string lang)
    {
        var rows = new List<InlineKeyboardButton[]>
        {
            new[]
            {
                InlineKeyboardButton.WithUrl(P(lang, "🌐 Сайт", "🌐 Website"), SiteUrl),
                InlineKeyboardButton.WithUrl("🎵 Melodust", MelodustUrl),
            },
        };

        if (ChannelUrl is { } channel)
            rows.Add([InlineKeyboardButton.WithUrl(P(lang, "📣 Канал XGroup SoftWare", "📣 XGroup SoftWare channel"), channel)]);

        if (SupportContact is { } contact && contact.StartsWith('@'))
            rows.Add([InlineKeyboardButton.WithUrl(P(lang, "💬 Написати розробнику", "💬 Message the developer"), $"https://t.me/{contact[1..]}")]);

        rows.Add([InlineKeyboardButton.WithCallbackData(P(lang, "⬅️ Меню", "⬅️ Menu"), "m")]);
        return new InlineKeyboardMarkup(rows);
    }
}
