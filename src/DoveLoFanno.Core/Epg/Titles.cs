using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DoveLoFanno.Epg;

/// <summary>Normalizzazione di titoli e nomi di canale (da Genres.Plain, EpgGuide.TitleKey e EpgGuide.Norm).</summary>
public static partial class Titles
{
    /// <summary>Minuscole senza accenti; l'apostrofo separa le parole ("L' Amica" e "L'amica" diventano "l amica").</summary>
    public static string Plain(string? s)
    {
        if (s == null) return "";
        string d = s.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var b = new StringBuilder(d.Length);
        foreach (char c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(c);
        return b.ToString().Replace('\'', ' ').Replace('’', ' ');
    }

    /// <summary>Titolo per i confronti: minuscole, senza accenti, punteggiatura e articolo iniziale.</summary>
    public static string TitleKey(string? s)
    {
        string t = Plain(s);
        t = NonAlnum().Replace(t, " ").Trim();
        t = LeadingArticle().Replace(t, "");
        return t;
    }

    /// <summary>
    /// Titolo da mostrare: senza «(Film)» in fondo, che Rai Movie aggiunge ai titoli della guida
    /// («La notte dei serpenti (Film)», 01/12/2026, Antonio).
    /// </summary>
    public static string Display(string? s) => s == null ? "" : FilmSuffix().Replace(s, "").Trim();

    /// <summary>
    /// Titolo della guida senza le etichette del passaggio in fondo: «1^TV», «- 1^TV», «(Prima TV)», «(Diretta)»,
    /// «(Replica)». Sky le scrive dentro il titolo e la stessa serie diventava tre serie diverse (cartelle per Plex,
    /// «Registra la serie», repliche non riconosciute): «X Factor», «X Factor 1^TV», «X Factor (Diretta)», 04/12/2026.
    /// </summary>
    public static string WithoutBroadcastTags(string? s)
    {
        if (string.IsNullOrEmpty(s)) return s ?? "";
        string t = s.Trim();
        while (true)
        {
            string n = BroadcastTag().Replace(t, "").Trim();
            if (n == t || n.Length == 0) return t;
            t = n;
        }
    }

    [GeneratedRegex(@"\s*(?:[-–]\s*)?(?:\(\s*(?:1\s*\^\s*tv|1\s*[aª°]\s*tv|prima\s+tv|prima\s+visione|diretta|in\s+diretta|replica)\s*\)|\b1\s*\^\s*tv|\b1\s*[aª]\s*tv|\bprima\s+tv)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex BroadcastTag();

    /// <summary>Nome di canale normalizzato: "Canale.5.it", "Rai 1 HD  101", "TV8.HD.it" diventano "canale5", "rai1", "tv8".</summary>
    public static string ChannelKey(string? s)
    {
        if (s == null) return "";
        s = s.ToLowerInvariant().Trim();
        s = ItSuffix().Replace(s, "");
        s = TrailingNumbering().Replace(s, "");
        s = HdWord().Replace(s, "");
        return NonAlnumSingle().Replace(s, "");
    }

    [GeneratedRegex(@"\s*\((film|movie)\)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex FilmSuffix();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonAlnum();

    [GeneratedRegex("[^a-z0-9]")]
    private static partial Regex NonAlnumSingle();

    [GeneratedRegex(@"^(il|lo|la|i|gli|le|l|un|uno|una|the|a|an)\s+")]
    private static partial Regex LeadingArticle();

    [GeneratedRegex(@"\.it$")]
    private static partial Regex ItSuffix();

    [GeneratedRegex(@"[.\s]{2,}\d+$")]
    private static partial Regex TrailingNumbering();

    [GeneratedRegex(@"\b(hd|fhd|uhd)\b")]
    private static partial Regex HdWord();
}
