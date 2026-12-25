using SIPackages;
using SIPackages.Core;
using SIPackages.Helpers;
using SIQuester.ViewModel.Serializers;
using System.Text;
using System.Xml;

namespace SIQuester.ViewModel.Tests;

/// <summary>
/// Checks that nothing is lost when a package is exported to YAML and imported back.
/// </summary>
[TestFixture]
internal sealed class YamlTests
{
    private static Package Convert(Package package)
    {
        using var writer = new StringWriter();
        YamlSerializer.SerializePackage(writer, package);

        using var reader = new StringReader(writer.ToString());
        return YamlSerializer.DeserializePackage(reader);
    }

    private static string ToXml(Package package)
    {
        var result = new StringBuilder();

        using (var writer = SafeXmlWriter.Create(result, new XmlWriterSettings { Indent = true, NewLineChars = "\n" }))
        {
            package.WriteXml(writer);
        }

        return result.ToString();
    }

    [Test]
    public void PackageWithAllQuestionTypes_IsNotChanged()
    {
        using var stream = File.OpenRead(Path.Combine(TestContext.CurrentContext.TestDirectory, "SIGameTestNew.siq"));
        using var document = SIDocument.Load(stream);

        Assert.That(ToXml(Convert(document.Package)), Is.EqualTo(ToXml(document.Package)));
    }

    [Test]
    public void PackageProperties_AreNotChanged()
    {
        var package = new Package
        {
            Name = "Пакет: \"кавычки\", 'апострофы' # решётка",
            ID = Guid.NewGuid().ToString(),
            Date = "24.12.2026",
            Difficulty = 0,
            Language = "ru-RU",
            Restriction = "18+",
            Publisher = "Издатель",
            ContactUri = "https://example.org",
            Logo = "@logo.png"
        };

        package.Tags.AddRange(["Кино", "123", "yes"]);
        package.Global.Authors.Add(new AuthorInfo { Id = "a1", Name = "Имя", Surname = "Фамилия", City = "Город" });
        package.Global.Sources.Add(new SourceInfo { Id = "s1", Title = "Книга", Year = 1999 });
        package.Info.Authors.Add("@a1");
        package.Info.Sources.Add("@s1");
        package.Info.Comments.Text = "Первая строка\nвторая строка";
        package.Info.ShowmanComments = new Comments { Text = "Для ведущего" };

        var question = package.CreateRound(RoundTypes.Final, "Финал").CreateTheme("Тема").CreateQuestion(-1);
        question.TypeName = QuestionTypes.StakeAll;
        question.Info.ShowmanComments = new Comments { Text = "Подсказка" };
        question.Right[0] = "- ответ: да";
        question.Wrong.Add("null");

        question.Parameters[QuestionParameterNames.Question] = new StepParameter
        {
            Type = StepParameterTypes.Content,
            ContentValue =
            [
                new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = "film01_1.jpg", Duration = TimeSpan.FromSeconds(5.5), WaitForFinish = false },
                new ContentItem { Type = ContentTypes.Text, Value = "  текст с пробелами  ", Placement = ContentPlacements.Replic }
            ]
        };

        package.Rounds[0].Themes[0].CreateQuestion(0);

        Assert.That(ToXml(Convert(package)), Is.EqualTo(ToXml(package)));
    }
}
