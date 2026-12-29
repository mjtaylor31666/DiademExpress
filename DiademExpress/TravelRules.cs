namespace DiademExpress;

internal static class TravelRules
{
    public const uint Foundation = 418, Firmament = 886, FoundationAetheryte = 70;
    public const uint Thomelin = 1031682, Aurvael = 1031694, TowardsTheFirmament = 69208;
    public static bool IsDiadem(uint zone) => zone is 901 or 929 or 939;
    public static bool IsGatherer(uint job, int level) => job is 16 or 17 or 18 && level >= 10;
    private static bool Has(string text, string part) => text.Contains(part, StringComparison.OrdinalIgnoreCase);
    private static bool Excluded(string text) => Has(text, "cancel") || Has(text, "nothing") || Has(text, "leave") ||
        Has(text, "learn") || Has(text, "about") || Has(text, "information") || Has(text, "return") || Has(text, "what is") ||
        Has(text, "not ") || Has(text, "no longer") || Has(text, "withdraw");
    private static bool TravelVerb(string text) => new[] {"travel","enter","depart","journey","explore","embark","venture","head to","go to","set off","fly","visit","participate","join","commence","undertake","register","queue","proceed","begin","ready"}.Any(x=>Has(text,x));
    public static bool IsTravelChoice(string text, bool diadem)
    {
        text = text.Trim();
        if (Excluded(text)) return false;
        var target = diadem ? "Diadem" : "Firmament";
        return (Has(text, target) && (TravelVerb(text) || text.Equals("The "+target, StringComparison.OrdinalIgnoreCase))) ||
            (diadem && (Has(text, "exploratory mission") || Has(text, "gathering foray")) && TravelVerb(text));
    }
    public static bool IsTravelPrompt(string text, bool diadem)
    {
        if (Excluded(text)) return false;
        return (Has(text,diadem?"Diadem":"Firmament") || (diadem && (Has(text,"exploratory mission") || Has(text,"gathering foray")))) &&
            (TravelVerb(text) || Has(text,"are you sure") || Has(text,"wish to"));
    }
    public static bool IsTicketPrompt(string text) => Has(text, "aetheryte ticket") && (Has(text,"use") || Has(text,"expend")) && !Excluded(text);
    public static bool IsDiademTitle(string title) => title.Trim().Equals("The Diadem",StringComparison.OrdinalIgnoreCase) ||
        title.Trim().Equals("Diadem",StringComparison.OrdinalIgnoreCase);
}
