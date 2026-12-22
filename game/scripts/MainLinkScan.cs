using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;

namespace PaxMind;

/// <summary>
/// The link scan (TASARIM.md §10.6, debug argument --linkscan): opens every view of the main
/// panel and every tab of the right panel, and checks each link in them:
/// <list type="bullet">
/// <item>a link inside another link (the inner one takes the click, the outer does nothing);</item>
/// <item>a hover link with no tip (not a glossary term, not a policy);</item>
/// <item>in the main panel, a link that changes nothing when clicked: no command, no other view,
/// no other text, no window.</item>
/// </list>
/// Clicks send real commands, so the scan is for a throwaway game; it prints its findings and quits.
/// </summary>
public partial class Main
{
    private static readonly Regex UrlOpen = new(@"\[url=([^\]]*)\]", RegexOptions.Compiled);

    private void ScanLinks()
    {
        var found = new SortedSet<string>(System.StringComparer.Ordinal);
        int links = 0, clicks = 0;

        void CheckText(string where, string text, bool clickable)
        {
            // nesting: count open and close tags in order
            int depth = 0;
            foreach (Match m in Regex.Matches(text, @"\[url=[^\]]*\]|\[/url\]"))
            {
                if (m.Value == "[/url]") { depth = System.Math.Max(0, depth - 1); continue; }
                if (depth > 0) found.Add($"{where}: link inside a link: {m.Value}");
                depth++;
            }
            foreach (Match m in UrlOpen.Matches(text))
            {
                links++;
                string meta = m.Groups[1].Value;
                bool tip = meta.StartsWith("policy:") || _terms.Get(meta) is not null;
                // a meta with a colon is a button; a bare key is a glossary term and must exist
                if (!tip && !meta.Contains(':')) found.Add($"{where}: no glossary entry for [url={meta}]");
                else if (!tip && !clickable) found.Add($"{where}: link [url={meta}] in a panel that takes no clicks");
            }
        }

        string Fingerprint() => string.Join("\u0001",
            _policies.Text, _info.Text, _dipInfo.Text, _area, _dialog.Visible, _dialogBody.Text,
            _sim.Commands.PendingCount, _sim.Record?.Steps.Count ?? 0, _selUnits.Count, _tip.Visible);

        // the right panel, each tab, for the player's country
        if (_player >= 0)
        {
            int cap = World.Crises.Definition.Capital(_player);
            if (cap > 0) _selected = cap;
            foreach (var (tab, title) in TabTitles)
            {
                _tab = tab;
                ShowSelection();
                CheckText($"right/{title}", _info.Text, false);
            }
            _tab = InfoTab.Province;
        }
        ShowSelection();
        CheckText("summary", _summary.Text, false);
        CheckText("diplomacy bar", _dipInfo.Text, false);
        CheckText("news", _news.Text, false);
        CheckText("legend", _legend.Text, false);

        // the main panel: each view of each menu group, and each button link in it
        _closed.Remove("policies");
        if (_player >= 0)
            foreach (var (group, _, _, _) in MenuGroups)
                foreach (string view in ViewsOf(group, _player))
                {
                    _area = view;
                    ShowPolicies();
                    if (!_policyPanel.Visible) GD.Print($"link scan: main panel hidden at {view}");
                    CheckText($"main/{view}", _policies.Text, true);
                    var metas = UrlOpen.Matches(_policies.Text).Select(m => m.Groups[1].Value)
                        .Where(x => x.Contains(':') && !x.StartsWith("policy:")).Distinct().ToList();
                    foreach (string meta in metas)
                    {
                        _area = view;
                        ShowPolicies();
                        if (!_policies.Text.Contains($"[url={meta}]")) continue; // an earlier click took it away
                        string before = Fingerprint();
                        TogglePolicy(meta);
                        clicks++;
                        if (Fingerprint() == before) found.Add($"main/{view}: clicking [url={meta}] changes nothing");
                        if (_dialog.Visible) CloseDialog();
                        _tip.Visible = false;
                        _closed.Remove("policies"); // a click may close it
                    }
                }

        GD.Print($"link scan: player {_player}, {links} links seen, {clicks} clicked, {found.Count} findings");
        foreach (string f in found) GD.Print("  " + f);
    }
}
