using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;
using PaxMind.Ui;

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
            _policies.Source, _info.Source, _policyPanel.Visible, _area, _tab, _mapMode, _mapBuilding, _dialog.Visible, _dialogBody.Text,
            _sim.Commands.PendingCount, _sim.Record?.Steps.Count ?? 0, _selUnits.Count, _tip.Visible, _ending is not null);

        // clicks every acting link of a panel, one at a time, each from the same view
        void ClickAll(string where, SheetView panel, System.Action open)
        {
            open();
            CheckText(where, panel.Source, true);
            foreach (string meta in UrlOpen.Matches(panel.Source).Select(m => m.Groups[1].Value).Where(x => x.Contains(':') && !x.StartsWith("policy:")).Distinct().ToList())
            {
                open();
                if (!panel.Source.Contains($"[url={meta}]") || panel.Source.Contains($"[url={meta}]") && Lit(panel.Source, meta)) continue; // taken away by an earlier click, or already in force
                string before = Fingerprint();
                if (panel == _info) InfoClick(meta);
                else TogglePolicy(meta);
                clicks++;
                if (Fingerprint() == before) found.Add($"{where}: clicking [url={meta}] changes nothing");
                if (_dialog.Visible) CloseDialog();
                if (_ending is { Term: true }) GoOnAfterTerm();
                _tip.Visible = false;
            }
        }
        static bool Lit(string source, string meta) => Regex.IsMatch(source, Regex.Escape($"[url={meta}]") + @"[^\n]*\[/url\]\*");

        // the right panel, each tab, for the player's capital and for a neighbour's
        if (_player >= 0)
        {
            int home = World.Crises.Definition.Capital(_player);
            int abroad = Enumerable.Range(1, Def.ProvinceCount).FirstOrDefault(p => CanDealWith(World.Provinces.Owner(p)) && World.Contacts.Near(World.Provinces.Owner(p), _player));
            foreach (int at in new[] { home, abroad }.Where(p => p > 0))
                foreach (var (tab, title) in TabTitles)
                    ClickAll($"right/{(at == home ? "home" : "abroad")}/{title}", _info, () =>
                    {
                        _selUnits.Clear();
                        _closed.Add("policies"); // so a link that opens it shows
                        SelectProvince(at);
                        OpenTab(tab);
                    });
            SelectProvince(home);

            // the panel must follow the map: closed, then a click abroad, then P
            _area = "diplomasi";
            SetPanel("info", false);
            if (abroad > 0)
            {
                SelectProvince(abroad);
                if (!_infoPanel.Visible) found.Add("map: a click on a province leaves the right panel closed");
                if (_dipTarget != World.Provinces.Owner(abroad)) found.Add("map: the diplomacy view keeps the old country");
            }
        }
        CheckText("summary", _summary.Source, true);
        // every issue of the paper: set without running over, its terms known, its links leading somewhere
        OpenPaper(atOnce: true);
        for (int i = 0; i < _issues.Count; i++)
        {
            _issueShown = i;
            ShowIssue();
            string where = $"paper/{_issues[i].Date}{(_issues[i].Special ? " (special)" : "")}";
            foreach (string fault in _paper.Faults) found.Add($"{where}: {fault}");
            foreach (var (link, term) in _paper.Links)
            {
                links++;
                if (term is not null && !term.StartsWith("policy:") && _terms.Get(term) is null) found.Add($"{where}: no glossary entry for {term}");
                if (link is "place:0" || link.StartsWith("view:") && _player >= 0 && GroupOf(link["view:".Length..]) == "") found.Add($"{where}: headline leads nowhere: {link}");
            }
        }
        ClosePaper();
        CheckText("legend", _legend.Text, false);

        // the main panel: each view of each menu group, and each button link in it
        _closed.Remove("policies");
        if (_player >= 0)
            foreach (var (group, _, _, _) in MenuGroups)
                foreach (string view in ViewsOf(group, _player))
                    ClickAll($"main/{view}", _policies, () =>
                    {
                        _closed.Remove("policies"); // a click may close it
                        _area = view;
                        ShowPolicies();
                        if (!_policyPanel.Visible) GD.Print($"link scan: main panel hidden at {view}");
                    });

        GD.Print($"link scan: player {_player}, {links} links seen, {clicks} clicked, {found.Count} findings");
        foreach (string f in found) GD.Print("  " + f);
    }
}
