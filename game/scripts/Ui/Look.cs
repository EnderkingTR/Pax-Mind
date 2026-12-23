using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace PaxMind.Ui;

/// <summary>How the land of a country is inked in the political map.</summary>
public enum LandInk { Fill, Band }

/// <summary>Font files of a style, without folder and ending.</summary>
public sealed record Typeset(string Body, string Bold, string Head, string Ui, string Number, string Label, string Sea);

/// <summary>
/// A visual style (TASARIM.md §12.7): paper, inks, type and how the map is printed. Everything that
/// sets a colour or a font asks <see cref="Now"/>, so a style is one entry here and nothing else.
/// Chosen before the interface is built, with --style=key.
/// Most trial styles take their fonts from the system; a style with <see cref="FontFiles"/> ships its own.
/// </summary>
public sealed record Look(string Key, string NameTr)
{
    // interface: a dark plate with light ink, so the panels stand apart from the printed map
    public Color Paper { get; init; } = new("#292b29");
    public Color Ink { get; init; } = new("#ebe5d6");
    public Color InkFaint { get; init; } = new("#a19c8f");
    public Color Accent { get; init; } = new("#b5452f");
    /// <summary>The band across the top of a panel.</summary>
    public Color Band { get; init; } = new("#3a3a33");
    /// <summary>Metal of the edges, bars and icons.</summary>
    public Color Trim { get; init; } = new("#a08c5b");
    public Color Good { get; init; } = new("#93bd78");
    public Color Bad { get; init; } = new("#e0806a");
    /// <summary>Whether the panels are light paper with dark ink; the shades built on them turn round.</summary>
    public bool OnPaper => Paper.Luminance > 0.4f;
    public float PanelAlpha { get; init; } = 0.98f;
    public string[] BodyFont { get; init; } = [];
    public string[] HeadFont { get; init; } = [];
    public int BodyWeight { get; init; } = 400;
    public int HeadWeight { get; init; } = 400;
    public int BodyStretch { get; init; } = 100;
    public int BodySize { get; init; } = 16;
    public bool HeadUpper { get; init; }
    /// <summary>The style's own fonts (assets/fonts, all SIL OFL); null = the system fonts named above.</summary>
    public Typeset? FontFiles { get; init; }
    /// <summary>Buttons stand out of the panel and sink when pressed, numbers lie in sunken cells.</summary>
    public bool Raised { get; init; }
    /// <summary>Countries are shown by flag instead of a patch of their colour.</summary>
    public bool Flags { get; init; }

    // map
    public Color Sea { get; init; } = new(0.79f, 0.84f, 0.85f);
    public Color MapInk { get; init; } = new(0.23f, 0.22f, 0.20f);
    public Color CoastInk { get; init; } = new(0.54f, 0.56f, 0.56f);
    public Color LandPaper { get; init; } = new("#f4efe2");
    public Color OffMap { get; init; } = new("#D6D1C4");
    public LandInk Land { get; init; } = LandInk.Fill;
    /// <summary>One ink per colour of the map data, in the order of <see cref="DataColors"/>; empty = the data's own.</summary>
    public string[] Inks { get; init; } = [];
    /// <summary>Fill of the player's country in the political map; null = like any other.</summary>
    public Color? PlayerFill { get; init; }
    /// <summary>A thin even line inside the borders of the player's country, alpha = strength; null = none.</summary>
    public Color? PlayerBorder { get; init; }
    public Color UnitFill { get; init; } = new("#c9a74a");
    public float CountryWidth { get; init; } = 1;
    public float ProvinceStrength { get; init; } = 0.28f;
    /// <summary>0 plain sea, 1 lines along the coast, 2 ruled lines.</summary>
    public int SeaLines { get; init; }
    public float Grain { get; init; }
    public bool Smooth { get; init; } = true;
    public bool Labels { get; init; } = true;
    public Color LabelInk { get; init; } = new("#3b3a36");
    /// <summary>How strongly mountains show; 0 = no relief, rivers or towns.</summary>
    public float Relief { get; init; } = 0.55f;
    /// <summary>The lamp over the map: a pool of light, dark corners, the land's shadow on the sea; 0 = evenly lit.</summary>
    public float Light { get; init; }
    /// <summary>The sea where it is deepest.</summary>
    public Color SeaDeep { get => _seaDeep ?? Sea.Lerp(CoastInk, 0.3f); init => _seaDeep = value; }
    private readonly Color? _seaDeep;
    public Color River => Sea.Lerp(CoastInk, 0.45f);
    public Color SeaLabelInk { get; init; } = new("#5d7f95");
    public string[] LabelFont { get; init; } = [];
    public int LabelWeight { get; init; } = 400;
    public bool SeaItalic { get; init; }

