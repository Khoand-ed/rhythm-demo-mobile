using Promuse.Api.Content;
using Promuse.Contracts.Content;

namespace Promuse.Api.Tests;

/// <summary>What stops a release whose charts or operators are not the server's own.</summary>
public class ContentCompatibilityTests
{
    private static readonly string A = new('a', 64);
    private static readonly string B = new('b', 64);
    private const string Operators = "0123456789abcdef";

    private static readonly Dictionary<string, string> Server = new() { ["one"] = A, ["two"] = B };

    private static ContentManifest Release(string operators, params (string Stage, string Sha)[] charts) =>
        new(ContentRules.CurrentFormat, ContentRules.Android, "6000.5.1f1", A, operators, DateTimeOffset.UnixEpoch, null,
            [new ContentFile("songs/library", A, 1, [])], [.. charts.Select(c => new ContentChart(c.Stage, c.Sha))]);

    [Fact]
    public void ARelease_ThatSaysWhatTheServerSays_HasNoProblem()
    {
        Assert.Empty(ContentCompatibility.Compare(Release(Operators, ("one", A), ("two", B)), Server, ["one", "one"], Operators));
    }

    [Fact]
    public void AChartOnlyTheServerHas_IsNoProblem_UntilSomethingPlaysIt()
    {
        ContentManifest release = Release(Operators, ("one", A));

        Assert.Empty(ContentCompatibility.Compare(release, Server, ["one"], Operators));

        var problems = ContentCompatibility.Compare(release, Server, ["one", "two"], Operators);
        Assert.Equal(["stages"], problems.Keys);
        Assert.Contains("'two'", Assert.Single(problems["stages"]));
    }

    [Fact]
    public void AnotherChart_AndAnUnknownOne_AreEachNamed()
    {
        var problems = ContentCompatibility.Compare(Release(Operators, ("one", B), ("three", A)), Server, [], Operators);

        Assert.Equal(["charts"], problems.Keys);
        Assert.Equal(2, problems["charts"].Length);
        Assert.Contains(problems["charts"], p => p.Contains("'one'"));
        Assert.Contains(problems["charts"], p => p.Contains("'three'"));
    }

    [Fact]
    public void OtherOperators_AreAProblem()
    {
        var problems = ContentCompatibility.Compare(Release("fedcba9876543210", ("one", A)), Server, [], Operators);

        Assert.Equal(["operators"], problems.Keys);
    }
}
