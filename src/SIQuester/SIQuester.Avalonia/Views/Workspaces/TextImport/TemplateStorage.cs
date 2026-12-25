using SIQuester.Mac.Services;
using System.Text.Json;

namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// Remembers templates of the last successful import: authors usually write all their texts in the same way.
/// </summary>
internal static class TemplateStorage
{
    private const string FileName = "textimport.json";

    private static string StorageFile => Path.Combine(AppEnvironment.DataFolder, FileName);

    /// <summary>
    /// Loads templates. Returns null when nothing has been imported yet or the templates cannot be used.
    /// </summary>
    public static TemplateSet? Load()
    {
        try
        {
            if (!File.Exists(StorageFile) || JsonSerializer.Deserialize<TemplateSet>(File.ReadAllText(StorageFile)) is not { } templates)
            {
                return null;
            }

            _ = new FragmentReader(templates, 0); // Names of objects can be written in another interface language
            return templates;
        }
        catch (Exception exc)
        {
            FileLog.Write("Warning", nameof(TemplateStorage), exc.Message);
            return null;
        }
    }

    public static void Save(TemplateSet templates)
    {
        try
        {
            File.WriteAllText(StorageFile, JsonSerializer.Serialize(templates));
        }
        catch (Exception exc)
        {
            FileLog.Write("Warning", nameof(TemplateStorage), exc.Message); // The import itself has succeeded
        }
    }
}
