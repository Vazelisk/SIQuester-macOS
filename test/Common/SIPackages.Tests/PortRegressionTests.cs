using SIPackages.Core;
using System.Text;

namespace SIPackages.Tests;

/// <summary>
/// Defects of the original library found while porting the editor to macOS. Each of them silently lost user data.
/// </summary>
internal sealed class PortRegressionTests
{
    private const string Namespace = "https://github.com/VladimirKhil/SI/blob/master/assets/siq_5.xsd";

    private static SIDocument LoadXml(string xml)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return SIDocument.LoadXml(stream);
    }

    [TestCase(false, TestName = "Compact XML")]
    [TestCase(true, TestName = "Indented XML")]
    public void PackageInfo_IsLoaded_AfterGlobalData(bool indented)
    {
        var xml = $"""
            <package name="P" version="5" xmlns="{Namespace}">
            <global><Authors><Author id="a1"><Name>Global author</Name></Author></Authors></global>
            <info><authors><author>Author</author></authors><sources><source>Source</source></sources><comments>Comment</comments></info>
            <rounds><round name="R"><themes /></round></rounds>
            </package>
            """;

        if (!indented)
        {
            xml = string.Concat(xml.Split('\n').Select(line => line.Trim()));
        }

        using var document = LoadXml(xml);

        Assert.Multiple(() =>
        {
            Assert.That(document.Package.Global.Authors, Has.Count.EqualTo(1));
            Assert.That(document.Package.Info.Authors, Is.EqualTo(new[] { "Author" }));
            Assert.That(document.Package.Info.Sources, Is.EqualTo(new[] { "Source" }));
            Assert.That(document.Package.Info.Comments.Text, Is.EqualTo("Comment"));
            Assert.That(document.Package.Rounds, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void Clone_KeepsQuestionScript()
    {
        var question = new Question { Price = 100, TypeName = "custom", Script = new Script() };
        question.Script.Steps.Add(new Step { Type = StepTypes.Accept });
        question.Right.Add("Answer");

        var clone = question.Clone();

        Assert.That(clone.Script, Is.Not.Null);
        Assert.That(clone.Script!.Steps, Has.Count.EqualTo(1));
        Assert.That(clone.Script.Steps[0], Is.Not.SameAs(question.Script.Steps[0]));
    }
}
