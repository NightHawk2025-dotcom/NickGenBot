using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.InlineQueryResults;
using static NickGenBot.Loc;

namespace NickGenBot;

// Інлайн-режим (@бот слово у будь-якому чаті) і блокування бота
public static partial class Handlers
{
    private static async Task OnInlineQueryAsync(ITelegramBotClient bot, InlineQuery query, CancellationToken ct)
    {
        // Інлайн має відповісти швидко, тому тут без перевірки вільності — лише генерація
        var lang = Users.LangCached(query.From.Id, query.From.LanguageCode);
        var word = query.Query.Trim();
        if (word.Length > 32) word = word[..32];

        var nicks = word.Length == 0
            ? NickGenerator.Nicknames(null, 10)
            : NickGenerator.NicknamesFromWord(word, 10);

        var usernames = word.Length == 0
            ? NickGenerator.Usernames(null, 6)
            : NickGenerator.UsernamesFromWord(word, 6);

        var results = new List<InlineQueryResult>();

        for (var i = 0; i < nicks.Count; i++)
        {
            results.Add(new InlineQueryResultArticle($"n{i}", nicks[i], new InputTextMessageContent(nicks[i]))
            {
                Description = P(lang, "Нік — натисни, щоб надіслати", "Nickname — tap to send"),
            });
        }

        for (var i = 0; i < usernames.Count; i++)
        {
            results.Add(new InlineQueryResultArticle($"u{i}", usernames[i], new InputTextMessageContent(usernames[i]))
            {
                Description = P(lang, "Юзернейм (вільність не перевірено)", "Username (availability not checked)"),
            });
        }

        // Короткий кеш, щоб кожне наступне відкриття давало нові варіанти
        await bot.AnswerInlineQuery(query.Id, results, cacheTime: 3, isPersonal: true, cancellationToken: ct);
        Users.Hit("feat:inline");
    }

    // Користувач заблокував бота або розблокував його — так розсилка не б'є в порожнечу
    private static void OnMyChatMember(ChatMemberUpdated update)
    {
        if (update.Chat.Type != ChatType.Private) return;

        if (update.NewChatMember.Status == ChatMemberStatus.Kicked)
            Users.MarkBlocked(update.From.Id);
        else if (update.NewChatMember.Status == ChatMemberStatus.Member)
            _ = Users.LangAsync(update.From.Id, update.From.LanguageCode, CancellationToken.None, force: true);
    }
}
