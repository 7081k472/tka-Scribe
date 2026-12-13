namespace TkaScribe;
// Program language (Settings · General): English (default) or German. Until 0.12.2 German could be chosen for the manual; 0.12.3 to 0.15.0.0
// were English only (user decision 2026-12-02); 0.15.0.1 brings German back for the whole program, its help and its manual (user request
// 2026-12-12). Localization does the work; a preview or test can force a language with LanguageOverride.
internal static class ProgramLanguage
{
    internal static readonly string[] Options=Localization.Languages;
    internal static readonly string[] Labels=["English (default)","Deutsch"];
    internal static string? LanguageOverride;
    internal static string Code=>Localization.Code;
    internal static string Normalize(string? value)=>Localization.Normalize(value);
    internal static void Set(string? value){Localization.Install();Localization.Set(LanguageOverride??value);}
    internal static string ManualFile=>Localization.IsGerman?"manual-de.json":"manual.json";
    internal static string HelpResource=>Localization.IsGerman?"TkaScribe.Help.de.json":"TkaScribe.Help.json";
}
