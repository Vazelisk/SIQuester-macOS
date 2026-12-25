using NUnit.Framework;
using SIPackages;
using SIQuester.ViewModel;
using System.Text;
using System.Xml;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Helpers of package tools shared by several test classes.
/// </summary>
internal static class PackageAssert
{
    /// <summary>
    /// Gets the package markup without file hashes.
    /// </summary>
    public static string GetXml(Package package)
    {
        var result = new StringBuilder();

        using (var writer = XmlWriter.Create(result))
        {
            package.WriteXml(writer);
        }

        return result.ToString();
    }

    public static string GetXml(QDocument document) => GetXml(document.Document.Package);

    /// <summary>
    /// Checks that the last operation is a single undo step and can be repeated.
    /// </summary>
    public static void IsSingleStep(QDocument document, string before)
    {
        var after = GetXml(document);
        Assert.That(after, Is.Not.EqualTo(before), "Nothing has been changed");

        document.OperationsManager.Undo.Execute(null);
        Assert.That(GetXml(document), Is.EqualTo(before), "One undo must revert the whole operation");

        document.OperationsManager.Redo.Execute(null);
        Assert.That(GetXml(document), Is.EqualTo(after), "Redo must repeat the whole operation");
    }

    /// <summary>
    /// Saves the document and checks that the saved package is the same.
    /// </summary>
    public static async Task IsSavedAsync(AppHost host)
    {
        await host.Document.Save.ExecuteAsync(null);
        Assert.That(host.Document.Changed, Is.False, "The document has not been saved");

        using var saved = SIDocument.Load(File.OpenRead(host.Document.Path));

        // The package reader adds an empty answer to questions without answers
        Assert.That(
            GetXml(saved.Package).Replace("<right><answer /></right>", "<right />"),
            Is.EqualTo(GetXml(host.Document).Replace("<right><answer /></right>", "<right />")),
            "The saved package differs from the model");
    }
}
