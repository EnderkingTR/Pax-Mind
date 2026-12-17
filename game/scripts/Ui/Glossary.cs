using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace PaxMind.Ui;

/// <summary>
/// Short explanations of the terms the interface shows (TASARIM.md §12.1), read from
/// assets/text/terms_tr.json. A term in panel text is written as <c>[url=key]text[/url]</c>;
/// hovering it shows the explanation.
/// </summary>
public sealed class Glossary
{
    public sealed record Term(string Title, string Text);

    private sealed record FileJson(Dictionary<string, Term> Terms);

    private readonly Dictionary<string, Term> _terms;

    private Glossary(Dictionary<string, Term> terms) => _terms = terms;

    public static Glossary Load(string path)
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var file = JsonSerializer.Deserialize<FileJson>(FileAccess.GetFileAsString(path), options);
        return new Glossary(file?.Terms ?? []);
    }

    public Term? Get(string key) => _terms.GetValueOrDefault(key);

    /// <summary>Marks <paramref name="text"/> as the term <paramref name="key"/>. Unknown keys fail loudly.</summary>
    public string Mark(string key, string text)
    {
        if (!_terms.ContainsKey(key)) throw new KeyNotFoundException($"glossary: no term '{key}'");
        return $"[url={key}]{text}[/url]";
    }
}