    /// <summary>The country colours tools/mapgen hands out.</summary>
    public static readonly string[] DataColors =
        ["#A9B892", "#D6C27A", "#9EB0C2", "#8FAEA6", "#B7A58C", "#C9A1A6", "#BFC79A", "#D3A28F", "#C8B48E", "#D9B69A"];

    /// <summary>The look before the style trial, for comparison.</summary>
    private static readonly Look Old = new("eski", "Bugünkü") { Smooth = false, Labels = false, Relief = 0 };

    /// <summary>A printed school atlas: coloured inks along the borders, white paper inside, lines along the coasts.</summary>
    private static readonly Look Atlas = new("atlas", "Baskı atlas")
    {
        Paper = new("#1f2c38"), Ink = new("#edeee6"), InkFaint = new("#97a5b0"), Accent = new("#b0352b"), Band = new("#2c4152"), Trim = new("#8fa9b8"),
        BodyFont = ["Cambria", "Caladea"], HeadFont = ["Cambria", "Caladea"], HeadWeight = 700, BodySize = 17,
        Sea = new("#c3dce6"), MapInk = new("#2b3640"), CoastInk = new("#3f7391"), LandPaper = new("#fdfaf0"), OffMap = new("#f1eee4"),
        Land = LandInk.Band, SeaLines = 1, Grain = 0.012f, CountryWidth = 1.2f, ProvinceStrength = 0.32f,
        Inks = ["#7fb069", "#e9c63f", "#9a84c4", "#4fa694", "#b58450", "#e08298", "#b4c44a", "#df6f52", "#d79b35", "#f09a55"],
        UnitFill = new("#22303c"), LabelInk = new("#22303c"), SeaLabelInk = new("#3f7391"),
        LabelFont = ["Cambria", "Caladea"], SeaItalic = true,
    };

    /// <summary>A cold war briefing: two inks on form paper, a typewriter for headings, red only for what matters.</summary>
    private static readonly Look Briefing = new("brifing", "Soğuk Savaş brifingi")
    {
        Paper = new("#262b23"), Ink = new("#dfdfca"), InkFaint = new("#989c86"), Accent = new("#a5281c"), Band = new("#3b4232"), Trim = new("#9a9767"),
        BodyFont = ["Bahnschrift", "Barlow"], BodyStretch = 87, HeadFont = ["Courier New", "Cousine"], HeadWeight = 700, HeadUpper = true, BodySize = 16,
        Sea = new("#8b9b99"), MapInk = new("#1e241f"), CoastInk = new("#1e241f"), LandPaper = new("#c6c5a9"), OffMap = new("#a3a698"),
        SeaLines = 2, Grain = 0.045f, CountryWidth = 1.4f, ProvinceStrength = 0.22f, Light = 1, SeaDeep = new("#3f5359"),
        // inks of an army map: muted, but each a different hue, so neighbours never read as one country
        Inks = ["#7d8a5c", "#bfa65e", "#74889b", "#648a7f", "#8f7454", "#98695b", "#a5a870", "#b08254", "#b9aa84", "#857686"],
        PlayerBorder = new(0.93f, 0.90f, 0.78f, 0.5f), UnitFill = new("#1e241f"), LabelInk = new("#1e241f"), SeaLabelInk = new("#dadcc8"),
        LabelFont = ["Courier New", "Cousine"], LabelWeight = 700,
    };

