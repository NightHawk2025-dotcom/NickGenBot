using System.Net;
using System.Text;
using NickGenBot;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

var token = Environment.GetEnvironmentVariable("BOT_TOKEN");
if (string.IsNullOrWhiteSpace(token))
{
    Console.Error.WriteLine("Не задано BOT_TOKEN. Отримай токен у @BotFather і додай у Properties/launchSettings.json.");
    return 1;
}

if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SUPABASE_URL")) ||
    string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SUPABASE_SERVICE_KEY")))
{
    Console.Error.WriteLine("Не задано SUPABASE_URL або SUPABASE_SERVICE_KEY.");
    return 1;
}

var bot = new TelegramBotClient(token);

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

// Health-check для Render (Web Service вимагає відкритий порт) і для зовнішнього пінгу
var port = Environment.GetEnvironmentVariable("PORT") ?? "10000";
var http = new HttpListener();
http.Prefixes.Add($"http://*:{port}/");
http.Start();
_ = Task.Run(async () =>
{
    var body = Encoding.UTF8.GetBytes("OK");
    while (!cts.IsCancellationRequested)
    {
        try
        {
            var ctx = await http.GetContextAsync();
            ctx.Response.ContentType = "text/plain";
            ctx.Response.ContentLength64 = body.Length;
            await ctx.Response.OutputStream.WriteAsync(body);
            ctx.Response.Close();
        }
        catch when (cts.IsCancellationRequested) { break; }
        catch { /* ігноруємо поодинокі збої */ }
    }
});

var me = await bot.GetMe(cts.Token);
Handlers.BotUsername = me.Username;

BotCommand[] CommandsUk =
[
    new BotCommand { Command = "start", Description = "Меню" },
    new BotCommand { Command = "nick", Description = "Згенерувати ніки" },
    new BotCommand { Command = "username", Description = "Згенерувати юзернейми" },
    new BotCommand { Command = "platform", Description = "Ніки під Discord, Instagram, Roblox…" },
    new BotCommand { Command = "bio", Description = "Біо для профілю" },
    new BotCommand { Command = "avatar", Description = "Аватар за описом" },
    new BotCommand { Command = "mask", Description = "Пошук юзернейма за маскою" },
    new BotCommand { Command = "watch", Description = "Стежити за зайнятим юзернеймом" },
    new BotCommand { Command = "daily", Description = "Безкоштовний набір щодня" },
    new BotCommand { Command = "shop", Description = "Унікальні юзернейми (платно)" },
    new BotCommand { Command = "balance", Description = "Мій баланс наборів" },
    new BotCommand { Command = "lang", Description = "Мова / Language" },
    new BotCommand { Command = "paysupport", Description = "Проблеми з оплатою" },
    new BotCommand { Command = "about", Description = "Про бота і розробника" },
];

BotCommand[] CommandsEn =
[
    new BotCommand { Command = "start", Description = "Menu" },
    new BotCommand { Command = "nick", Description = "Generate nicknames" },
    new BotCommand { Command = "username", Description = "Generate usernames" },
    new BotCommand { Command = "platform", Description = "Names for Discord, Instagram, Roblox…" },
    new BotCommand { Command = "bio", Description = "Profile bio" },
    new BotCommand { Command = "avatar", Description = "Avatar from a description" },
    new BotCommand { Command = "mask", Description = "Find a username by mask" },
    new BotCommand { Command = "watch", Description = "Watch a taken username" },
    new BotCommand { Command = "daily", Description = "Free set every day" },
    new BotCommand { Command = "shop", Description = "Unique usernames (paid)" },
    new BotCommand { Command = "balance", Description = "My sets balance" },
    new BotCommand { Command = "lang", Description = "Мова / Language" },
    new BotCommand { Command = "paysupport", Description = "Payment problems" },
    new BotCommand { Command = "about", Description = "About the bot and developer" },
];

await bot.SetMyCommands(CommandsUk, cancellationToken: cts.Token);

// Англомовне меню команд і адмінські команди — не критично, якщо не вдасться
try
{
    await bot.SetMyCommands(CommandsEn, languageCode: "en", cancellationToken: cts.Token);

    foreach (var adminId in Users.AdminIds)
    {
        BotCommand[] adminCommands =
        [
            .. CommandsUk,
            new BotCommand { Command = "stats", Description = "Статистика (адмін)" },
            new BotCommand { Command = "broadcast", Description = "Розсилка (адмін)" },
            new BotCommand { Command = "gifts", Description = "Щоденні подарунки (адмін)" },
            new BotCommand { Command = "refund", Description = "Повернення Stars (адмін)" },
        ];
        await bot.SetMyCommands(adminCommands, scope: new BotCommandScopeChat { ChatId = adminId }, cancellationToken: cts.Token);
    }
}
catch (Exception ex)
{
    Console.WriteLine($"[commands] не вдалося оновити додаткові меню команд: {ex.Message}");
}

// Текст у профілі бота («Що вміє цей бот?» і короткий опис). Не критично, якщо не вдасться.
try
{
    await bot.SetMyShortDescription(
        shortDescription: "Ніки, юзернейми, біо й аватари. Від XGroup SoftWare.",
        cancellationToken: cts.Token);
    await bot.SetMyDescription(
        description: "Генерую ніки, юзернейми й біо, перевіряю, чи вони вільні, стежу за зайнятими іменами і малюю аватари за описом. " +
                     "Розробник — XGroup SoftWare (xgroupsoftware.xyz).",
        cancellationToken: cts.Token);

    await bot.SetMyShortDescription(
        shortDescription: "Nicknames, usernames, bios and avatars. By XGroup SoftWare.",
        languageCode: "en",
        cancellationToken: cts.Token);
    await bot.SetMyDescription(
        description: "I generate nicknames, usernames and bios, check availability, watch taken names and draw avatars from a description. " +
                     "Developer — XGroup SoftWare (xgroupsoftware.xyz).",
        languageCode: "en",
        cancellationToken: cts.Token);
}
catch (Exception ex)
{
    Console.WriteLine($"[profile] не вдалося оновити опис бота: {ex.Message}");
}

bot.StartReceiving(
    new DefaultUpdateHandler(Handlers.HandleUpdateAsync, Handlers.HandleErrorAsync),
    new ReceiverOptions
    {
        AllowedUpdates =
        [
            UpdateType.Message, UpdateType.CallbackQuery, UpdateType.PreCheckoutQuery,
            UpdateType.InlineQuery, UpdateType.MyChatMember,
        ],
    },
    cts.Token);

// Моніторинг юзернеймів у фоні (працює, поки живий процес)
_ = Task.Run(() => WatchWorker.RunAsync(bot, Handlers.GetChecker(bot), cts.Token));

Console.WriteLine($"Бот @{me.Username} запущено. Ctrl+C — зупинити.");

try { await Task.Delay(Timeout.Infinite, cts.Token); }
catch (OperationCanceledException) { }

return 0;