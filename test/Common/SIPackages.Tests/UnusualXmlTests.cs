using SIPackages.Core;
using SIPackages.Helpers;
using System.Globalization;
using System.Text;
using System.Xml;

namespace SIPackages.Tests;

/// <summary>
/// Checks rare but correct forms of the package description.
/// </summary>
internal sealed class UnusualXmlTests
{
    private const string Namespace = "https://github.com/VladimirKhil/SI/blob/master/assets/siq_5.xsd";

    private static SIDocument Load(string xml) => SIDocument.LoadXml(new MemoryStream(Encoding.UTF8.GetBytes(xml)));

    private static string CreateXml(string questions, string info = "") =>
        $"""<package name="Package" version="5" xmlns="{Namespace}">{info}<rounds><round name="Round"><themes><theme name="Theme"><questions>{questions}</questions></theme></themes></round></rounds></package>""";

    [Test]
    public async Task EmptyFinalRound_DoesNotAbsorbNextRound()
    {
        using var document = SIDocument.Create("Package", "Author", new MemoryStream());
        document.Package.CreateRound(RoundTypes.Standart, "First").CreateTheme("Theme 1").CreateQuestion(100);
        document.Package.CreateRound(RoundTypes.Final, "Final");
        document.Package.CreateRound(RoundTypes.Standart, "Third").CreateTheme("Theme 3").CreateQuestion(100);

        var stream = new MemoryStream();
        await document.WriteCopyAsync(stream, document.CreateSnapshot());
        using var copy = SIDocument.Load(new MemoryStream(stream.ToArray()));

        Assert.That(
            copy.Package.Rounds.Select(round => $"{round.Name} ({round.Type}): {string.Join(", ", round.Themes.Select(theme => theme.Name))}"),
            Is.EqualTo(new[] { "First (standart): Theme 1", "Final (final): ", "Third (standart): Theme 3" }));
    }

    [Test]
    public void ExtensionWithElements_DoesNotPreventOpening()
    {
        using var document = Load(CreateXml(
            """<question price="100" />""",
            """<info><comments>Comment</comments><extension><tool name="x"><option>1</option></tool></extension></info>"""));

        Assert.That(document.Package.Info.Comments.Text, Is.EqualTo("Comment"));
        Assert.That(document.Package.Rounds[0].Themes[0].Questions, Has.Count.EqualTo(1));
    }

    [TestCase("<numberSet minimum=\"1\" maximum=\"2\" step=\"1\" />")]
    [TestCase("\n<numberSet minimum=\"1\" maximum=\"2\" step=\"1\" />\n")]
    [TestCase("")]
    public void NumberSetInGroup_DoesNotCloseGroup(string numberSet)
    {
        using var document = Load(CreateXml(
            $"""<question price="100"><params><param name="group" type="group"><param name="price" type="numberSet">{numberSet}</param><param name="last">x</param></param></params></question>"""));

        var parameters = document.Package.Rounds[0].Themes[0].Questions[0].Parameters;
        Assert.That(parameters.Keys, Is.EqualTo(new[] { "group" }));
        Assert.That(parameters["group"].GroupValue!.Keys, Is.EqualTo(new[] { "price", "last" }));
    }

    [Test]
    public void ElementsWithPrefix_AreRead()
    {
        using var document = Load($"""
            <p:package name="Package" version="5" xmlns:p="{Namespace}"><p:rounds><p:round name="Round"><p:themes><p:theme name="Theme"><p:questions>
            <p:question price="100" type="secret"><p:params><p:param name="price" type="numberSet"><p:numberSet minimum="1" maximum="2" step="1" /></p:param></p:params></p:question>
            <p:question price="200" /></p:questions></p:theme></p:themes></p:round></p:rounds></p:package>
            """);

        var questions = document.Package.Rounds[0].Themes[0].Questions;
        Assert.That(questions.Select(question => question.Price), Is.EqualTo(new[] { 100, 200 }));
        Assert.That(questions[0].Parameters["price"].NumberSetValue!.Maximum, Is.EqualTo(2));
    }

    [Test]
    public void Numbers_AreReadInAnyCulture()
    {
        var question = new Question { Price = Question.InvalidPrice };
        question.Parameters["price"] = new StepParameter { Type = StepParameterTypes.NumberSet, NumberSetValue = new NumberSet { Minimum = -5, Maximum = 100, Step = 1 } };

        var culture = CultureInfo.CurrentCulture;
        var failedCultures = new List<string>();

        try
        {
            // The minus of some cultures is not an ordinary hyphen
            foreach (var otherCulture in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
            {
                CultureInfo.CurrentCulture = otherCulture;
                var xml = new StringBuilder();

                using (var writer = XmlWriter.Create(xml))
                {
                    question.WriteXml(writer);
                }

                using var reader = XmlReader.Create(new StringReader(xml.ToString()));
                reader.MoveToContent();
                var copy = new Question();
                copy.ReadXml(reader);

                if (copy.Price != Question.InvalidPrice || copy.Parameters["price"].NumberSetValue!.Minimum != -5)
                {
                    failedCultures.Add(otherCulture.Name);
                }
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        Assert.That(failedCultures, Is.Empty);
    }
}
