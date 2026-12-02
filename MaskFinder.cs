using System.Text;

namespace NickGenBot;

/// <summary>
/// Пошук вільних юзернеймів за маскою.
///   ?   — одна невідома літера:  ab?de
///   *   — префікс або суфікс (один, на початку чи в кінці): kira*  або  *wolf
///         Без ? і *: цілий юзернейм — літери додаються з боків.
/// </summary>
public static class MaskFinder
{
    private const int MaxRounds = 6;
    private const int BatchSize = 24;

    private static readonly string Vowels = "aeiou";
    private static readonly string Consonants = "bdfghjklmnprstvz";

    public sealed record ParsedMask(string Pattern, string? Fixed, bool Suffix, bool HasStar, bool Both = false)
    {
        public int WildcardCount => Pattern.Count(c => c == '?');
    }

    /// <summary>null — маска некоректна; error заповнюється ключем причини.</summary>
    public static ParsedMask? Parse(string input, out string error)
    {
        error = "";
        var m = input.Trim().TrimStart('@').ToLowerInvariant();

        if (m.Length < 2 || m.Any(c => !(c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' or '?' or '*')))
        {
            error = "chars";
            return null;
        }

        var stars = m.Count(c => c == '*');
        if (stars > 1 || (stars == 1 && m[0] != '*' && m[^1] != '*'))
        {
            error = "star";
            return null;
        }

        if (stars == 1)
        {
            var suffix = m[0] == '*';
            var fixedPart = m.Trim('*');
            if (fixedPart.Length is < 1 or > 28)
            {
                error = "fixed";
                return null;
            }
            return new ParsedMask(m, fixedPart, suffix, true);
        }

        // Без ? і *: це цілий юзернейм — шукаємо вільні варіанти, додаючи літери на початку чи в кінці
        if (!m.Contains('?'))
        {
            if (m.Length > 28)
            {
                error = "len";
                return null;
            }
            return new ParsedMask(m, m, false, true, Both: true);
        }

        if (m.Length is < 5 or > 32)
        {
            error = "len";
            return null;
        }

        return new ParsedMask(m, null, false, false);
    }

    public static async Task<IReadOnlyList<string>> FindAsync(UsernameChecker checker, ParsedMask mask, int count, CancellationToken ct)
    {
        var found = new List<string>();
        var tried = new HashSet<string>();

        for (var round = 0; round < MaxRounds && found.Count < count; round++)
        {
            var batch = new List<string>();
            for (var guard = 0; batch.Count < BatchSize && guard < BatchSize * 12; guard++)
            {
                var name = Generate(mask);
                if (NickGenerator.IsValidUsername(name) && tried.Add(name)) batch.Add(name);
            }

            if (batch.Count == 0) break;

            var results = await checker.CheckManyAsync(batch, ct);
            found.AddRange(results.Where(r => r.Status == UsernameStatus.Free).Select(r => r.Name));
        }

        return found.Take(count).ToList();
    }

    private static string Generate(ParsedMask mask)
    {
        var pattern = mask.Pattern;

        if (mask.HasStar)
        {
            var fixedPart = mask.Fixed!;
            var total = Math.Min(32, Math.Max(5, fixedPart.Length + Random.Shared.Next(1, 4))); // додаємо 1–3 літери
            if (total <= fixedPart.Length) total = fixedPart.Length + 1;

            var suffix = mask.Both ? Random.Shared.Next(2) == 0 : mask.Suffix;
            var fill = new string('?', total - fixedPart.Length);
            pattern = suffix ? fill + fixedPart : fixedPart + fill;
        }

        var sb = new StringBuilder();
        for (var i = 0; i < pattern.Length; i++)
        {
            if (pattern[i] != '?') { sb.Append(pattern[i]); continue; }

            var prev = sb.Length > 0 ? sb[^1] : '\0';
            var next = i + 1 < pattern.Length ? pattern[i + 1] : '\0';
            sb.Append(PickLetter(prev, next));
        }

        return sb.ToString();
    }

    // Чергуємо голосні й приголосні, щоб імена були вимовні
    private static char PickLetter(char prev, char next)
    {
        var prevVowel = Vowels.Contains(prev);
        var prevCons = Consonants.Contains(prev);
        var nextVowel = Vowels.Contains(next);

        bool vowel;
        if (prevVowel) vowel = Random.Shared.Next(100) < 12;
        else if (prevCons) vowel = Random.Shared.Next(100) < 75;
        else vowel = nextVowel ? Random.Shared.Next(100) < 20 : Random.Shared.Next(100) < 45;

        var set = vowel ? Vowels : Consonants;
        return set[Random.Shared.Next(set.Length)];
    }
}
