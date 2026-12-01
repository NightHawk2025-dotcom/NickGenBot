using System.Text;

namespace NickGenBot;

/// <summary>
/// Пошук вільних юзернеймів за маскою.
///   ?   — одна невідома літера:  ab?de
///   *   — префікс або суфікс (один, на початку чи в кінці): kira*  або  *wolf
///         Довжина добирається автоматично (5–7 символів).
/// </summary>
public static class MaskFinder
{
    private const int MaxRounds = 6;
    private const int BatchSize = 24;

    private static readonly string Vowels = "aeiou";
    private static readonly string Consonants = "bdfghjklmnprstvz";

    public sealed record ParsedMask(string Pattern, string? Fixed, bool Suffix, bool HasStar)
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
            if (fixedPart.Length is < 1 or > 6 || fixedPart.Contains('?'))
            {
                error = "fixed";
                return null;
            }
            return new ParsedMask(m, fixedPart, suffix, true);
        }

        if (m.Length is < 5 or > 32)
        {
            error = "len";
            return null;
        }

        if (!m.Contains('?'))
        {
            error = "nowild";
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
            var min = Math.Max(5, fixedPart.Length + 1);
            var total = Random.Shared.Next(min, 8); // 5–7
            if (total <= fixedPart.Length) total = fixedPart.Length + 1;

            var fill = new string('?', total - fixedPart.Length);
            pattern = mask.Suffix ? fill + fixedPart : fixedPart + fill;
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
