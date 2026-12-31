using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DRIT.Xps.Serialization.GraphicsReader;

namespace DRIT.Xps.UnitTests;

/// <summary>
/// Whatever text is given to the parsers, they finish, and they do not throw for ordinary malformed input. The input is generated from a fixed
/// seed, so a failure can be repeated.
/// </summary>
[TestClass]
public sealed class ParserRobustnessTests
{
    private const string Xps = "http://schemas.microsoft.com/xps/2005/06";

    private static string Page(string body) =>
        $"<FixedPage xmlns=\"{Xps}\" Width=\"10\" Height=\"10\" xml:lang=\"en\">{body}</FixedPage>";

    private static void FinishesWithin(Action action, string what)
    {
        var task = Task.Run(action);
        Assert.IsTrue(task.Wait(TimeSpan.FromSeconds(30)), "the parser did not finish: " + what);
        Assert.IsNull(task.Exception, what);
    }

    private static string RandomText(Random random, string alphabet, int length)
    {
        var sb = new StringBuilder(length);
        for (var i = 0; i < length; i++)
        {
            sb.Append(alphabet[random.Next(alphabet.Length)]);
        }

        return sb.ToString();
    }

    [TestMethod]
    public void PathData_OfRandomCommandsAndNumbers_AlwaysFinishes()
    {
        var random = new Random(20261129);
        const string alphabet = "MmLlHhVvCcSsQqTtAaZzF 0123456789.,-+eE";
        var texts = Enumerable.Range(0, 400).Select(_ => RandomText(random, alphabet, random.Next(1, 60))).ToList();

        FinishesWithin(() =>
        {
            var reader = new XpsGraphicsReader();
            foreach (var text in texts)
            {
                reader.ReadFixedPage(Page("<Path Data=\"" + text + "\" Fill=\"#FF000000\"/>"));
            }
        }, "path data");
    }

    [DataTestMethod]
    [DataRow("0123456789.,- +eE")]
    [DataRow("0123456789.,-NaInfity")]
    public void PointListsAndDashArrays_OfRandomNumbers_AlwaysFinish(string alphabet)
    {
        var random = new Random(7);
        var texts = Enumerable.Range(0, 300).Select(_ => RandomText(random, alphabet, random.Next(0, 40))).ToList();

        FinishesWithin(() =>
        {
            var reader = new XpsGraphicsReader();
            foreach (var text in texts)
            {
                reader.ReadFixedPage(Page(
                    "<Path Fill=\"#FF000000\" StrokeDashArray=\"" + text + "\"><Path.Data><PathGeometry><PathFigure StartPoint=\"0,0\">"
                    + "<PolyLineSegment Points=\"" + text + "\"/></PathFigure></PathGeometry></Path.Data></Path>"));
            }
        }, "points and dashes");
    }

    [TestMethod]
    public void Colours_OfRandomText_AlwaysFinish()
    {
        var random = new Random(11);
        const string alphabet = "#sc ContextolrA0123456789abcdefABCDEF.,/-";
        var texts = Enumerable.Range(0, 400).Select(_ => RandomText(random, alphabet, random.Next(0, 40))).ToList();

        FinishesWithin(() =>
        {
            var reader = new XpsGraphicsReader();
            foreach (var text in texts)
            {
                reader.ReadFixedPage(Page("<Path Data=\"M 0,0 L 1,1\" Fill=\"" + text.Replace("\"", string.Empty).Replace("<", string.Empty).Replace("&", string.Empty) + "\"/>"));
            }
        }, "colours");
    }
}
