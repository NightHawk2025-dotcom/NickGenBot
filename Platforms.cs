using System.Text;
using System.Text.RegularExpressions;

namespace NickGenBot;

/// <summary>Ніки під конкретні платформи з їхніми обмеженнями.</summary>
public sealed record Platform(
    string Id, string Emoji, string Name, string RulesUk, string RulesEn, bool UsesNicks, Func<string, string?> Adapt);

public static partial class Platforms
{
    [GeneratedRegex("^[a-z0-9_.]{2,32}$")] private static partial Regex DiscordRx();
    [GeneratedRegex("^[a-z0-9._]{1,30}$")] private static partial Regex InstagramRx();
    [GeneratedRegex("^[a-z0-9._]{2,24}$")] private static partial Regex TikTokRx();
    [GeneratedRegex("^[A-Za-z0-9_]{3,16}$")] private static partial Regex MinecraftRx();
    [GeneratedRegex("^[A-Za-z0-9]+(_[A-Za-z0-9]+)?$")] private static partial Regex RobloxRx();

    public static readonly Platform[] All =
    [
        new("discord", "💬", "Discord",
            "2–32 символи: малі літери, цифри, _ та крапка; без двох крапок підряд.",
            "2–32 chars: lowercase letters, digits, _ and period; no two periods in a row.",
            false, s =>
            {
                var v = Dotted(s);
                return DiscordRx().IsMatch(v) && !v.Contains("..") ? v : null;
            }),

        new("instagram", "📸", "Instagram",
            "до 30 символів: латиниця, цифри, _ та крапка; крапка не на початку й не в кінці.",
            "up to 30 chars: letters, digits, _ and period; no period at the start or end.",
            false, s =>
            {
                var v = Dotted(s);
                return InstagramRx().IsMatch(v) && !v.Contains("..") ? v : null;
            }),

        new("tiktok", "🎵", "TikTok",
            "2–24 символи: латиниця, цифри, _ та крапка; не закінчується крапкою.",
            "2–24 chars: letters, digits, _ and period; can't end with a period.",
            false, s => s.Length <= 24 && TikTokRx().IsMatch(s) && !s.EndsWith('.') ? s : null),

        new("minecraft", "⛏️", "Minecraft",
            "3–16 символів: латиниця, цифри й _ (Java Edition).",
            "3–16 chars: letters, digits and _ (Java Edition).",
            false, s =>
            {
                var v = Pascal(s);
                return MinecraftRx().IsMatch(v) ? v : null;
            }),

        new("roblox", "🧱", "Roblox",
            "3–20 символів: латиниця й цифри, не більше одного _ (не на краях), не лише цифри.",
            "3–20 chars: letters and digits, at most one _ (not at the ends), not digits only.",
            false, s =>
            {
                var v = Pascal(s);
                return v.Length is >= 3 and <= 20 && RobloxRx().IsMatch(v) && !v.All(char.IsDigit) ? v : null;
            }),

        new("steam", "🎮", "Steam",
            "імʼя профілю до 32 символів, підтримує пробіли, юнікод і емодзі.",
            "profile name up to 32 chars; spaces, unicode and emoji are fine.",
            true, s => s.Length <= 32 ? s : null),
    ];

    public static Platform? Find(string id) => All.FirstOrDefault(p => p.Id == id);

    public static IReadOnlyList<string> Generate(Platform platform, string? word, int count = 8)
    {
        var pool = platform.UsesNicks
            ? (word is null ? NickGenerator.Nicknames(null, 30) : NickGenerator.NicknamesFromWord(word, 30))
            : (word is null ? NickGenerator.Usernames(null, 60) : NickGenerator.UsernamesFromWord(word, 60));

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var candidate in pool)
        {
            var adapted = platform.Adapt(candidate);
            if (adapted is not null && seen.Add(adapted)) result.Add(adapted);
            if (result.Count >= count) break;
        }

        return result;
    }

    // Іноді замінюємо _ на крапку, щоб були обидва варіанти
    private static string Dotted(string s) =>
        Random.Shared.Next(2) == 0 ? s : s.Replace('_', '.').Trim('.');

    // silent_wolf → Silent_Wolf (для ігрових платформ виглядає краще, ніж усе малими)
    private static string Pascal(string s)
    {
        var sb = new StringBuilder();
        var upperNext = true;
        foreach (var c in s)
        {
            if (c == '_') { sb.Append(c); upperNext = true; continue; }
            sb.Append(upperNext ? char.ToUpperInvariant(c) : c);
            upperNext = false;
        }
        return sb.ToString();
    }
}
