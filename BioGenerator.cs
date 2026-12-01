using System.Text;

namespace NickGenBot;

/// <summary>Короткі біо для профілю (до 70 символів — ліміт біо в Telegram без Premium).</summary>
public static class BioGenerator
{
    public const int MaxLength = 70;

    private sealed record Set(string[] Uk, string[] En, string[] Emoji);

    private static readonly Dictionary<NickStyle, Set> Sets = new()
    {
        [NickStyle.Cool] = new(
            ["тихий, але небезпечний", "не здаюсь ніколи", "менше слів, більше діла", "іду вперед, поки інші сплять", "сам собі легенда", "спокій — моя сила"],
            ["quiet but dangerous", "never backing down", "less talk, more action", "moving in silence", "built different", "calm is my power"],
            ["😎", "⚡", "🔥", "🐺", "🛡️", "🦅"]),

        [NickStyle.Cute] = new(
            ["збираю тепло й чай", "трішки магії щодня", "мʼякий настрій", "хмаринка у кишені", "люблю котиків і каву", "дарую посмішки"],
            ["collecting warmth and tea", "a little magic every day", "soft vibes only", "a cloud in my pocket", "cats and coffee lover", "spreading smiles"],
            ["🌸", "☁️", "🧸", "🍑", "✨", "🐰"]),

        [NickStyle.Gamer] = new(
            ["клач або нічого", "ще одна катка", "респавн — моє друге імʼя", "ранг росте, нерви міцнішають", "gg wp", "афк тільки в житті"],
            ["clutch or nothing", "one more match", "respawn is my middle name", "rank goes up, nerves hold", "gg wp", "afk only in real life"],
            ["🎮", "🕹️", "👾", "🏆", "💀", "🔫"]),

        [NickStyle.Dark] = new(
            ["тінь серед світла", "ніч — мій дім", "тиша гучніша за слова", "сумніви залишаю на ранок", "місяць знає все", "холодна голова, темна душа"],
            ["a shadow in the light", "night is my home", "silence louder than words", "doubts can wait till dawn", "the moon knows everything", "cold mind, dark soul"],
            ["🖤", "🌑", "🦇", "🥀", "🕯️", "☾"]),

        [NickStyle.Anime] = new(
            ["головний герой свого сюжету", "сакура й тихий вечір", "ще одна серія — і спати", "мрії в стилі шонен", "дух самурая в серці", "ніби кадр із аніме"],
            ["main character of my story", "sakura and a quiet evening", "one more episode, then sleep", "shonen-style dreams", "a samurai spirit inside", "like a frame from an anime"],
            ["🌸", "⛩️", "🦊", "🍥", "🎴", "✨"]),

        [NickStyle.Funny] = new(
            ["не прокидайте — я у відпустці", "живу на каві та мемах", "експерт з відкладання справ", "борщ — мій особистий тренер", "тут могла бути ваша реклама", "працюю над ліні"],
            ["do not wake me, I'm on vacation", "powered by coffee and memes", "procrastination expert", "pizza is my personal trainer", "your ad could be here", "working on my laziness"],
            ["🤡", "🥔", "🦆", "🍌", "😴", "🤪"]),
    };

    public static IReadOnlyList<string> Generate(NickStyle? style, string lang, string? word, int count = 6)
    {
        var result = new List<string>();
        var seen = new HashSet<string>();

        for (var guard = 0; result.Count < count && guard < 200; guard++)
        {
            var st = style ?? Random.Shared.GetItems(Enum.GetValues<NickStyle>(), 1)[0];
            var set = Sets[st];
            var phrases = lang == Loc.En ? set.En : set.Uk;

            var phrase = Pick(phrases);
            var e1 = Pick(set.Emoji);
            var e2 = Pick(set.Emoji);

            var bio = Random.Shared.Next(6) switch
            {
                0 => $"{e1} {phrase}",
                1 => $"{phrase} {e1}",
                2 => $"{e1} {phrase} {e2}",
                3 => $"{phrase} | {Pick(phrases)}",
                4 => word is null ? $"{e1} {phrase} {e2}" : $"{word} • {phrase} {e1}",
                _ => word is null ? $"『 {phrase} 』" : $"{e1} {word} | {phrase}",
            };

            // Для англійських фраз іноді береться красивий юнікод-шрифт
            if (IsAscii(bio.Replace(e1, "").Replace(e2, "")) && Random.Shared.Next(3) == 0)
                bio = Random.Shared.Next(2) == 0 ? NickGenerator.ToScript(bio) : NickGenerator.ToMono(bio);

            if (bio.Length <= MaxLength && seen.Add(bio)) result.Add(bio);
        }

        return result;
    }

    private static string Pick(string[] items) => items[Random.Shared.Next(items.Length)];

    private static bool IsAscii(string s) => s.All(c => c < 128);
}