    /// <summary>The briefing with its panels on the same paper as the map, a shade dirtier; dark ink only where it matters.</summary>
    private static readonly Look Folder = Briefing with
    {
        Key = "dosya", NameTr = "Açık dosya",
        Paper = new("#b9b797"), Ink = new("#1b211c"), InkFaint = new("#4a4e3e"), Accent = new("#7a1c17"), Band = new("#a5a381"), Trim = new("#4d5038"),
        Good = new("#2d5727"), Bad = new("#8b2016"),
    };

    /// <summary>
    /// The briefing in working order: its olive plates, paper map and red, with raised buttons, sunken
    /// gauges, flags and book type instead of a typewriter.
    /// </summary>
    private static readonly Look Headquarters = Briefing with
    {
        Key = "karargah", NameTr = "Karargâh",
        Paper = new("#232822"), Band = new("#363d2f"), Trim = new("#a39c6c"), InkFaint = new("#a3a792"),
        FontFiles = new("Lato-Regular", "Lato-Bold", "PTSerif-Bold", "BarlowSemiCondensed-SemiBold", "BarlowSemiCondensed-Bold", "PTSerif-Bold", "PTSerif-Italic"),
        BodySize = 15, Raised = true, Flags = true, Grain = 0.03f, ProvinceStrength = 0.30f, Relief = 0.62f,
    };

    /// <summary>A newspaper's map desk: greys, white borders and one spot colour for the player's country.</summary>
    private static readonly Look Press = new("gazete", "Gazete haritası")
    {
        Paper = new("#1f1f20"), Ink = new("#f0f0ec"), InkFaint = new("#a0a09b"), Accent = new("#b8202a"), Band = new("#303032"), Trim = new("#a9a9a4"),
        BodyFont = ["Segoe UI", "Selawik", "Open Sans"], HeadFont = ["Georgia", "Gelasio"], HeadWeight = 700, BodySize = 16,
        Sea = new("#e6ebec"), MapInk = new("#fafaf8"), CoastInk = new("#9aa3a5"), LandPaper = new("#dcdcd7"), OffMap = new("#ebebe7"),
        CountryWidth = 1.8f, ProvinceStrength = 0.55f,
        Inks = ["#cfcfca", "#c2c3be", "#bbbcb8", "#d4d5d0", "#c8c9c4", "#bebfba", "#d7d7d2", "#b7b8b4", "#ccccc7", "#c4c4bf"],
        PlayerFill = new("#c65a55"), UnitFill = new("#161616"), LabelInk = new("#2b2b2b"), SeaLabelInk = new("#8a979b"),
        LabelFont = ["Segoe UI", "Selawik", "Open Sans"], LabelWeight = 600, SeaItalic = true,
    };

    public static readonly IReadOnlyList<Look> All = [Old, Atlas, Briefing, Headquarters, Folder, Press];

    /// <summary>The style in use. Set before the interface is built.</summary>
    public static Look Now { get; private set; } = Headquarters;

    /// <summary>The styles the player may choose from while the trial lasts, the likeliest first.</summary>
    public static IEnumerable<Look> Offered => [Headquarters, Briefing, Folder, Atlas, Press];

    /// <summary>Another style; the interface must be built again.</summary>
    public static void Change(Look look)
    {
        Now = look;
        Photos.Forget();
    }

    public static void Choose(string key)
    {
        if (key == "") return;
        if (All.FirstOrDefault(l => l.Key == key) is { } look) Now = look;
        else GD.PushWarning($"no style '{key}'; there are {string.Join(", ", All.Select(l => l.Key))}");
    }

