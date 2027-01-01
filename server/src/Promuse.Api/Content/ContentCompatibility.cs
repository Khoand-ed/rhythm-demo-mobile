using Promuse.Contracts.Content;

namespace Promuse.Api.Content;

/// <summary>
/// 内容和服务器说的是不是同一件事 / Whether a release and this server would judge a run alike. A device
/// plays the release's charts and operators while the server reviews the result against its own: where
/// they differ, every honest run is refused or flagged, and nothing tells the player why.
/// </summary>
public static class ContentCompatibility
{
    /// <param name="serverCharts">ContentHash.OfText of each chart the server holds, by stage id.</param>
    /// <param name="playedStages">The charts the campaign and the running events send players to.</param>
    /// <param name="rankedStages">The stages a ranked run can be started on: the active rows of the stages table.</param>
    /// <param name="operatorsHash">RulesetFingerprint.ComputeOperators over the server's ruleset.</param>
    /// <returns>Each disagreement as a sentence, under "charts", "stages" or "operators"; empty when there is none.</returns>
    public static Dictionary<string, string[]> Compare(
        ContentManifest release,
        IReadOnlyDictionary<string, string> serverCharts,
        IEnumerable<string> playedStages,
        IReadOnlySet<string> rankedStages,
        string operatorsHash)
    {
        var charts = new List<string>();
        foreach (ContentChart chart in release.Charts)
        {
            if (!serverCharts.TryGetValue(chart.StageId, out string? mine))
                charts.Add($"This server has no chart '{chart.StageId}'. Deploy the server that does first.");
            else if (mine != chart.Sha256)
                charts.Add($"Chart '{chart.StageId}' is not the one this server judges by.");
        }

        var carried = release.Charts.Select(c => c.StageId).ToHashSet(StringComparer.Ordinal);
        string[] stages = [.. playedStages.Distinct().Where(s => !carried.Contains(s)).Order(StringComparer.Ordinal)
            .Select(s => $"The campaign or a running event plays '{s}', which the release does not carry.")];

        // 歌上了却打不了 / On every phone, and every ranked run on it refused: a song added without its price.
        stages = [.. stages, .. carried.Where(s => !rankedStages.Contains(s)).Order(StringComparer.Ordinal)
            .Select(s => $"'{s}' has no active row in the stages table, so no ranked run on it can start. Give it a Sanity cost first.")];

        var problems = new Dictionary<string, string[]>();
        if (charts.Count > 0) problems["charts"] = [.. charts];
        if (stages.Length > 0) problems["stages"] = stages;
        if (release.OperatorsHash != operatorsHash)
            problems["operators"] = [$"Its operators hash to {release.OperatorsHash}; this server's ruleset.json hashes to {operatorsHash}."];

        return problems;
    }
}
