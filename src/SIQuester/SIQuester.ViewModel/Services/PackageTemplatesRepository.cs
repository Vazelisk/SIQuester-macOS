using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Model;
using System.Text.Json;

namespace SIQuester.ViewModel.Services;

/// <inheritdoc cref="IPackageTemplatesRepository" />
public sealed class PackageTemplatesRepository : IPackageTemplatesRepository
{
    /// <summary>
    /// Templates folder metadata file name.
    /// </summary>
    private const string TemplatesMetadataFileName = "index.json";

    private static string MetadataFile => Path.Combine(IPackageTemplatesRepository.TemplateFolder, TemplatesMetadataFileName);

    private readonly Lazy<List<PackageTemplate>> _templates = new(LoadTemplates);

    public ICollection<PackageTemplate> Templates => _templates.Value;

    private static List<PackageTemplate> LoadTemplates()
    {
        if (!File.Exists(MetadataFile))
        {
            return new List<PackageTemplate>();
        }

        try
        {
            using var metadataStream = File.OpenRead(MetadataFile);
            return JsonSerializer.Deserialize<List<PackageTemplate>>(metadataStream) ?? new List<PackageTemplate>();
        }
        catch
        {
            return new List<PackageTemplate>();
        }
    }

    public void AddTemplate(PackageTemplate packageTemplate)
    {
        Refresh();
        _templates.Value.Add(packageTemplate);
        Save();
    }

    public void RemoveTemplate(PackageTemplate packageTemplate)
    {
        Refresh();

        if (_templates.Value.RemoveAll(template => template.FileName == packageTemplate.FileName) > 0)
        {
            Save();
        }
    }

    /// <summary>
    /// Adds templates created by another running copy of the application.
    /// </summary>
    private void Refresh()
    {
        var templates = _templates.Value;
        templates.AddRange(LoadTemplates().Where(template => templates.All(other => other.FileName != template.FileName)));
    }

    private void Save()
    {
        Directory.CreateDirectory(IPackageTemplatesRepository.TemplateFolder);

        // If the disk is full, the names of all other templates must not be lost
        var temporaryFile = MetadataFile + ".new";
        File.WriteAllText(temporaryFile, JsonSerializer.Serialize(_templates.Value));
        File.Move(temporaryFile, MetadataFile, true);
    }
}
