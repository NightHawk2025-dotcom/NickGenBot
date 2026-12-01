namespace NickGenBot;

/// <summary>Мова інтерфейсу: "uk" (за замовчуванням) або "en".</summary>
public static class Loc
{
    public const string Uk = "uk";
    public const string En = "en";

    public static string Norm(string? lang) => lang == En ? En : Uk;

    /// <summary>Вибір тексту за мовою: P(lang, "українською", "in English").</summary>
    public static string P(string lang, string uk, string en) => lang == En ? en : uk;

    public static string SetWord(string lang, int n)
    {
        if (lang == En) return n == 1 ? "set" : "sets";

        var m10 = n % 10;
        var m100 = n % 100;
        if (m10 == 1 && m100 != 11) return "набір";
        if (m10 is >= 2 and <= 4 && m100 is not (>= 12 and <= 14)) return "набори";
        return "наборів";
    }

    public static string DayWord(string lang, int n)
    {
        if (lang == En) return n == 1 ? "day" : "days";

        var m10 = n % 10;
        var m100 = n % 100;
        if (m10 == 1 && m100 != 11) return "день";
        if (m10 is >= 2 and <= 4 && m100 is not (>= 12 and <= 14)) return "дні";
        return "днів";
    }

    /// <summary>«5 год 12 хв» / «5h 12m».</summary>
    public static string Duration(string lang, int seconds)
    {
        var h = seconds / 3600;
        var m = seconds % 3600 / 60;
        if (h == 0 && m == 0) m = 1;
        return lang == En
            ? (h > 0 ? $"{h}h {m}m" : $"{m}m")
            : (h > 0 ? $"{h} год {m} хв" : $"{m} хв");
    }
}
