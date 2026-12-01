using System.Net;
using Telegram.Bot.Types.ReplyMarkups;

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

    private static string AboutText()
    {
        var support = SupportContact is { } s
            ? $"\n💬 Підтримка: {WebUtility.HtmlEncode(s)}"
            : "";

        return
            "ℹ️ <b>Про NickGenBot</b>\n\n" +
            "Telegram-бот, який допомагає придумати нік, знайти вільний юзернейм " +
            "і намалювати аватар за описом.\n\n" +

            "<b>Що вміє</b>\n" +
            "🎭 Ніки в 6 стилях — з декором і юнікод-шрифтами\n" +
            "🔗 Юзернейми з перевіркою, чи вони вільні\n" +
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

            $"🌐 Сайт: {SiteUrl}" + support + "\n\n" +
            "<i>Зроблено на .NET 8 і Telegram.Bot.</i>";
    }

    private static InlineKeyboardMarkup AboutKeyboard()
    {
        var rows = new List<InlineKeyboardButton[]>
        {
            new[]
            {
                InlineKeyboardButton.WithUrl("🌐 Сайт", SiteUrl),
                InlineKeyboardButton.WithUrl("🎵 Melodust", MelodustUrl),
            },
        };

        if (ChannelUrl is { } channel)
            rows.Add([InlineKeyboardButton.WithUrl("📣 Канал XGroup SoftWare", channel)]);

        if (SupportContact is { } contact && contact.StartsWith('@'))
            rows.Add([InlineKeyboardButton.WithUrl("💬 Написати розробнику", $"https://t.me/{contact[1..]}")]);

        rows.Add([InlineKeyboardButton.WithCallbackData("⬅️ Меню", "m")]);
        return new InlineKeyboardMarkup(rows);
    }
}