    /// <summary>The ink for a colour of the map data.</summary>
    public Color CountryInk(string data, bool playable)
    {
        if (!playable) return OffMap;
        int i = Array.FindIndex(DataColors, d => d.Equals(data, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i < Inks.Length ? new Color(Inks[i]) : new Color(data);
    }

    private readonly Dictionary<string, Font> _fonts = [];

    private Font Make(string id, string[] names, int weight, int stretch = 100, bool italic = false)
    {
        if (names.Length == 0) return ThemeDB.FallbackFont;
        if (_fonts.TryGetValue(id, out var f)) return f;
        return _fonts[id] = new SystemFont { FontNames = names, FontWeight = weight, FontStretch = stretch, FontItalic = italic, GenerateMipmaps = false };
    }

    private Font File(string name)
    {
        if (_fonts.TryGetValue(name, out var f)) return f;
        string path = $"res://assets/fonts/{name}.ttf";
        if (!FileAccess.FileExists(path)) throw new System.IO.FileNotFoundException(path);
        return _fonts[name] = new FontFile { Data = FileAccess.GetFileAsBytes(path), Hinting = TextServer.Hinting.Light };
    }

    /// <summary>A font that ships with the game, whatever the style: the newspaper is set in its own type.</summary>
    public Font Named(string file) => File(file);

    /// <summary>Running text.</summary>
    public Font Body => FontFiles is { } f ? File(f.Body) : Make("body", BodyFont, BodyWeight, BodyStretch);
    public Font Bold => FontFiles is { } f ? File(f.Bold) : BodyFont.Length > 0 ? Make("bold", BodyFont, 700, BodyStretch) : Body;
    /// <summary>Names: windows, countries, leaders.</summary>
    public Font Head => FontFiles is { } f ? File(f.Head) : Make("head", HeadFont, HeadWeight);
    /// <summary>Buttons, tabs and the small names over numbers.</summary>
    public Font Ui => FontFiles is { } f ? File(f.Ui) : Body;
    /// <summary>Numbers.</summary>
    public Font Number => FontFiles is { } f ? File(f.Number) : Body;
    /// <summary>Headings inside a panel and the date.</summary>
    public Font Section => FontFiles is { } f ? File(f.Number) : Head;
    public Font Label => FontFiles is { } f ? File(f.Label) : Make("label", LabelFont, LabelWeight);
    public Font SeaLabel => FontFiles is { } f ? File(f.Sea) : Make("sea", LabelFont, LabelWeight, 100, SeaItalic);

    public string Title(string text) => HeadUpper ? text.ToUpper(new System.Globalization.CultureInfo("tr-TR")) : text;

    /// <summary>The name of the game, whose I takes no dot in capitals.</summary>
    public string Game => HeadUpper ? "PAX MIND" : "Pax Mind";

    /// <summary>Type, scroll bars, hints and text fields, for every panel.</summary>
    public Theme BuildTheme()
    {
        var t = new Theme { DefaultFont = Body, DefaultFontSize = BodySize };
        if (BodyFont.Length > 0) t.SetFont("bold_font", "RichTextLabel", Bold);
        t.SetStylebox("panel", "TooltipPanel", Chrome.Box(Chrome.Slip, Trim, 10, 7));
        t.SetColor("font_color", "TooltipLabel", Ink);
        t.SetStylebox("scroll", "VScrollBar", Chrome.Box(Chrome.Well, null, 4, 0));
        t.SetStylebox("grabber", "VScrollBar", Chrome.Box(new Color(Trim, 0.55f), null, 4, 0));
        t.SetStylebox("grabber_highlight", "VScrollBar", Chrome.Box(Trim, null, 4, 0));
        t.SetStylebox("grabber_pressed", "VScrollBar", Chrome.Box(Trim, null, 4, 0));
        t.SetStylebox("normal", "LineEdit", Chrome.Box(Chrome.Well, new Color(Ink, 0.3f), 8, 6));
        t.SetColor("font_color", "LineEdit", Ink);
        return t;
    }
}
