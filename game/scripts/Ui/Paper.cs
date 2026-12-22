using System.Collections.Generic;

namespace PaxMind.Ui;

/// <summary>One piece of news in the paper.</summary>
/// <param name="Key">What it is about; of several with one key only the weightiest is printed.</param>
/// <param name="Shout">The headline of a special edition, a few words.</param>
/// <param name="Link">Where a click on the headline leads: "place:ID" or "view:NAME".</param>
/// <param name="Tip">Term explained when the mouse rests on the headline, or null.</param>
/// <param name="Countries">Whom it is about, the actor first.</param>
/// <param name="Places">Provinces it happened in, marked on the map.</param>
/// <param name="Photo">A picture for a special edition, or null for a large map.</param>
/// <param name="Great">Worth a special edition.</param>
public sealed record Story(double Weight, string Key, string Head, string Shout, string Body, string Link, string? Tip,
    IReadOnlyList<int> Countries, IReadOnlyList<int> Places, string? Photo = null, bool Great = false);

/// <summary>A line of dated background: "19 Ocak", "Priştine düştü".</summary>
public sealed record Dated(string Date, string Text);

/// <summary>A short line under a small heading: the country in bold, then what happened.</summary>
public sealed record Brief(string Who, string Text);

/// <summary>A small standing column: parliaments, building sites, wars, the election calendar.</summary>
public sealed record Board(string Title, IReadOnlyList<Brief> Briefs);

public sealed record Quote(string Text, string By);

/// <summary>A number of the player's country and how it moved since the last issue.</summary>
public sealed record PaperFigure(string Name, string Value, string Change, string Tip);

/// <summary>Who held what when the issue was printed; index = province id.</summary>
public sealed record MapMoment(byte[] Owner, byte[] Occupier, byte[] Share);

/// <summary>One printed issue (TASARIM.md §12.20). It keeps its own numbers and map, so an old one reads as it did.</summary>
public sealed record Issue(int Number, bool Special, string Date, string Edition, Story Lead, string LeadMore,
    IReadOnlyList<Dated> Background, IReadOnlyList<Story> Stories, IReadOnlyList<Board> Boards,
    IReadOnlyList<Quote> Quotes, IReadOnlyList<PaperFigure> Figures, MapMoment Map);
