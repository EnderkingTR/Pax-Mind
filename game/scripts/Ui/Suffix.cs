using System;
using System.Globalization;
using System.Linq;

namespace PaxMind.Ui;

/// <summary>Turkish case endings for names, with the apostrophe: Kosova’nın, Mart’ta, ABD’ye, Avrupa Birliği’nde.</summary>
public static class Suffix
{
    private static readonly CultureInfo Turkish = new("tr-TR");
    private const string Vowels = "aeıioöuü";
    // names that already end in a possessive take an n before the ending
    private static readonly string[] Possessive =
        ["Yönetimi", "Birliği", "Emirlikleri", "Cumhuriyeti", "İli", "Bölgesi", "Kıyısı", "Vadisi", "Çevresi", "Tepeleri", "Adaları", "Sınırı", "Şeridi", "Podrinyesi", "Krallığı"];

    /// <summary>of: Mısır’ın</summary>
    public static string Of(string name) => Put(name, (open, poss, a, i, _) => (open ? "n" : "") + i + "n");
    /// <summary>to: Mısır’a</summary>
    public static string To(string name) => Put(name, (open, poss, a, i, _) => (poss ? "n" : open ? "y" : "") + a);
    /// <summary>in, on: Mısır’da</summary>
    public static string In(string name) => Put(name, (open, poss, a, i, d) => (poss ? "nd" : d) + a);
    /// <summary>from: Mısır’dan</summary>
    public static string From(string name) => Put(name, (open, poss, a, i, d) => (poss ? "nd" : d) + a + "n");

    private delegate string Ending(bool open, bool possessive, string a, string i, string d);

    private static string Put(string name, Ending ending)
    {
        string word = name.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "";
        // letters are read out: A-Be-De, Ka-Ka-Te-Ce
        string sound = word.Length > 1 && word == word.ToUpper(Turkish) ? "e" : Plain(word.ToLower(Turkish));
        char vowel = sound.LastOrDefault(c => Vowels.Contains(c), 'e');
        string i = vowel switch { 'a' or 'ı' => "ı", 'e' or 'i' => "i", 'o' or 'u' => "u", _ => "ü" };
        string a = "aıou".Contains(vowel) ? "a" : "e";
        char last = sound.LastOrDefault('e');
        return $"{name}’{ending(Vowels.Contains(last), Possessive.Contains(word) && name != word, a, i, "fstkçşhp".Contains(last) ? "t" : "d")}";
    }

    private static string Plain(string s) => s.Replace('â', 'a').Replace('î', 'i').Replace('û', 'u').Replace('ć', 'ç').Replace('č', 'ç').Replace('š', 'ş').Replace('ž', 'z');
}
