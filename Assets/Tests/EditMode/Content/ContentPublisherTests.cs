using NUnit.Framework;
using Promuse.Content.Editor;

// 发布工具自己的部分 / What the publisher decides by itself; the steps are the server's, and its own tests
// (ContentEndpointTests) run them.
public class ContentPublisherTests
{
    [Test]
    public void ARefusal_ListsEverythingTheServerNamed()
    {
        string text = ContentPublisher.Explain(422,
            "{\"title\":\"Validation failed\",\"detail\":\"Not accepted.\",\"errors\":{\"charts\":[\"one\",\"two\"],\"operators\":[\"three\"]}}");

        Assert.AreEqual("Not accepted. (HTTP 422)\n  charts: one\n  charts: two\n  operators: three", text);
    }

    [TestCase("<html>Bad gateway</html>")]
    [TestCase("")]
    public void AnAnswerThatIsNotOurs_IsStillAnAnswer(string body) =>
        Assert.AreEqual("The server answered HTTP 502.", ContentPublisher.Explain(502, body));

    [TestCase("http://promuse.example", false)]
    [TestCase("https://promuse.example", true)]
    [TestCase("http://127.0.0.1:5199", true)]
    [TestCase("http://localhost:5199/", true)]
    [TestCase("promuse.example", false)]
    [TestCase("", false)]
    public void APasswordGoesOverHttpsOnly_ExceptToThisMachine(string url, bool allowed)
    {
        if (allowed) new ContentPublisher(url).Dispose();
        else Assert.Throws<ContentPublishException>(() => new ContentPublisher(url));
    }
}
